using System;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedRenderMesh
{
	private unsafe readonly byte* _base;

	public unsafe ref readonly RenderMeshHeader Header => ref *(RenderMeshHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public RenderMeshFlags Flags => Header.Flags;

	public bool Index32 => (Header.Flags & RenderMeshFlags.Index32) != 0;

	public bool SharesVertices => (Header.Flags & RenderMeshFlags.SharedVertices) != 0;

	public int VertexCount => Header.VertexCount;

	public int TriangleCount => Header.TriangleCount;

	public int MeshletCount => Header.MeshletCount;

	public unsafe ReadOnlySpan<RenderStream> Streams => new ReadOnlySpan<RenderStream>(_base + Header.Streams.Offset, (int)Header.Streams.Count);

	public unsafe ReadOnlySpan<RenderSubMesh> SubMeshes => new ReadOnlySpan<RenderSubMesh>(_base + Header.SubMeshes.Offset, (int)Header.SubMeshes.Count);

	public unsafe ReadOnlySpan<RenderMeshlet> Meshlets => new ReadOnlySpan<RenderMeshlet>(_base + Header.Meshlets.Offset, Header.MeshletCount);

	public unsafe ReadOnlySpan<ushort> MeshletVertices16
	{
		get
		{
			if (!Index32)
			{
				return new ReadOnlySpan<ushort>(_base + Header.MeshletVertices.Offset, (int)Header.MeshletVertices.Count);
			}
			return default;
		}
	}

	public unsafe ReadOnlySpan<uint> MeshletVertices32
	{
		get
		{
			if (!Index32)
			{
				return default;
			}
			return new ReadOnlySpan<uint>(_base + Header.MeshletVertices.Offset, (int)Header.MeshletVertices.Count);
		}
	}

	public unsafe ReadOnlySpan<byte> MeshletTriangles => new ReadOnlySpan<byte>(_base + Header.MeshletTriangles.Offset, (int)Header.MeshletTriangles.Count);

	public unsafe ReadOnlySpan<byte> Name => new ReadOnlySpan<byte>(_base + Header.Name.Offset, (int)Header.Name.Count);

	public bool HasSkin => (Header.Flags & RenderMeshFlags.SkinWeights) != 0;

	public unsafe ReadOnlySpan<RenderBone> Bones
	{
		get
		{
			if (!HasSkin)
			{
				return default;
			}
			return new ReadOnlySpan<RenderBone>(_base + Header.Bones.Offset, (int)Header.Bones.Count);
		}
	}

	public unsafe ReadOnlySpan<byte> VertexData => new ReadOnlySpan<byte>(_base + Header.VertexData.Offset, (int)Header.VertexData.Count);

	private unsafe CookedRenderMesh(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedRenderMesh mesh)
	{
		mesh = default;
		if (data == null || length < sizeof(RenderMeshHeader))
		{
			return false;
		}
		ref RenderMeshHeader reference = ref *(RenderMeshHeader*)data;
		if (reference.Magic != 1397576262 || reference.Version != 5 || reference.HeaderSize != sizeof(RenderMeshHeader) || reference.Kind != CookedKind.RenderMesh || reference.TotalSize > length)
		{
			return false;
		}
		long totalSize = reference.TotalSize;
		int elementSize = (((reference.Flags & RenderMeshFlags.Index32) != 0) ? 4 : 2);
		if (!CookedAsset.InBounds(in reference.Streams, sizeof(RenderStream), totalSize) || !CookedAsset.InBounds(in reference.SubMeshes, sizeof(RenderSubMesh), totalSize) || !CookedAsset.InBounds(in reference.Meshlets, sizeof(RenderMeshlet), totalSize) || !CookedAsset.InBounds(in reference.MeshletVertices, elementSize, totalSize) || !CookedAsset.InBounds(in reference.MeshletTriangles, 1, totalSize) || !CookedAsset.InBounds(in reference.Indices, elementSize, totalSize) || !CookedAsset.InBounds(in reference.VertexData, 1, totalSize) || !CookedAsset.InBounds(in reference.Name, 1, totalSize) || !CookedAsset.InBounds(in reference.Bones, sizeof(RenderBone), totalSize))
		{
			return false;
		}
		long num = 3L * (long)reference.TriangleCount;
		if (reference.VertexCount < 0 || reference.TriangleCount < 0 || reference.Indices.Count != 0L || reference.Meshlets.Count != reference.MeshletCount)
		{
			return false;
		}
		if ((reference.Flags & RenderMeshFlags.SharedVertices) != 0 && (reference.Streams.Count != 0L || reference.VertexData.Count != 0L || (reference.Flags & RenderMeshFlags.Skinned) != 0))
		{
			return false;
		}
		ReadOnlySpan<RenderStream> readOnlySpan = new ReadOnlySpan<RenderStream>(data + reference.Streams.Offset, (int)reference.Streams.Count);
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			ref readonly RenderStream reference2 = ref readOnlySpan[i];
			if (reference2.Offset < reference.VertexData.Offset || reference2.Stride <= 0 || reference2.Offset + (long)reference2.Stride * (long)reference.VertexCount > reference.VertexData.Offset + reference.VertexData.Count)
			{
				return false;
			}
		}
		ReadOnlySpan<RenderMeshlet> readOnlySpan2 = new ReadOnlySpan<RenderMeshlet>(data + reference.Meshlets.Offset, reference.MeshletCount);
		long num2 = 0L;
		ReadOnlySpan<RenderMeshlet> readOnlySpan3 = readOnlySpan2;
		for (int i = 0; i < readOnlySpan3.Length; i++)
		{
			ref readonly RenderMeshlet reference3 = ref readOnlySpan3[i];
			if ((long)reference3.VertexOffset + (long)reference3.VertexCount > reference.MeshletVertices.Count || reference3.TriangleOffset + 3L * (long)reference3.TriangleCount > reference.MeshletTriangles.Count || reference3.FirstIndex != num2 || num2 + 3L * (long)reference3.TriangleCount > num)
			{
				return false;
			}
			num2 += 3L * (long)reference3.TriangleCount;
		}
		ReadOnlySpan<RenderSubMesh> readOnlySpan4 = new ReadOnlySpan<RenderSubMesh>(data + reference.SubMeshes.Offset, (int)reference.SubMeshes.Count);
		for (int i = 0; i < readOnlySpan4.Length; i++)
		{
			ref readonly RenderSubMesh reference4 = ref readOnlySpan4[i];
			if (reference4.FirstIndex < 0 || reference4.IndexCount < 0 || (long)reference4.FirstIndex + (long)reference4.IndexCount > num || reference4.FirstMeshlet < 0 || reference4.MeshletCount < 0 || (long)reference4.FirstMeshlet + (long)reference4.MeshletCount > reference.MeshletCount)
			{
				return false;
			}
		}
		mesh = new CookedRenderMesh(data);
		return true;
	}

	public bool TryGetStream(MeshAttribute attribute, out RenderStream stream)
	{
		ReadOnlySpan<RenderStream> streams = Streams;
		for (int i = 0; i < streams.Length; i++)
		{
			ref readonly RenderStream reference = ref streams[i];
			if (reference.Attribute == attribute)
			{
				stream = reference;
				return true;
			}
		}
		stream = default;
		return false;
	}

	public unsafe ReadOnlySpan<byte> StreamBytes(in RenderStream s)
	{
		return new ReadOnlySpan<byte>(_base + s.Offset, s.Stride * Header.VertexCount);
	}

	public unsafe Vector3 Position(int vertex)
	{
		if (!TryGetStream(MeshAttribute.Position, out var stream))
		{
			return default;
		}
		byte* ptr = _base + stream.Offset + (long)vertex * (long)stream.Stride;
		if (stream.Encoding == RenderStreamEncoding.Grid)
		{
			ushort* ptr2 = (ushort*)ptr;
			return new Vector3(stream.DecodeOffset.X + (float)(int)(*ptr2) * stream.DecodeScale.X, stream.DecodeOffset.Y + (float)(int)ptr2[1] * stream.DecodeScale.Y, stream.DecodeOffset.Z + (float)(int)ptr2[2] * stream.DecodeScale.Z);
		}
		float* ptr3 = (float*)ptr;
		return new Vector3(*ptr3, ptr3[1], ptr3[2]);
	}

	public uint MeshletVertex(in RenderMeshlet meshlet, int local)
	{
		if (!Index32)
		{
			return MeshletVertices16[(int)meshlet.VertexOffset + local];
		}
		return MeshletVertices32[(int)meshlet.VertexOffset + local];
	}

	public uint Index(int i)
	{
		ReadOnlySpan<RenderMeshlet> meshlets = Meshlets;
		int num = 0;
		int num2 = meshlets.Length - 1;
		while (num < num2)
		{
			int num3 = (num + num2 + 1) / 2;
			if (meshlets[num3].FirstIndex <= (uint)i)
			{
				num = num3;
			}
			else
			{
				num2 = num3 - 1;
			}
		}
		ref readonly RenderMeshlet reference = ref meshlets[num];
		uint num4 = (uint)i - reference.FirstIndex;
		if (num4 >= (uint)(3 * reference.TriangleCount))
		{
			throw new ArgumentOutOfRangeException("i");
		}
		return MeshletVertex(in reference, MeshletTriangles[(int)(reference.TriangleOffset + num4)]);
	}
}
