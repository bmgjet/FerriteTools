# Using the FerriteTools libraries in your own tools

FerriteTools reads and edits the content of Rust's Ferrite engine: the `data\content\*.fpack` packs of the client and
server and their `store` folder. This guide shows how to use the libraries from your own .NET project.

> **Licence:** FerriteTools may not be used in paid projects, and every project that uses it must credit **bmgjet**
> (for example *"Uses FerriteTools by bmgjet."* in its README and About screen). See [LICENSE.md](../LICENSE.md).

## Which library do I need?

| Library | Target | Use it to |
|---|---|---|
| `Ferrite.Content` | net8.0 | Open a content folder, find entries by path or id, read blobs, and read the cooked formats: prefabs and other cooked assets, render meshes, GPU textures, materials, audio, animation clips, terrains, collision, the string pool and the script index. |
| `Ferrite.Export` | net8.0 | Turn cooked data into ordinary files and objects: meshes (OBJ, or `MeshData` arrays), textures (RGBA pixels, PNG), audio (OGG / WAV), video (WebM), JSON trees of assets, a prefab flattened into its meshes, a material's colour texture. No game engine needed. |
| `Ferrite.Edit` | net11.0 | Replace text, audio, textures or raw blobs, and write an overlay content folder (the original folder is never changed). |
| `Ferrite.Core` | net11.0 | Low level: the pack (`.fpack`) and bucket (`.fblk`) container formats, rehashing and index patching. Most tools don't need it directly. |

`Ferrite.Content` and `Ferrite.Export` target .NET 8, so they work in any current .NET project, including Godot 4 C#
and Unity-free tools. `Ferrite.Edit` and `Ferrite.Core` need .NET 11.

## Adding the libraries to a project

**From source** (recommended while the formats are still changing): put the FerriteTools folder next to your project
and reference the projects you need:

```xml
<ItemGroup>
  <ProjectReference Include="..\FerriteTools\src\Ferrite.Content\Ferrite.Content.csproj" />
  <ProjectReference Include="..\FerriteTools\src\Ferrite.Export\Ferrite.Export.csproj" />
</ItemGroup>
```

**From a release:** the `lib` folder of the release zip has the built DLLs. Copy the ones you need next to your project
and reference them:

```xml
<ItemGroup>
  <Reference Include="Ferrite.Content"><HintPath>lib\Ferrite.Content.dll</HintPath></Reference>
  <Reference Include="Ferrite.Export"><HintPath>lib\Ferrite.Export.dll</HintPath></Reference>
</ItemGroup>
```

`Ferrite.Core` (and `Ferrite.Edit`, which uses it) needs the `System.IO.Hashing` NuGet package: add
`<PackageReference Include="System.IO.Hashing" Version="11.0.1" />` when you reference the DLLs.

Many readers work on raw memory, so set `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` in your project when you call
the `byte*` APIs yourself.

## Opening content and finding entries

```csharp
using Ferrite.Content;
using Ferrite.Content.Format;

// the game's data\content folder (client or server)
using var store = FerriteStore.Open(@"C:\Games\Rust\data\content");
Console.WriteLine($"{store.Packs.Count} packs, {store.EntryCount:N0} entries");

// by source path (case-insensitive, as the game's assets are named)
if (store.TryFindPath("assets/bundled/prefabs/radtown/oil_barrel.prefab", out ContentPack pack, out int entry))
{
    CookedKind kind = store.KindOf(pack, entry);   // Prefab
    byte[] blob = store.ReadBlob(pack, entry);      // the cooked bytes
}

// every entry
store.ForEachEntry((p, i, path, k) => { if (k == CookedKind.AudioClip) Console.WriteLine(path); });

// all paths of one kind
List<string> prefabs = store.ListPaths(CookedKind.Prefab);
```

An entry can also be found by its `AssetId` (a GUID plus a file id), which is how cooked assets reference each other:
`store.TryFindById(id, out pack, out entry)`. Derived data has its own id: `RenderMeshFormat.Id(meshId)` is the client
render mesh of a mesh, `RenderMaterialFormat.Id(materialId)` the cooked material, `GpuTextureFormat.Id(textureId)` the
GPU texture.

## Exporting to files

`ContentExporter` writes any entry the way the command line `export` does (PNG, OBJ, OGG/WAV, WebM, JSON …):

```csharp
using Ferrite.Export;

using var exporter = new ContentExporter(store);
List<string> written = exporter.Export(pack, entry, @"C:\out");
string summary = exporter.Describe(pack, entry);   // formats, sizes, vertex counts, clip length …
```

## Textures

```csharp
byte[] blob = store.ReadBlob(pack, entry);   // a GpuTexture entry
Rgba8Image img;
unsafe { fixed (byte* p = blob) img = TextureDecoder.DecodeGpuTexture(p, blob.Length, maxSize: 1024); }
// img.Width, img.Height, img.Pixels (RGBA8, top row first)
PngWriter.WriteRgba(@"C:\out\texture.png", img);
```

## Meshes

```csharp
MeshData mesh;
unsafe { fixed (byte* p = blob) mesh = MeshDecoder.DecodeAnyRenderMesh(store, p, blob.Length); }   // a RenderMesh entry
// mesh.Positions, Normals, Uv0, Submeshes (triangle index lists) — Unity space: left-handed, Y up
File.WriteAllText(@"C:\out\mesh.obj", ObjWriter.Write(mesh));   // OBJ is right-handed: X is negated, winding reversed
```

## A whole prefab as meshes

`PrefabMeshes` walks a Prefab, Model or Scene like the game shows it up close (inactive objects, shadow proxies, rotor
blur discs and lower LOD levels are skipped) and returns each renderer's mesh, world matrix and materials:

```csharp
store.TryFindPath("assets/content/vehicles/minicopter/minicopter.entity.prefab", out var pp, out int pe);
List<PrefabMeshPart> parts = PrefabMeshes.Build(store, store.ReadBlob(pp, pe));
foreach (var part in parts)
{
    // part.Mesh (MeshData), part.World (System.Numerics.Matrix4x4, Unity space, row vectors), part.Materials (AssetId per submesh)
    var worldPos = System.Numerics.Vector3.Transform(part.Mesh.Positions[0], part.World);
    Rgba8Image albedo = MaterialTextures.Albedo(store, part.Materials.Length > 0 ? part.Materials[0] : default, maxSize: 512);
}
PrefabMeshes.Bounds(parts, out var min, out var max);
```

To draw in a right-handed engine (WPF, OpenGL, Godot …) mirror Z: use `(x, y, -z)` for positions and normals; the mirror
also turns Unity's clockwise front faces counter-clockwise, so keep the triangle order. Flip V (`1 - v`) when your
engine's textures are top row first.

## Cooked assets (prefabs, .asset, .mat …) as data

```csharp
unsafe
{
    fixed (byte* p = blob)
    {
        if (CookedAsset.TryOpen(p, blob.Length, out CookedAsset ca))
        {
            foreach (int root in ca.Roots)
            {
                CookedBlock fields = ca.FieldsOf(root);              // the GameObject's fields (m_Name, m_IsActive …)
                ReadOnlySpan<int> components = ca.ComponentsOf(root); // Transform, MeshRenderer, MonoBehaviours …
                ReadOnlySpan<int> children = ca.ChildrenOf(root);
            }
        }
    }
}
// or the whole thing as a JSON-ready tree (script names from the ScriptIndex, references as asset paths):
using var cj = new CookedJson(store);
unsafe { fixed (byte* p = blob) if (CookedAsset.TryOpen(p, blob.Length, out var ca)) Console.WriteLine(Json.Write(cj.AssetTree(ca))); }
```

Values in a `CookedBlock` are `CookedValueRef`s: strings (numbers are often stored as text, in Unity's serialized form),
maps, lists, vectors, and references (`Ref` to another asset, `LocalRef` to an object in the same asset, `NullRef`).

## String pool and script index

```csharp
byte[] sp = store.ReadTable(AssetId.StringPool);
string listing = TableText.StringPool(sp, out int count);   // "id  path" rows, as the game's prefab ids map to paths
unsafe { fixed (byte* p = sp) if (StringPoolView.TryOpen(p, sp.Length, out var view)) { uint id = view.IdAt(0); } }

byte[] si = store.ReadTable(AssetId.ScriptIndex);
string scripts = TableText.ScriptIndex(si, out int scriptCount);   // script GUID, execution order, script path
```

## Editing (overlay folders)

```csharp
using Ferrite.Edit;

using var session = EditSession.Open(@"C:\Games\Rust");   // the game folder or its data\content
session.Store.TryFindPath("assets/.../some_texture.png", out var tp, out int te);
session.ReplaceTexture(tp, te, File.ReadAllBytes("new.png"));        // PNG -> uncompressed RGBA8 GPU texture
session.ReplaceText(tp2, te2, File.ReadAllBytes("new.txt"));          // UTF-8 text
session.ReplaceAudio(ap, ae, File.ReadAllBytes("new.ogg"));           // Ogg Vorbis or 16-bit WAV
OverlaySummary result = session.Materialize(@"C:\RustOverlay");       // a new or empty folder on the same drive
```

The overlay folder is a complete content folder: changed packs and store files are real files, everything else is
hardlinked (pass `allowCopy: true` to copy instead). Point a client or server at it to use the edited content; the
original folder is never changed.

## Threads and memory

- A `FerriteStore` can be read from several threads at once (`ReadBlob`, `TryFindPath`, `TryFindById`).
- `ReadBlob` returns a new array each time: keep what you decode, not the blob.
- The `ref struct` readers (`CookedAsset`, `CookedRenderMesh`, `CookedGpuTexture` …) point into the blob: keep the blob
  pinned (`fixed`, or `store.Pin(blob)` for longer use) while you use them.

## Credits

FerriteTools by bmgjet. If you use it, credit bmgjet in your project (see [LICENSE.md](../LICENSE.md)).
