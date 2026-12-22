# FerriteTools

Tools and libraries for the content of Rust's new **Ferrite** engine: the `data\content\*.fpack` packs of the client
and server, and their `store` folder. Browse and preview everything in the content, export it to ordinary files, edit
textures, text and audio, or build the libraries into your own tools.

**By bmgjet.** Free to use in free projects; not allowed in paid projects; credit bmgjet. See [Licence](#licence).

![icon](ferrite-core-inductor.ico)

## What's in it

| | |
|---|---|
| **Ferrite Content Editor** (`FerriteContentEditor.exe`) | A Windows app with a dark theme. Open the game folder, filter the 400,000+ entries by pack, kind or name, and preview them: textures, **prefabs, models and meshes in 3D** (drag to turn, wheel to zoom, with their textures), **videos** with sound, audio, text, the **string pool** and script index as scrollable lists, and any cooked asset as a JSON tree. Export entries, replace textures, text, audio or raw blobs, and save the changes as an overlay content folder. |
| **`ferrite` command line** | List, find, describe and export content in bulk; edit entries into an overlay folder; inspect single pack and bucket files. |
| **Libraries** | `Ferrite.Content` (readers), `Ferrite.Export` (exporters, prefab-to-meshes, textures), `Ferrite.Edit` (overlay editing), `Ferrite.Core` (containers). See [docs/LIBRARY.md](docs/LIBRARY.md). |

## Download and run

Download the latest release zip from the repository's **Releases** page and unzip it anywhere.

- **Ferrite Content Editor:** run `FerriteContentEditor.exe`, then **Open content folder…** and pick your Rust folder (or
  its `data\content`). You can also drag a folder onto the exe, or pass it on the command line. The app is
  self-contained: it needs no .NET install. Windows 10 or 11, 64-bit.
- **Command line:** `ferrite.exe` in the same folder (also self-contained).
- **Video previews** use [ffmpeg](https://ffmpeg.org/) when it is on your PATH (or set `FERRITE_FFMPEG` to `ffmpeg.exe`);
  without it, the video opens in your normal video player.
- **Libraries:** the `lib` folder of the zip, and [docs/LIBRARY.md](docs/LIBRARY.md) for how to use them.

The editor never changes the game's files: edits are staged in memory, and **Save overlay…** writes a separate
content folder (changed files written, the rest hardlinked or copied).

## Ferrite Content Editor

- **Browse:** filter by pack (client / server), kind, path text, or only edited entries. Click a column heading (Size, Path, Kind …) to sort by it;
  click again to reverse the order.
- **3D preview:** Prefab, Model (e.g. `.fbx`), Scene, RenderMesh and Mesh entries are drawn in 3D with their colour
  textures, the way the game shows them up close: rigged models posed by their bones, and lower LOD levels, shadow proxies and
  rotor blur discs left out.
  Effects and script-only prefabs say they have no visible meshes. The JSON tree of the asset is shown under the view.
- **Videos:** VideoClip entries play in the preview with their sound (ffmpeg), or open in your video player.
- **Textures, audio, text:** picture previews, audio playback, a text editor with **Apply**.
  Double-click an AudioClip row or press **Play** to play it from the start. Selecting another row stops playback.
  Audio uses `ffplay.exe` beside `ffmpeg.exe` when available and falls back to Windows playback otherwise.
- **Tables:** the StringPool (every prefab and asset path with its id) and the ScriptIndex as scrollable text.
- **Export…** writes an entry as ordinary files; **Export raw blob…** the cooked bytes; **Export glTF…** a
  Prefab, Model or Scene as one `.glb` with textures, skeleton and its own animations (Blender, Godot, Unity …).
- **Replace:** PNG for GPU textures, OGG / WAV for audio, text for text entries, any file for a raw blob.
- **Save overlay…** writes the edited content folder.

## Command line

```powershell
ferrite help
```

(`ferrite.exe` from the release; from source: `dotnet src\Ferrite.Cli\bin\Release\net11.0\ferrite.dll help`.)

Commands that work on a whole content folder (the game folder or its `data\content`):

- `content <dir>`: lists each pack's entries grouped by cooked kind, with counts and sizes.
- `find <dir> <text> [--kind K] [--limit N] [--describe]`: lists entries whose source path contains the text. `--describe` also decodes each one (formats, vertex counts, generated LOD level, clip length …).
- `export <dir> <text> <outdir> [--kind K] [--limit N] [--raw] [--exact]`: writes matching entries as ordinary files under their source path:

| Kind | Output |
|---|---|
| GpuTexture, Texture | `.png` (upright, swizzled; BC5 normal maps as a normal-map picture) |
| RenderMesh | `.obj` (a generated LOD is rebuilt over its base mesh's vertices) |
| Mesh | `.server.obj` (server / physics profile) |
| AudioClip | `.ogg` (Vorbis) or `.wav` (PCM16) |
| VideoClip | `.webm` (the cooked file as is) |
| Text | its own extension |
| RenderMaterial | `.rendermaterial.json` (shader, textures as paths, constants, keywords) |
| Clip | `.anim.json` (curves with bone paths and values, events) |
| TerrainData | `.height<res>.r16`, `.height.png` (16-bit) and `.terrain.json` (layers, tree / detail prototypes, trees) |
| ConvexMesh, TriangleMeshBvh33/34 | `.collision.obj` (the mesh it was cooked from) and `.collision.json` (PhysX header) |
| Prefab, Scene, Model, Data (.asset, .mat …) | `.json` trees (GameObjects, components named from the ScriptIndex, fields, references as paths) |
| anything else, or `--raw` | `.<kind>.bin` |

In the `.json` trees every GameObject, component and object has an `id` (`#123`), and a reference inside the asset is that id.
`#123 (not in this file)` points at something the cooker left out, such as Unity's `m_PrefabInstance` records.

- `export-gltf <dir> <path> <out.glb> [--clips <text>] [--limit N] [--texture-size N]`: writes a Prefab, Model or Scene as one
  glTF file: its object tree, meshes, skeletons, colour and normal textures, and the animation clips of its own source file
  (an `.fbx`'s clips come on the skeleton they were made for). `--clips` adds clips whose file path or name contains the text, matched
  by bone name. Many of Rust's player clips were made on a skeleton of other proportions; the command says so when one doesn't fit.
- `save-script-index <dir> [file]`: some Ferrite builds ship without the script index, and then scripts have no names in the JSON
  trees. This saves the table from a content folder that has one. The copy is used whenever a content folder has none, from
  `ferrite_scriptindex.bin` beside the program or the file in the `FERRITE_SCRIPTINDEX` environment variable.

### Editing content (overlay content folder)

`Ferrite.Edit` stages replacements in memory and writes an **overlay content folder**; the source content folder is
never modified:

- `edit-text <dir> <path> <textfile> --out <overlaydir> [--pack <fpack>] [--index N] [--exact] [--all] [--copy]`
  rebuilds the FTXT container from UTF-8 text.
- `edit-audio <dir> <path> <file.ogg|file.wav> --out <overlaydir> [same options]`
  rebuilds the FACL container from Ogg Vorbis or 16-bit PCM WAV.
- `edit-texture <dir> <path> <image.png> --out <overlaydir> [same options] [--uncompressed]`
  imports a PNG with mipmaps, compressed like the texture it replaces (BC1, BC4, BC5 or BC7). `--uncompressed` keeps the exact pixels at
  several times the size; images whose sides aren't multiples of 4 are always stored that way. Cube/volume/array textures are rejected.
- `edit-blob <dir> <path> <blobfile> --out <overlaydir> [same options] [--kind K] [--force]`
  replaces the cooked blob bytes verbatim; the container magic must match unless `--force` is passed.

`<path>` is a case-insensitive substring of the entry's source path; `--exact` makes it a full path, and `*` with
`--index` ignores the path. A path can exist in both `client.fpack` and `server.fpack`; use `--pack` and/or `--index`
to select one, or `--all` to edit every match. The default is to require exactly one match. `edit-text`,
`edit-audio` and `edit-texture` only match `Text`, `AudioClip` and `GpuTexture` entries respectively; `edit-blob`
accepts any kind (optionally restricted with `--kind`).

`--out` must be a new or empty folder (on the same volume as the content unless `--copy` is used), and can be opened
directly as a content folder. Modified pack files and store files are written as real files; untouched files are
hardlinked (`--copy` copies them instead). Bucket edits that share a container append the new blob before the FBKT footer and patch the bucket
table in every pack referencing that bucket (including both client and server packs); exclusive containers are
spliced in place with offsets fixed up. Current limits: replace-only (no adding/removing entries), embedded pack
blobs are rejected, `Key` hashes are preserved, and JSON-to-binary rebuilding for materials/prefabs/etc. is not
implemented (use `edit-blob --force` to replace such blobs raw).

The single-file commands (`info`, `list`, `extract`, `verify`, `rewrite`, `rehash`, `patch-index`, `docs` …) work on
one `.fpack` or `.fblk` file through Ferrite.Core.

## Using the libraries

```csharp
using Ferrite.Content;
using Ferrite.Export;

using var store = FerriteStore.Open(@"C:\Games\Rust\data\content");
using var exporter = new ContentExporter(store);
if (store.TryFindPath("Assets/Prefabs/Deployable/Loot barrels/textures/loot_barrel_bc.tga", out var pack, out int entry))
    exporter.Export(pack, entry, @"C:\out");

// lower level
byte[] blob = store.ReadBlob(pack, entry);
unsafe { fixed (byte* p = blob) { var img = TextureDecoder.DecodeGpuTexture(p, blob.Length, maxSize: 1024); } }
```

`MeshDecoder` returns meshes in Unity space (left-handed, as cooked); `ObjWriter` converts them to OBJ's
right-handed convention by negating X and reversing the winding. `CookedJson` turns any cooked asset into a tree.

Editing stages replacements and materializes an overlay folder:

```csharp
using Ferrite.Edit;
using var session = EditSession.Open(@"C:\Games\Rust\data\content");
session.ReplaceText(pack, entry, File.ReadAllBytes("new-text.txt"));
session.ReplaceTexture(pack, entry, File.ReadAllBytes("new-image.png"));
var summary = session.Materialize(@"C:\RustOverlay");
```

The full guide, with meshes, prefabs, textures, cooked assets, tables and editing, is [docs/LIBRARY.md](docs/LIBRARY.md).

## Building from source

Needs the .NET 11 SDK (Windows for the editor).

```powershell
dotnet build FerriteTools.slnx -c Release
dotnet test tests\Ferrite.Core.Tests -c Release
```

The real-content tests read the client's `data\content` folder from `FERRITE_CONTENT` (default: the Steam install) and
write overlays under `FERRITE_TEST_TMP` (default: a folder on the same drive); without a client they are skipped.

Release builds (self-contained editor and command line, plus the libraries):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\build_release.ps1
```

| Project | Target | What it is |
|---|---|---|
| `src/Ferrite.Content` | net8.0 | The engine's pack and cooked-format readers (FerriteStore, CookedAsset, CookedRenderMesh, CookedGpuTexture, CookedClip, CookedTerrainData, …). |
| `src/Ferrite.Export` | net8.0 | Exporters with no game-engine dependency: meshes (OBJ / `MeshData`), GPU textures (RGBA, PNG), audio, video, JSON trees, `PrefabMeshes`, `GltfExporter`, `MaterialTextures`, `TableText`. |
| `src/Ferrite.Core` | net8.0, net11.0 | Pack and `.fblk` container reading and writing (FPAK v6 sections, rehash, patch-index), PNG writer and BC decoder. |
| `src/Ferrite.Edit` | net8.0, net11.0 | Overlay editing (`EditSession`, `BlobBuilders`, `BlockEncoder`, `MipChain`, `PngReader`). |
| `src/Ferrite.Cli` | net11.0 | The `ferrite` command line. |
| `src/Ferrite.Gui` | net11.0-windows | The Ferrite Content Editor (WPF). |
| `tests/Ferrite.Core.Tests` | net8.0, net11.0 | Unit tests (synthetic builders plus real-content tests when a game folder is present). |

`Ferrite.Content` is developed in the RustBuild map editor (`libs\FerriteContent`) and copied here with its
`tools\sync_ferritetools.ps1`; fixes to it are best made there.

## Licence

FerriteTools is © 2026 bmgjet. You may use it, change it and share it in **free** projects only:

- **No paid projects:** it may not be used in anything sold, paid for, or locked behind a payment or subscription.
- **Credit bmgjet:** every project or release that uses it must credit bmgjet visibly (README / About / credits), e.g.
  *"Uses FerriteTools by bmgjet."*

The full terms are in [LICENSE.md](LICENSE.md). FerriteTools is not made by or affiliated with Facepunch Studios; it
covers only the tools, never the game's content.
