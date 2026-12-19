using System;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedMesh
{
	private unsafe readonly byte* _base;

	private unsafe ref readonly MeshHeader H => ref *(MeshHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public MeshFlags Flags => H.Flags;

	public int VertexCount => H.VertexCount;

	public int IndexCount => H.IndexCount;

	public Vector3 BoundsCenter => H.BoundsCenter;

	public Vector3 BoundsExtents => H.BoundsExtents;

	public bool Index32 => (H.Flags & MeshFlags.Index32) != 0;

	public unsafe ReadOnlySpan<MeshStream> Streams => new ReadOnlySpan<MeshStream>(_base + H.Streams.Offset, (int)H.Streams.Count);

	public unsafe ReadOnlySpan<MeshSubMesh> SubMeshes => new ReadOnlySpan<MeshSubMesh>(_base + H.SubMeshes.Offset, (int)H.SubMeshes.Count);

	public unsafe ReadOnlySpan<byte> Name => new ReadOnlySpan<byte>(_base + H.Name.Offset, (int)H.Name.Count);

	public unsafe ReadOnlySpan<MeshLayoutAttribute> Layout
	{
		get
		{
			if (H.Version < 2)
			{
				return default;
			}
			return new ReadOnlySpan<MeshLayoutAttribute>(_base + H.Layout.Offset, (int)H.Layout.Count);
		}
	}

	public unsafe ReadOnlySpan<ushort> Indices16
	{
		get
		{
			if (!Index32)
			{
				return new ReadOnlySpan<ushort>(_base + H.Indices.Offset, (int)H.Indices.Count);
			}
			return default;
		}
	}

	public unsafe ReadOnlySpan<uint> Indices32
	{
		get
		{
			if (!Index32)
			{
				return default;
			}
			return new ReadOnlySpan<uint>(_base + H.Indices.Offset, (int)H.Indices.Count);
		}
	}

	public unsafe ReadOnlySpan<Vector3> Positions
	{
		get
		{
			if (!TryGetStream(MeshAttribute.Position, out var stream) || stream.Format != MeshComponentFormat.Float32 || stream.Dimension != 3 || stream.Stride != sizeof(Vector3))
			{
				return default;
			}
			return new ReadOnlySpan<Vector3>(_base + stream.Offset, H.VertexCount);
		}
	}

	private unsafe CookedMesh(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedMesh mesh)
	{
		mesh = default;
		if (data == null || length < MeshFormat.HeaderSizeV1)
		{
			return false;
		}
		ref MeshHeader reference = ref *(MeshHeader*)data;
		if (reference.Magic != 1213418822 || reference.Kind != CookedKind.Mesh || reference.TotalSize > length)
		{
			return false;
		}
		bool flag = reference.Version == 2 && reference.HeaderSize == sizeof(MeshHeader) && length >= sizeof(MeshHeader);
		if (!flag && (reference.Version != 1 || reference.HeaderSize != MeshFormat.HeaderSizeV1))
		{
			return false;
		}
		long totalSize = reference.TotalSize;
		int elementSize = (((reference.Flags & MeshFlags.Index32) != 0) ? 4 : 2);
		if (!CookedAsset.InBounds(in reference.Streams, sizeof(MeshStream), totalSize) || !CookedAsset.InBounds(in reference.SubMeshes, sizeof(MeshSubMesh), totalSize) || !CookedAsset.InBounds(in reference.Indices, elementSize, totalSize) || !CookedAsset.InBounds(in reference.VertexData, 1, totalSize) || !CookedAsset.InBounds(in reference.Name, 1, totalSize) || (flag && !CookedAsset.InBounds(in reference.Layout, sizeof(MeshLayoutAttribute), totalSize)))
		{
			return false;
		}
		if (reference.VertexCount < 0 || reference.IndexCount != reference.Indices.Count)
		{
			return false;
		}
		ReadOnlySpan<MeshStream> readOnlySpan = new ReadOnlySpan<MeshStream>(data + reference.Streams.Offset, (int)reference.Streams.Count);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			ref readonly MeshStream reference2 = ref readOnlySpan[i];
			if (reference2.Offset < reference.VertexData.Offset || reference2.Stride <= 0 || reference2.Offset + (long)reference2.Stride * (long)reference.VertexCount > reference.VertexData.Offset + reference.VertexData.Count)
			{
				return false;
			}
		}
		ReadOnlySpan<MeshSubMesh> readOnlySpan2 = new ReadOnlySpan<MeshSubMesh>(data + reference.SubMeshes.Offset, (int)reference.SubMeshes.Count);
		for (int i = 0; i < readOnlySpan2.Length; i++)
		{
			ref readonly MeshSubMesh reference3 = ref readOnlySpan2[i];
			if (reference3.IndexStart < 0 || reference3.IndexCount < 0 || (long)reference3.IndexStart + (long)reference3.IndexCount > reference.IndexCount)
			{
				return false;
			}
		}
		mesh = new CookedMesh(data);
		return true;
	}

	public bool TryGetStream(MeshAttribute attribute, out MeshStream stream)
	{
		ReadOnlySpan<MeshStream> streams = Streams;
		for (int i = 0; i < streams.Length; i++)
		{
			ref readonly MeshStream reference = ref streams[i];
			if (reference.Attribute == attribute)
			{
				stream = reference;
				return true;
			}
		}
		stream = default;
		return false;
	}

	public unsafe ReadOnlySpan<byte> StreamBytes(in MeshStream s)
	{
		return new ReadOnlySpan<byte>(_base + s.Offset, s.Stride * H.VertexCount);
	}
}
