using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedTerrainData
{
	private unsafe readonly byte* _base;

	public unsafe ref readonly TerrainDataFormatHeader Header => ref *(TerrainDataFormatHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public unsafe ReadOnlySpan<float> Heights => new ReadOnlySpan<float>(_base + Header.Heights.Offset, (int)Header.Heights.Count);

	public unsafe ReadOnlySpan<byte> Holes => new ReadOnlySpan<byte>(_base + Header.Holes.Offset, (int)Header.Holes.Count);

	public unsafe ReadOnlySpan<float> Alphamaps => new ReadOnlySpan<float>(_base + Header.Alphamaps.Offset, (int)Header.Alphamaps.Count);

	public unsafe ReadOnlySpan<int> Details => new ReadOnlySpan<int>(_base + Header.Details.Offset, (int)Header.Details.Count);

	public unsafe ReadOnlySpan<TerrainTreeRecord> Trees => new ReadOnlySpan<TerrainTreeRecord>(_base + Header.Trees.Offset, (int)Header.Trees.Count);

	public unsafe ReadOnlySpan<TerrainLayerRecord> Layers => new ReadOnlySpan<TerrainLayerRecord>(_base + Header.Layers.Offset, (int)Header.Layers.Count);

	public unsafe ReadOnlySpan<TerrainTreePrototypeRecord> TreePrototypes => new ReadOnlySpan<TerrainTreePrototypeRecord>(_base + Header.TreePrototypes.Offset, (int)Header.TreePrototypes.Count);

	public unsafe ReadOnlySpan<TerrainDetailPrototypeRecord> DetailPrototypes => new ReadOnlySpan<TerrainDetailPrototypeRecord>(_base + Header.DetailPrototypes.Offset, (int)Header.DetailPrototypes.Count);

	public unsafe ReadOnlySpan<TerrainRefRecord> Refs => new ReadOnlySpan<TerrainRefRecord>(_base + Header.Refs.Offset, (int)Header.Refs.Count);

	public ReadOnlySpan<byte> Name => String(Header.NameOffset, Header.NameLength);

	private unsafe CookedTerrainData(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedTerrainData terrain)
	{
		terrain = default;
		if (data == null || length < sizeof(TerrainDataFormatHeader))
		{
			return false;
		}
		ref TerrainDataFormatHeader reference = ref *(TerrainDataFormatHeader*)data;
		if (reference.Magic != 1146246214 || reference.Version != 1 || reference.HeaderSize != sizeof(TerrainDataFormatHeader) || reference.Kind != CookedKind.TerrainData || reference.TotalSize > length)
		{
			return false;
		}
		if (!CookedAsset.InBounds(in reference.Heights, 4, reference.TotalSize) || !CookedAsset.InBounds(in reference.Holes, 1, reference.TotalSize) || !CookedAsset.InBounds(in reference.Alphamaps, 4, reference.TotalSize) || !CookedAsset.InBounds(in reference.Details, 4, reference.TotalSize) || !CookedAsset.InBounds(in reference.Trees, sizeof(TerrainTreeRecord), reference.TotalSize) || !CookedAsset.InBounds(in reference.Layers, sizeof(TerrainLayerRecord), reference.TotalSize) || !CookedAsset.InBounds(in reference.TreePrototypes, sizeof(TerrainTreePrototypeRecord), reference.TotalSize) || !CookedAsset.InBounds(in reference.DetailPrototypes, sizeof(TerrainDetailPrototypeRecord), reference.TotalSize) || !CookedAsset.InBounds(in reference.Refs, sizeof(TerrainRefRecord), reference.TotalSize) || !CookedAsset.InBounds(in reference.Strings, 1, reference.TotalSize))
		{
			return false;
		}
		long num = reference.HeightmapResolution;
		if (num < 2 || reference.Heights.Count != num * num)
		{
			return false;
		}
		if (reference.Holes.Count != 0L && reference.Holes.Count != (long)reference.HolesResolution * (long)reference.HolesResolution)
		{
			return false;
		}
		if (reference.AlphamapLayers != reference.Layers.Count || reference.Alphamaps.Count != (long)reference.AlphamapResolution * (long)reference.AlphamapResolution * reference.AlphamapLayers)
		{
			return false;
		}
		if (reference.Details.Count != (long)reference.DetailResolution * (long)reference.DetailResolution * reference.DetailPrototypes.Count)
		{
			return false;
		}
		if (reference.NameOffset < 0 || reference.NameLength < 0 || (long)reference.NameOffset + (long)reference.NameLength > reference.Strings.Count)
		{
			return false;
		}
		terrain = new CookedTerrainData(data);
		return true;
	}

	public unsafe ReadOnlySpan<byte> String(int offset, int length)
	{
		ReadOnlySpan<byte> readOnlySpan = new ReadOnlySpan<byte>(_base + Header.Strings.Offset, (int)Header.Strings.Count);
		if (offset < 0 || length < 0 || (long)offset + (long)length > readOnlySpan.Length)
		{
			return default;
		}
		return readOnlySpan.Slice(offset, length);
	}
}
