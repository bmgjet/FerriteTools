using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ferrite.Content.Format;

public static class MeshSummaryFormat
{
	public const uint Magic = 1297304902u;

	public const ushort Version = 1;

	public static MeshSummaryEntry From(in AssetId id, in CookedMesh mesh)
	{
		return new MeshSummaryEntry
		{
			Mesh = id,
			BoundsCenter = mesh.BoundsCenter,
			BoundsExtents = mesh.BoundsExtents,
			VertexCount = mesh.VertexCount,
			SubMeshCount = mesh.SubMeshes.Length,
			Flags = mesh.Flags
		};
	}

	public static byte[] Write(ReadOnlySpan<MeshSummaryEntry> entries)
	{
		MeshSummaryHeader value = new MeshSummaryHeader
		{
			Magic = 1297304902u,
			Version = 1,
			HeaderSize = (uint)Unsafe.SizeOf<MeshSummaryHeader>()
		};
		value.Entries = new CookedSection
		{
			Offset = Unsafe.SizeOf<MeshSummaryHeader>(),
			Count = entries.Length
		};
		value.TotalSize = value.Entries.Offset + (long)entries.Length * (long)Unsafe.SizeOf<MeshSummaryEntry>();
		byte[] array = new byte[value.TotalSize];
		MemoryMarshal.Write(array, in value);
		MemoryMarshal.AsBytes(entries).CopyTo(array.AsSpan((int)value.Entries.Offset));
		return array;
	}
}
