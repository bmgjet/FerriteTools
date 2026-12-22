using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Edit;
using Ferrite.Export;
using SN = System.Numerics;

namespace Ferrite.Gui;

// Previews ported from RustBuild's Bundle Explorer: Prefab / Model / Scene and meshes in a 3D view (drag to turn,
// wheel to zoom), VideoClip playback through ffmpeg, and the StringPool / ScriptIndex tables as scrollable text.
public partial class MainWindow
{
    const int Max3DTriangles = 2_000_000, PreviewTexSize = 512;

    // ---------- dark title bar ----------

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    void Window_SourceInitialized(object sender, EventArgs e)
    {
        try
        {
            int on = 1;
            var hwnd = new WindowInteropHelper(this).Handle;
            if (DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE (19 before Windows 10 20H1)
        }
        catch { }
    }

    // ---------- StringPool / ScriptIndex ----------

    void ShowTablePreview(EntryState st, byte[] blob)
    {
        int n;
        string text = st.Kind == CookedKind.StringPool ? TableText.StringPool(blob, out n) : TableText.ScriptIndex(blob, out n);
        if (text == null) { ShowJsonPreview(_selected, st, blob); return; }
        AddText(st.Kind == CookedKind.StringPool ? $"String pool: {n:N0} strings (the names every prefab and asset path is known by)" : $"Script index: {n:N0} scripts", size: 11, muted: true);
        var tb = AddTextBox(text, editable: false, mono: true);
        tb.MaxHeight = 640;
        tb.MinHeight = 420;
    }

    // ---------- 3D ----------

    sealed class Orbit { public double Yaw = 35, Pitch = 22, Dist = 10; public Point3D Target; public PerspectiveCamera Cam; public Point? Drag; }

    void Show3DPreview(EntryItem item, EntryState st, byte[] blob)
    {
        List<PrefabMeshPart> parts;
        bool cut = false;
        try
        {
            parts = st.Kind is CookedKind.RenderMesh or CookedKind.Mesh ? MeshParts(st, blob) : PrefabMeshes.Build(_session.Store, blob, out cut);
        }
        catch (Exception ex) { AddText($"3D preview failed: {ex.Message}", muted: true, size: 11); return; }
        if (parts.Count == 0 || !PrefabMeshes.Bounds(parts, out var min, out var max))
        {
            if (st.Kind is CookedKind.Prefab or CookedKind.Model or CookedKind.Scene) AddText("No visible meshes in this asset (it may only hold scripts, colliders or effects).", muted: true, size: 11);
            else AddText("This mesh couldn't be decoded for the 3D preview; Export… still writes it.", muted: true, size: 11);
            return;
        }

        var group = new Model3DGroup();
        var texCache = new Dictionary<AssetId, Brush>();
        long tris = 0;
        int meshes = 0;
        foreach (var part in parts)
        {
            if (tris > Max3DTriangles) break;
            var md = part.Mesh;
            var pos = new Point3DCollection(md.Positions.Length);
            var nrm = md.Normals != null ? new Vector3DCollection(md.Normals.Length) : null;
            var uv = md.Uv0 != null ? new PointCollection(md.Uv0.Length) : null;
            // Unity (left-handed) -> WPF (right-handed): mirror Z; the mirror also turns Unity's clockwise front faces counter-clockwise
            foreach (var v in md.Positions) { var w = SN.Vector3.Transform(v, part.World); pos.Add(new Point3D(w.X, w.Y, -w.Z)); }
            if (nrm != null) foreach (var n in md.Normals) { var w = SN.Vector3.Normalize(SN.Vector3.TransformNormal(n, part.World)); nrm.Add(new Vector3D(w.X, w.Y, -w.Z)); }
            if (uv != null) foreach (var t in md.Uv0) uv.Add(new Point(t.X, 1 - t.Y));   // textures are decoded upright
            pos.Freeze(); nrm?.Freeze(); uv?.Freeze();
            for (int s = 0; s < md.Submeshes.Count; s++)
            {
                var idx = md.Submeshes[s];
                if (idx.Length < 3) continue;
                var geo = new MeshGeometry3D { Positions = pos, TriangleIndices = new Int32Collection(idx) };
                if (nrm != null) geo.Normals = nrm;
                if (uv != null) geo.TextureCoordinates = uv;
                geo.Freeze();
                var matRef = s < part.Materials.Length ? part.Materials[s] : part.Materials.Length > 0 ? part.Materials[^1] : default;
                Brush brush = uv != null ? TextureBrush(matRef, texCache) : null;
                var mat = new DiffuseMaterial(brush ?? new SolidColorBrush(Color.FromRgb(0xB8, 0xBB, 0xC0)));
                mat.Freeze();
                group.Children.Add(new GeometryModel3D(geo, mat) { BackMaterial = mat });
                tris += idx.Length / 3;
                meshes++;
            }
        }
        group.Children.Add(new AmbientLight(Color.FromRgb(0x5A, 0x5C, 0x62)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(0xE8, 0xE6, 0xE0), new Vector3D(-0.45, -1, -0.6)));
        group.Children.Add(new DirectionalLight(Color.FromRgb(0x50, 0x56, 0x60), new Vector3D(0.6, 0.3, 0.8)));

        var size = max - min;
        var orbit = new Orbit
        {
            Target = new Point3D((min.X + max.X) / 2, (min.Y + max.Y) / 2, -(min.Z + max.Z) / 2),
            Dist = Math.Max(0.5, size.Length() * 1.15),
            Cam = new PerspectiveCamera { FieldOfView = 45, NearPlaneDistance = 0.01, FarPlaneDistance = 100000 },
        };
        PlaceCamera(orbit);
        var vp = new Viewport3D { Camera = orbit.Cam, ClipToBounds = true };
        vp.Children.Add(new ModelVisual3D { Content = group });
        var host = new Border
        {
            Height = 440, Margin = new Thickness(0, 2, 0, 6), CornerRadius = new CornerRadius(4), ClipToBounds = true,
            Background = (Brush)FindResource("ViewportBackground"), BorderBrush = (Brush)FindResource("PanelBorder"), BorderThickness = new Thickness(1),
            Child = vp, Cursor = Cursors.SizeAll,
        };
        host.MouseLeftButtonDown += (_, e) => { orbit.Drag = e.GetPosition(host); host.CaptureMouse(); };
        host.MouseLeftButtonUp += (_, _) => { orbit.Drag = null; host.ReleaseMouseCapture(); };
        host.MouseMove += (_, e) =>
        {
            if (orbit.Drag is not Point d) return;
            var p = e.GetPosition(host);
            orbit.Yaw -= (p.X - d.X) * 0.5;
            orbit.Pitch = Math.Clamp(orbit.Pitch + (p.Y - d.Y) * 0.4, -89, 89);
            orbit.Drag = p;
            PlaceCamera(orbit);
        };
        host.MouseWheel += (_, e) => { orbit.Dist = Math.Max(0.05, orbit.Dist * (e.Delta > 0 ? 0.87 : 1.15)); PlaceCamera(orbit); e.Handled = true; };
        PreviewPanel.Children.Add(host);
        AddText($"{meshes:N0} mesh parts · {tris:N0} triangles · {size.X:0.##} × {size.Y:0.##} × {size.Z:0.##} m   (drag to turn, wheel to zoom)" + (tris > Max3DTriangles || cut ? " · too big to show whole: some parts are left out" : ""), muted: true, size: 11);
    }

    static void PlaceCamera(Orbit o)
    {
        double yaw = o.Yaw * Math.PI / 180, pitch = o.Pitch * Math.PI / 180;
        var dir = new Vector3D(Math.Cos(pitch) * Math.Sin(yaw), Math.Sin(pitch), Math.Cos(pitch) * Math.Cos(yaw));
        o.Cam.Position = o.Target + dir * o.Dist;
        o.Cam.LookDirection = -dir * o.Dist;
        o.Cam.UpDirection = new Vector3D(0, 1, 0);
        o.Cam.NearPlaneDistance = Math.Max(0.005, o.Dist * 0.002);
    }

    unsafe List<PrefabMeshPart> MeshParts(EntryState st, byte[] blob)
    {
        MeshData md;
        fixed (byte* p = blob) md = st.Kind == CookedKind.RenderMesh ? MeshDecoder.DecodeAnyRenderMesh(_session.Store, p, blob.Length) : MeshDecoder.DecodeMesh(p, blob.Length);
        return md == null || md.Positions == null || md.Positions.Length == 0 ? new List<PrefabMeshPart>() : new List<PrefabMeshPart> { new PrefabMeshPart { Mesh = md } };
    }

    Brush TextureBrush(AssetId material, Dictionary<AssetId, Brush> cache)
    {
        if (material.Guid.IsEmpty) return null;
        if (cache.TryGetValue(material, out var have)) return have;
        Brush brush = null;
        try
        {
            var img = MaterialTextures.Albedo(_session.Store, material, PreviewTexSize);
            if (img != null)
            {
                var bmp = BitmapSource.Create(img.Width, img.Height, 96, 96, PixelFormats.Bgra32, null, RgbaToBgra(img.Pixels), img.Width * 4);
                bmp.Freeze();
                brush = new ImageBrush(bmp) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1), TileMode = TileMode.Tile };
                brush.Freeze();
            }
        }
        catch { brush = null; }
        cache[material] = brush;
        return brush;
    }

    static byte[] RgbaToBgra(byte[] rgba)
    {
        var o = new byte[rgba.Length];
        for (int i = 0; i + 3 < rgba.Length; i += 4) { o[i] = rgba[i + 2]; o[i + 1] = rgba[i + 1]; o[i + 2] = rgba[i]; o[i + 3] = 255; }   // opaque: alpha is often a mask (smoothness, cutout)
        return o;
    }

    // ---------- video ----------
    // ffmpeg decodes the video to raw BGRA frames (960×540, letterboxed, 30 fps) on a worker; the frames are shown at the
    // sound's clock (a stopwatch when there is no sound). The sound is pulled out once to a WAV, played by a MediaElement.
    // Without ffmpeg the cooked file is opened in the system's video player.

    const int VidW = 960, VidH = 540, VidFps = 30;
    sealed class VidJob
    {
        public Process Proc; public volatile bool Stop, Ended;
        public BlockingCollection<byte[]> Frames = new(24);
        public Stopwatch Clock = new(); public int Shown = -1;
        public WriteableBitmap Bmp; public MediaElement Audio; public bool HasAudio, AudioStarted;
        public DispatcherTimer Tick; public Button Button; public TextBlock Info;
    }
    VidJob _vid;
    static string _ffmpeg; static bool _ffmpegLooked;

    static string Ffmpeg()
    {
        if (_ffmpegLooked) return _ffmpeg;
        _ffmpegLooked = true;
        var env = Environment.GetEnvironmentVariable("FERRITE_FFMPEG");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return _ffmpeg = env;
        foreach (var d in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            try { var p = Path.Combine(d.Trim('"'), "ffmpeg.exe"); if (File.Exists(p)) return _ffmpeg = p; } catch { }
        return null;
    }

    unsafe void ShowVideoPreview(EntryItem item, EntryState st, byte[] blob)
    {
        byte[] data; string orig;
        fixed (byte* p = blob) if (!ContentExporter.Video(p, blob.Length, out data, out _, out orig)) { AddText("This video can't be read.", muted: true); return; }
        string ext = ContentExporter.VideoExtension(data, orig);
        string dir = Path.Combine(Path.GetTempPath(), "FerriteGui", "video");
        Directory.CreateDirectory(dir);
        string key = st.Id.ToString().Replace(':', '_');
        string src = Path.Combine(dir, key + ext);
        if (!File.Exists(src)) File.WriteAllBytes(src, data);

        var bmp = new WriteableBitmap(VidW, VidH, 96, 96, PixelFormats.Bgra32, null);
        var img = new Image { Source = bmp, Stretch = Stretch.Uniform, MaxHeight = 360, HorizontalAlignment = HorizontalAlignment.Left };
        // controls above the picture: on small screens the area under it is below the fold
        var bar = new WrapPanel();
        PreviewPanel.Children.Add(bar);
        var info = new TextBlock { Foreground = (Brush)FindResource("TextMuted"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        PreviewPanel.Children.Add(info);
        PreviewPanel.Children.Add(new Border
        {
            Background = Brushes.Black, CornerRadius = new CornerRadius(4), ClipToBounds = true, Margin = new Thickness(0, 2, 0, 6),
            BorderBrush = (Brush)FindResource("PanelBorder"), BorderThickness = new Thickness(1), Child = img, HorizontalAlignment = HorizontalAlignment.Left,
        });
        Button play = null;
        string ff = Ffmpeg();
        play = new Button { Content = ff != null ? "Play video" : "Open in video player", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 8) };
        play.Click += (_, _) =>
        {
            if (ff == null) { try { Process.Start(new ProcessStartInfo(src) { UseShellExecute = true }); } catch (Exception ex) { info.Text = ex.Message; } return; }
            if (_vid != null) { StopVideo(); return; }
            StartVideo(ff, src, key, dir, bmp, play, info);
        };
        bar.Children.Add(play);
        info.Text = ff != null ? $"{Path.GetFileName(item.EntryPath)} · {ext} · {data.Length:N0} bytes" : "ffmpeg wasn't found (PATH or the FERRITE_FFMPEG environment variable): the video opens in your video player instead.";
    }

    void StartVideo(string ff, string src, string key, string dir, WriteableBitmap bmp, Button button, TextBlock info)
    {
        var job = new VidJob { Bmp = bmp, Button = button, Info = info };
        _vid = job;
        button.Content = "Stop video";
        info.Text = "Starting the video…";
        string wav = Path.Combine(dir, key + ".audio.wav"), noAudio = wav + ".none";
        Task.Run(() =>
        {
            if (!File.Exists(wav) && !File.Exists(noAudio))
            {
                int rc = RunFfmpeg(ff, new[] { "-y", "-loglevel", "error", "-i", src, "-vn", "-c:a", "pcm_s16le", wav + ".part.wav" });
                if (rc == 0 && File.Exists(wav + ".part.wav") && new FileInfo(wav + ".part.wav").Length > 64) File.Move(wav + ".part.wav", wav, true);
                else { try { File.Delete(wav + ".part.wav"); File.WriteAllText(noAudio, ""); } catch { } }
            }
            if (job.Stop) return;
            var psi = new ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            foreach (var a in new[] { "-loglevel", "quiet", "-i", src, "-an",
                "-vf", $"fps={VidFps},scale={VidW}:{VidH}:force_original_aspect_ratio=decrease,pad={VidW}:{VidH}:(ow-iw)/2:(oh-ih)/2", "-f", "rawvideo", "-pix_fmt", "bgra", "-" })
                psi.ArgumentList.Add(a);
            try { job.Proc = Process.Start(psi); }
            catch (Exception ex) { job.Ended = true; Dispatcher.BeginInvoke(() => info.Text = "ffmpeg: " + ex.Message); return; }
            Dispatcher.BeginInvoke(() => BeginVideo(job, File.Exists(wav) ? wav : null));
            var stdout = job.Proc.StandardOutput.BaseStream;
            int size = VidW * VidH * 4;
            try
            {
                while (!job.Stop)
                {
                    var buf = new byte[size];
                    int got = 0;
                    while (got < size) { int r = stdout.Read(buf, got, size - got); if (r <= 0) break; got += r; }
                    if (got < size) break;
                    job.Frames.Add(buf);
                }
            }
            catch { }
            job.Ended = true;
            try { if (!job.Proc.HasExited) job.Proc.Kill(); } catch { }
        });
    }

    static int RunFfmpeg(string ff, string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(ff) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode;
        }
        catch { return -1; }
    }

    void BeginVideo(VidJob job, string wav)
    {
        if (_vid != job || job.Stop) return;
        if (wav != null)
        {
            job.Audio = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Volume = 0.9, Visibility = Visibility.Collapsed };
            PreviewPanel.Children.Add(job.Audio);
            job.Audio.MediaEnded += (_, _) => job.HasAudio = false;
            job.Audio.Source = new Uri(wav);
            job.Audio.Play();
            job.HasAudio = true;
        }
        job.Clock.Start();
        job.Tick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000.0 / 60) };
        job.Tick.Tick += (_, _) => VideoTick(job);
        job.Tick.Start();
        job.Info.Text = "Playing.";
    }

    void VideoTick(VidJob job)
    {
        if (_vid != job) { job.Tick?.Stop(); return; }
        double t = job.Clock.Elapsed.TotalSeconds;
        if (job.HasAudio && job.Audio != null)
        {
            var pos = job.Audio.Position.TotalSeconds;
            if (pos > 0) { job.AudioStarted = true; t = pos; }
            else if (!job.AudioStarted) { job.Clock.Restart(); t = 0; }   // the sound hasn't started yet: hold the picture
        }
        int want = (int)(t * VidFps);
        byte[] frame = null;
        while (job.Shown < want && job.Frames.TryTake(out var f)) { frame = f; job.Shown++; }
        if (frame != null) job.Bmp.WritePixels(new Int32Rect(0, 0, VidW, VidH), frame, VidW * 4, 0);
        if (job.Ended && job.Frames.Count == 0 && (!job.HasAudio || job.Audio == null))
        {
            StopVideo();
            job.Info.Text = "Finished.";
        }
    }

    void StopVideo()
    {
        var job = _vid;
        _vid = null;
        if (job == null) return;
        job.Stop = true;
        job.Tick?.Stop();
        try { if (job.Proc != null && !job.Proc.HasExited) job.Proc.Kill(); } catch { }
        while (job.Frames.TryTake(out _)) { }
        try { job.Audio?.Stop(); if (job.Audio != null) job.Audio.Source = null; } catch { }
        job.Button.Content = "Play video";
    }
}
