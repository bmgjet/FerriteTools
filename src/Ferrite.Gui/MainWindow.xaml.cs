using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ferrite.Content;
using Ferrite.Content.Format;
using Ferrite.Edit;
using Ferrite.Export;
using Microsoft.Win32;

namespace Ferrite.Gui;

public partial class MainWindow : Window
{
    const int PreviewImageMax = 1024;
    const int MaxTextEditorChars = 1_000_000;
    const int MaxTextPreviewChars = 400_000;
    const int MaxRawPreviewBytes = 4096;

    EditSession _session;
    PreviewService _preview;
    List<EntryItem> _items = new();
    ICollectionView _view;
    EntryItem _selected;
    System.Diagnostics.Process _player;
    MediaPlayer _nativeAudio;
    Action _playSelectedAudio;
    readonly DispatcherTimer _filterTimer;
    bool _busy;
    bool _suppressFilter;

    public MainWindow()
    {
        InitializeComponent();
        EntriesGrid.PreviewMouseDoubleClick += EntriesGrid_PreviewMouseDoubleClick;
        // fit small screens (1366×768 laptops): never larger than the work area, so the title bar and toolbar stay on screen
        var wa = SystemParameters.WorkArea;
        Width = Math.Min(Width, wa.Width * 0.96);
        Height = Math.Min(Height, wa.Height * 0.94);
        MinWidth = Math.Min(MinWidth, Width);
        MinHeight = Math.Min(MinHeight, Height);
        _filterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _filterTimer.Tick += (_, _) => { _filterTimer.Stop(); RefreshView(); };
    }

    void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Length > 1 && (Directory.Exists(args[1]) || File.Exists(args[1])))
            OpenContent(args[1]);
    }

    void Window_Closed(object sender, EventArgs e) => CleanupSession();

    void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Open Ferrite content folder (game folder or its data\\content)" };
        if (dlg.ShowDialog(this) == true) OpenContent(dlg.FolderName);
    }

    async void OpenContent(string dir)
    {
        if (_busy) return;
        string resolved;
        try { resolved = EditSession.ResolveContentDir(dir); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Open content folder", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (_session != null && _session.HasChanges)
        {
            var ans = MessageBox.Show(this, "Discard the staged edits and open another content folder?", "Open content folder",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ans != MessageBoxResult.Yes) return;
        }

        CleanupSession();
        try
        {
            _session = EditSession.Open(resolved);
            _preview = new PreviewService(_session.Store);
        }
        catch (Exception ex)
        {
            CleanupSession();
            MessageBox.Show(this, ex.Message, "Open content folder", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        ContentPathText.Text = _session.ContentDir;
        _busy = true;
        OpenButton.IsEnabled = false;
        SaveOverlayButton.IsEnabled = false;
        StatusText.Text = "Loading entries…";
        LoadInfoText.Text = "";
        try
        {
            var session = _session;
            var items = await Task.Run(() => LoadItems(session));
            if (!ReferenceEquals(session, _session)) return;
            _items = items;
            _view = CollectionViewSource.GetDefaultView(_items);
            _view.Filter = FilterItem;
            PopulateCombos();
            EntriesGrid.ItemsSource = _view;
            foreach (var column in EntriesGrid.Columns) column.SortDirection = null;   // a new folder starts in pack order
            UpdateStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Open content folder", MessageBoxButton.OK, MessageBoxImage.Error);
            CleanupSession();
        }
        finally
        {
            _busy = false;
            OpenButton.IsEnabled = true;
            if (_session != null) UpdateStatus();
        }
    }

    static List<EntryItem> LoadItems(EditSession session)
    {
        var store = session.Store;
        var list = new List<EntryItem>(store.EntryCount);
        foreach (var p in store.Packs)
        {
            for (int i = 0; i < p.EntryCount; i++)
            {
                var e = p.Entries[i];
                if (e.IsTombstone) continue;
                string path = store.PathOf(p, i) ?? "";
                list.Add(new EntryItem(p, i, path, e.Kind, e.BlobLength, e.BlobFile, session.IsEntryEdited(p, i)));
            }
        }
        return list;
    }

    void PopulateCombos()
    {
        _suppressFilter = true;
        try
        {
            PackCombo.Items.Clear();
            PackCombo.Items.Add("All packs");
            foreach (var name in _items.Select(x => x.PackName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                PackCombo.Items.Add(name);
            PackCombo.SelectedIndex = 0;

            KindCombo.Items.Clear();
            KindCombo.Items.Add("All kinds");
            foreach (var kind in _items.Select(x => x.Kind).Distinct().OrderBy(k => (ushort)k))
                KindCombo.Items.Add(kind.ToString());
            KindCombo.SelectedIndex = 0;
            SearchBox.Text = "";
            EditedOnlyCheck.IsChecked = false;
        }
        finally { _suppressFilter = false; }
    }

    bool FilterItem(object o)
    {
        if (o is not EntryItem it) return false;
        if (PackCombo.SelectedItem is string pack && pack != "All packs"
            && !it.PackName.Equals(pack, StringComparison.OrdinalIgnoreCase)) return false;
        if (KindCombo.SelectedItem is string kind && kind != "All kinds" && it.KindName != kind) return false;
        if (EditedOnlyCheck.IsChecked == true && !it.Edited) return false;
        string s = SearchBox.Text.Trim();
        if (s.Length > 0 && it.EntryPath.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0) return false;
        return true;
    }

    void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFilter) return;
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressFilter || _view == null) return;
        RefreshView();
    }

    void RefreshView()
    {
        if (_view == null) return;
        var sel = _selected;
        try
        {
            _view.Refresh();
            if (sel != null && FilterItem(sel))
            {
                if (!ReferenceEquals(EntriesGrid.SelectedItem, sel)) EntriesGrid.SelectedItem = sel;
            }
            else if (sel != null)
            {
                EntriesGrid.SelectedItem = null;
            }
        }
        catch { }
        UpdateStatus();
    }

    void UpdateStatus()
    {
        if (_session == null)
        {
            StatusText.Text = "Ready. Open a content folder (the game folder or its data\\content).";
            LoadInfoText.Text = "";
            SaveOverlayButton.IsEnabled = false;
            return;
        }
        int shown = 0;
        try { if (_view != null) shown = _view.Cast<object>().Count(); } catch { }
        int edited = _session.EditedEntryCount;
        StatusText.Text = $"{shown:N0} of {_items.Count:N0} entries shown · {edited} edited · {_session.ContentDir}";
        LoadInfoText.Text = $"{_items.Count:N0} entries · {edited} edited";
        if (!_busy) SaveOverlayButton.IsEnabled = _session.HasChanges;
    }

    void EntriesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var item = EntriesGrid.SelectedItem as EntryItem;
        if (ReferenceEquals(item, _selected)) return;
        _selected = item;
        ShowPreview(item);
    }

    /// <summary>Column header click: sorts by that column's value (sizes by bytes, not their text); a second click reverses it.</summary>
    void EntriesGrid_Sorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;   // never the grid's own sort: it goes through reflection, slow for 400,000+ entries
        if (_busy || _view is not ListCollectionView view) return;
        var first = EntryComparer.FirstDirection(e.Column.SortMemberPath);
        var direction = e.Column.SortDirection == null ? first
            : e.Column.SortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        try
        {
            view.CustomSort = new EntryComparer(e.Column.SortMemberPath, direction);
            foreach (var column in EntriesGrid.Columns) column.SortDirection = null;
            e.Column.SortDirection = direction;
        }
        finally { System.Windows.Input.Mouse.OverrideCursor = null; }
        // keep the selected entry in sight; without one, start at the top of the new order
        var show = EntriesGrid.SelectedItem ?? (view.Count > 0 ? view.GetItemAt(0) : null);
        if (show != null) EntriesGrid.ScrollIntoView(show);
    }

    void EntriesGrid_PreviewMouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_busy || e.ChangedButton != System.Windows.Input.MouseButton.Left ||
            _playSelectedAudio == null || e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(EntriesGrid, source) is not DataGridRow row ||
            row.Item is not EntryItem item || item.Kind != CookedKind.AudioClip ||
            !ReferenceEquals(item, _selected) || !ReferenceEquals(item, EntriesGrid.SelectedItem)) return;

        e.Handled = true;
        _playSelectedAudio();
    }

    // ---------- preview pane ----------

    void StopAudio()
    {
        _nativeAudio?.Close();
        _nativeAudio = null;
        var p = _player;
        _player = null;
        if (p == null) return;
        try { if (!p.HasExited) p.Kill(); }
        catch (InvalidOperationException) { }
    }

    async Task PlayAudioAsync(string path, TextBlock status)
    {
        StopAudio();
        var ff = Ffmpeg();
        var exe = ff == null ? null : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(ff)), "ffplay.exe");
        if (!File.Exists(exe))
        {
            // Keep native playback available without an FFmpeg installation.
            var native = _nativeAudio = new MediaPlayer { Volume = 0.9 };
            native.MediaFailed += (_, e) =>
            {
                if (_nativeAudio == native)
                    status.Text = $"Windows playback failed: {e.ErrorException.Message} Try an FFmpeg build with ffplay.exe.";
            };
            native.MediaEnded += (_, _) => { if (_nativeAudio == native) status.Text = "Finished"; };
            try
            {
                status.Text = "Playing…";
                native.Open(new Uri(path, UriKind.Absolute));
                native.Play();
            }
            catch (Exception ex) { status.Text = ex.Message; }
            return;
        }

        using var p = new System.Diagnostics.Process();
        _player = p;
        try
        {
            p.StartInfo = new System.Diagnostics.ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
                ArgumentList = { "-nodisp", "-autoexit", "-loglevel", "error", "-volume", "80", "-protocol_whitelist", "file", "-f",
                    Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase) ? "ogg" : "wav", "-i", path }
            };
            p.Start();
            status.Text = "Playing…";
            var errors = (await p.StandardError.ReadToEndAsync()).Replace("\u001b[2K", "").Trim();
            await p.WaitForExitAsync();
            if (_player == p) status.Text = !string.IsNullOrWhiteSpace(errors) ? errors.Trim() :
                p.ExitCode == 0 ? "Finished" : $"Playback failed ({p.ExitCode})";
        }
        catch (Exception ex) { if (_player == p) status.Text = ex.Message; }
        finally { if (_player == p) _player = null; }
    }

    void StopPlayer()
    {
        _playSelectedAudio = null;
        StopAudio();
        StopVideo();   // Previews.cs
    }

    void ShowPreview(EntryItem item)
    {
        StopPlayer();
        PreviewPanel.Children.Clear();
        if (item == null || _session == null)
        {
            AddText("Select an entry on the left to preview it. Edits are staged in memory; use \"Save overlay…\" to write a content folder with the modified packs/store files (everything else is hardlinked).", muted: true);
            return;
        }

        EntryState st;
        try { st = _session.GetEntry(item.Pack, item.Index); }
        catch (Exception ex) { AddText($"Couldn't read entry metadata: {ex.Message}"); return; }
        item.UpdateState(st.IsEdited, st.BlobLength);
        byte[] blob = null;
        string readError = null;
        try { blob = _session.ReadBlob(item.Pack, item.Index); }
        catch (Exception ex) { readError = ex.Message; }

        AddText(st.Kind.ToString() + "  —  " + item.EntryPath, bold: true, size: 15);
        string location = st.IsBucket ? $"bucket {st.Kind}/{st.BlobFile}.fblk" : st.IsOwnFile ? "store/blobs/<sha256>" : "embedded in pack";
        AddText($"{item.PackName}[{item.Index}]  ·  {st.Id}\n{st.BlobLength:N0} bytes  ·  {location}  ·  {(st.IsEdited ? "EDITED (staged)" : "original")}\nblob sha256: {st.BlobHashHex}", size: 11, muted: true);

        if (readError != null)
            AddText($"Couldn't read blob: {readError}");
        else if (blob == null)
            AddText("(no blob data)");
        else
        {
            try { AddText(_preview.Describe(st.Kind, st.Id, st.BlobLength, blob), size: 11); }
            catch (Exception ex) { AddText($"Describe failed: {ex.Message}", size: 11, muted: true); }
        }

        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        PreviewPanel.Children.Add(buttons);
        AddButton(buttons, "Export…", () => ExportEntry(item, st, blob));
        AddButton(buttons, "Export raw blob…", () => ExportRaw(item, st, blob));
        if (st.Kind is CookedKind.Prefab or CookedKind.Model or CookedKind.Scene) AddButton(buttons, "Export glTF…", () => ExportGltf(item, st, blob));
        AddButton(buttons, "Replace raw blob…", () => ReplaceRaw(item));

        if (blob == null) return;

        switch (st.Kind)
        {
            case CookedKind.Text:
                ShowTextPreview(item, blob);
                break;
            case CookedKind.GpuTexture:
            case CookedKind.Texture:
                ShowTexturePreview(item, st, blob);
                break;
            case CookedKind.AudioClip:
                ShowAudioPreview(item, st, blob);
                break;
            case CookedKind.StringPool:
            case CookedKind.ScriptIndex:
                ShowTablePreview(st, blob);   // Previews.cs
                break;
            case CookedKind.Prefab:
            case CookedKind.Model:
            case CookedKind.Scene:
                Show3DPreview(item, st, blob);   // Previews.cs
                ShowJsonPreview(item, st, blob);
                break;
            case CookedKind.RenderMesh:
            case CookedKind.Mesh:
                Show3DPreview(item, st, blob);
                break;
            case CookedKind.VideoClip:
                ShowVideoPreview(item, st, blob);   // Previews.cs
                break;
            default:
                if (IsJsonPreviewKind(st.Kind)) ShowJsonPreview(item, st, blob);
                else
                {
                    AddText("Hex preview (first bytes):", muted: true);
                    AddTextBox(HexPreview(blob, MaxRawPreviewBytes), editable: false, mono: true);
                }
                break;
        }
    }

    static bool IsJsonPreviewKind(CookedKind k) => k is CookedKind.Prefab or CookedKind.Scene or CookedKind.Data
        or CookedKind.StringPool or CookedKind.Model or CookedKind.Clip or CookedKind.RenderMaterial or CookedKind.LodMeshes
        or CookedKind.TerrainData or CookedKind.LodGroups or CookedKind.PrefabAttributes or CookedKind.ConvexMesh
        or CookedKind.TriangleMeshBvh33 or CookedKind.TriangleMeshBvh34 or CookedKind.GeneratedLods
        or CookedKind.MeasuredLods or CookedKind.LodChain;

    void ShowTextPreview(EntryItem item, byte[] blob)
    {
        if (!TryExtractText(blob, out string text))
        {
            AddText("The blob is not a valid FTXT (Text) container; use Replace raw blob… to override.");
            return;
        }
        bool editable = text.Length <= MaxTextEditorChars;
        var tb = AddTextBox(text, editable: editable, mono: true);
        if (!editable)
        {
            AddText($"Text is too large to edit in the preview ({text.Length:N0} chars; limit {MaxTextEditorChars:N0}).", muted: true);
            return;
        }
        var bar = new WrapPanel();
        PreviewPanel.Children.Add(bar);
        AddButton(bar, "Apply text", () =>
        {
            try
            {
                _session.ReplaceText(item.Pack, item.Index, Encoding.UTF8.GetBytes(tb.Text));
                item.Edited = true;
                UpdateStatus();
                ShowPreview(item);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Replace text failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
        AddText("Apply rebuilds the FTXT container (UTF-8 data, name and flags preserved).", muted: true, size: 11);
    }

    void ShowTexturePreview(EntryItem item, EntryState st, byte[] blob)
    {
        byte[] png = null;
        try { png = _preview.RenderPng(st.Kind, blob, PreviewImageMax); }
        catch (Exception ex) { AddText($"Texture preview failed: {ex.Message}", muted: true); }
        if (png == null)
        {
            AddText("Couldn't decode this texture for preview (unsupported codec or malformed blob).", muted: true);
            return;
        }
        try
        {
            var bmp = new BitmapImage();
            using (var ms = new MemoryStream(png))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
            }
            PreviewPanel.Children.Add(new Image
            {
                Source = bmp, MaxWidth = 720, MaxHeight = 720, Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 4, 0, 8),
            });
        }
        catch (Exception ex) { AddText($"Preview image failed: {ex.Message}", muted: true); return; }

        if (st.Kind == CookedKind.GpuTexture)
        {
            var bar = new WrapPanel();
            PreviewPanel.Children.Add(bar);
            AddButton(bar, "Replace with PNG…", () =>
            {
                var dlg = new OpenFileDialog { Title = "Replace GPU texture with PNG", Filter = "PNG image|*.png|All files|*.*" };
                if (dlg.ShowDialog(this) != true) return;
                try
                {
                    _session.ReplaceTexture(item.Pack, item.Index, File.ReadAllBytes(dlg.FileName));
                    item.Edited = true;
                    UpdateStatus();
                    ShowPreview(item);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "Replace texture failed", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            });
            AddText("The PNG is compressed and given mipmaps like the texture it replaces (sides that aren't multiples of 4 stay uncompressed). Cube, volume and array textures can't be replaced.", muted: true, size: 11);
        }
        else
        {
            AddText("Plain Texture entries are FTEX containers; PNG replacement is only supported for GpuTexture entries.", muted: true, size: 11);
        }
    }

    void ShowAudioPreview(EntryItem item, EntryState st, byte[] blob)
    {
        string audioFile = null;
        try
        {
            var files = _preview.ExportBlobToTemp(st.Kind, st.Id, item.EntryPath, blob);
            audioFile = files.FirstOrDefault(f => f.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                ?? files.FirstOrDefault();
        }
        catch (Exception ex) { AddText($"Audio export for playback failed: {ex.Message}", muted: true); }

        if (audioFile != null && File.Exists(audioFile))
        {
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,6) };
            var bar = new WrapPanel();
            PreviewPanel.Children.Add(bar);
            PreviewPanel.Children.Add(status);
            _playSelectedAudio = () => { _ = PlayAudioAsync(audioFile, status); };
            AddButton(bar, "Play", _playSelectedAudio);
            AddButton(bar, "Stop", () => { StopAudio(); status.Text = "Stopped"; });
        }
        else AddText("Couldn't export the audio stream for playback preview.", muted: true);

        var replaceBar = new WrapPanel();
        PreviewPanel.Children.Add(replaceBar);
        AddButton(replaceBar, "Replace audio…", () =>
        {
            var dlg = new OpenFileDialog { Title = "Replace audio clip", Filter = "Audio (*.ogg;*.wav)|*.ogg;*.wav|All files|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                _session.ReplaceAudio(item.Pack, item.Index, File.ReadAllBytes(dlg.FileName));
                item.Edited = true;
                UpdateStatus();
                ShowPreview(item);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Replace audio failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
        AddText("Accept Ogg Vorbis (.ogg) or 16-bit PCM RIFF/WAVE (.wav); the FACL container is rebuilt with new channels/frequency/frames and the template's flags/load type/name.", muted: true, size: 11);
    }

    void ShowJsonPreview(EntryItem item, EntryState st, byte[] blob)
    {
        try
        {
            var files = _preview.ExportBlobToTemp(st.Kind, st.Id, item.EntryPath, blob);
            string file = files.FirstOrDefault(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                ?? files.FirstOrDefault();
            if (file == null || !File.Exists(file))
            {
                AddText("No readable JSON export was produced for this blob (use Export… to write whatever the exporter supports).", muted: true);
                return;
            }
            string text = ReadPreviewText(file, MaxTextPreviewChars, out bool truncated);
            if (truncated) AddText($"JSON preview truncated to the first {MaxTextPreviewChars:N0} characters (use Export… for the full file).", muted: true, size: 11);
            AddTextBox(text, editable: false, mono: true);
        }
        catch (Exception ex) { AddText($"JSON preview failed: {ex.Message}", muted: true); }
    }

    // ---------- buttons ----------

    void ExportEntry(EntryItem item, EntryState st, byte[] blob)
    {
        if (blob == null) { MessageBox.Show(this, "No blob data to export.", "Export", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var dlg = new OpenFolderDialog { Title = "Choose an export folder" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var files = _preview.ExportBlob(st.Kind, st.Id, item.EntryPath, blob, dlg.FolderName);
            if (files.Count == 0) MessageBox.Show(this, "No files were written (the blob could not be decoded or exported).", "Export", MessageBoxButton.OK, MessageBoxImage.Information);
            else MessageBox.Show(this, "Wrote:\n" + string.Join("\n", files), "Export", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    void ExportGltf(EntryItem item, EntryState st, byte[] blob)
    {
        if (blob == null) { MessageBox.Show(this, "No blob data to export.", "Export glTF", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var dlg = new SaveFileDialog { Title = "Export as glTF", Filter = "glTF binary (*.glb)|*.glb", FileName = Path.GetFileNameWithoutExtension(item.EntryPath) + ".glb" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
            var gltf = new GltfExporter(_session.Store);
            var clips = gltf.OwnClips(st.Id.Guid);
            var r = gltf.Export(blob, clips.Select(c => _session.Store.ReadBlob(c.pack, c.entry)), clips.Count);
            System.Windows.Input.Mouse.OverrideCursor = null;
            if (r == null) { MessageBox.Show(this, "This asset couldn't be read.", "Export glTF", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            File.WriteAllBytes(dlg.FileName, r.Glb);
            MessageBox.Show(this, $"{r.Meshes:N0} meshes, {r.Skins} skeletons, {r.Textures} textures, {r.Clips.Count} animation clips\n\nWrote:\n{dlg.FileName}", "Export glTF", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { System.Windows.Input.Mouse.OverrideCursor = null; MessageBox.Show(this, ex.Message, "Export glTF failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    void ExportRaw(EntryItem item, EntryState st, byte[] blob)
    {
        if (blob == null) { MessageBox.Show(this, "No blob data to export.", "Export raw blob", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        string baseName = Path.GetFileNameWithoutExtension(item.EntryPath);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = st.Kind.ToString();
        var dlg = new SaveFileDialog
        {
            Title = "Export raw cooked blob", Filter = "Cooked blob (*.bin)|*.bin|All files|*.*",
            FileName = baseName + "." + st.Kind + ".bin", AddExtension = true,
        };
        if (dlg.ShowDialog(this) != true) return;
        try { File.WriteAllBytes(dlg.FileName, blob); MessageBox.Show(this, $"Wrote {blob.Length:N0} bytes to:\n{dlg.FileName}", "Export raw blob", MessageBoxButton.OK, MessageBoxImage.Information); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Export raw blob failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    void ReplaceRaw(EntryItem item)
    {
        var dlg = new OpenFileDialog { Title = "Replace raw cooked blob (same container magic required)", Filter = "All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            _session.ReplaceBlob(item.Pack, item.Index, File.ReadAllBytes(dlg.FileName), validateMagic: true);
            item.Edited = true;
            UpdateStatus();
            ShowPreview(item);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Replace raw blob failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    void SaveOverlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (_session == null || !_session.HasChanges)
        {
            MessageBox.Show(this, "No staged edits yet.", "Save overlay", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new OpenFolderDialog { Title = "Choose a new/empty overlay folder (same volume as the content folder)" };
        if (dlg.ShowDialog(this) != true) return;
        string outDir = dlg.FolderName;
        OverlaySummary summary;
        try { summary = _session.Materialize(outDir); }
        catch (IOException ex)
        {
            var ans = MessageBox.Show(this,
                ex.Message + "\n\nCopy all untouched files instead? The store can be tens of GB.",
                "Save overlay", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (ans != MessageBoxResult.Yes) return;
            try { summary = _session.Materialize(outDir, allowCopy: true); }
            catch (Exception ex2) { MessageBox.Show(this, ex2.Message, "Save overlay failed", MessageBoxButton.OK, MessageBoxImage.Error); return; }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Save overlay failed", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        MessageBox.Show(this,
            $"Overlay saved to:\n{outDir}\n\nReal files written: {summary.PacksWritten} pack(s), {summary.StoreFilesWritten} store file(s)\nUntouched files: {summary.FilesLinked:N0} hardlinked, {summary.FilesCopied:N0} copied\n\nThe original content folder was not modified.",
            "Overlay saved", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- UI helpers ----------

    void AddText(string text, bool bold = false, double size = 12, bool muted = false)
    {
        PreviewPanel.Children.Add(new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = (Brush)FindResource(muted ? "TextMuted" : "TextPrimary"),
            Margin = new Thickness(0, 0, 0, 6),
        });
    }

    TextBox AddTextBox(string text, bool editable, bool mono)
    {
        var tb = new TextBox
        {
            Text = text, AcceptsReturn = true, IsReadOnly = !editable,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 420, MinHeight = 90,
            FontFamily = mono ? new FontFamily("Consolas") : new FontFamily("Segoe UI"),
            FontSize = 12, Margin = new Thickness(0, 4, 0, 6),
            Background = (Brush)FindResource("AppBackground"), Foreground = (Brush)FindResource("TextPrimary"),
        };
        PreviewPanel.Children.Add(tb);
        return tb;
    }

    static void AddButton(Panel panel, string text, Action action)
    {
        var button = new Button { Content = text, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 8) };
        button.Click += (_, _) => action();
        panel.Children.Add(button);
    }

    static string HexPreview(byte[] blob, int maxBytes)
    {
        int n = Math.Min(blob.Length, maxBytes);
        var sb = new StringBuilder(n * 4 + 64);
        for (int off = 0; off < n; off += 16)
        {
            sb.Append(off.ToString("X8")).Append("  ");
            for (int i = 0; i < 16; i++)
            {
                if (off + i < n) sb.Append(blob[off + i].ToString("X2")).Append(' ');
                else sb.Append("   ");
                if (i == 7) sb.Append(' ');
            }
            sb.Append(' ');
            for (int i = 0; i < 16 && off + i < n; i++)
            {
                byte c = blob[off + i];
                sb.Append(c is >= 32 and < 127 ? (char)c : '.');
            }
            sb.AppendLine();
        }
        if (blob.Length > n) sb.Append($"… +{blob.Length - n:N0} more bytes (use Export raw blob… for the whole blob)");
        return sb.ToString();
    }

    static unsafe bool TryExtractText(byte[] blob, out string text)
    {
        text = "";
        fixed (byte* p = blob)
        {
            if (!CookedText.TryOpen(p, blob.Length, out CookedText tx)) return false;
            text = Encoding.UTF8.GetString(tx.Data);
            return true;
        }
    }

    static string ReadPreviewText(string file, int maxChars, out bool truncated)
    {
        truncated = false;
        using var sr = new StreamReader(file, Encoding.UTF8);
        var buf = new char[maxChars + 1];
        int n = sr.ReadBlock(buf, 0, buf.Length);
        if (n > maxChars) { truncated = true; n = maxChars; }
        return new string(buf, 0, n);
    }

    void CleanupSession()
    {
        _filterTimer?.Stop();
        StopPlayer();
        if (PreviewPanel != null) PreviewPanel.Children.Clear();
        _selected = null;
        _items = new List<EntryItem>();
        _view = null;
        if (EntriesGrid != null) EntriesGrid.ItemsSource = null;
        if (PackCombo != null) PackCombo.Items.Clear();
        if (KindCombo != null) KindCombo.Items.Clear();
        try { _preview?.Dispose(); } catch { }
        _preview = null;
        try { _session?.Dispose(); } catch { }
        _session = null;
        if (ContentPathText != null) ContentPathText.Text = "(no content folder open)";
        if (StatusText != null) UpdateStatus();
    }
}
