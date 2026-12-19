using System;
using System.Runtime.InteropServices;

namespace Ferrite.Content;

[StructLayout(LayoutKind.Sequential, Pack = 8)]
public readonly struct AssetId(AssetGuid guid, long objectId = 0L) : IEquatable<AssetId>, IComparable<AssetId>
{
	public readonly AssetGuid Guid = guid;

	public readonly long ObjectId = objectId;

	public static readonly AssetId StringPool = new AssetId(new AssetGuid(0uL, 1uL), 0L);

	public static readonly AssetId ScriptIndex = new AssetId(new AssetGuid(0uL, 2uL), 0L);

	public static readonly AssetId AssetIndex = new AssetId(new AssetGuid(0uL, 3uL), 0L);

	public static readonly AssetId LodMeshes = new AssetId(new AssetGuid(0uL, 4uL), 0L);

	public static readonly AssetId LodGroups = new AssetId(new AssetGuid(0uL, 5uL), 0L);

	public static readonly AssetId PrefabAttributes = new AssetId(new AssetGuid(0uL, 6uL), 0L);

	public static readonly AssetId GeneratedLods = new AssetId(new AssetGuid(0uL, 8uL), 0L);

	public static readonly AssetGuid LodChains = new AssetGuid(0uL, 10uL);

	public bool IsEmpty
	{
		get
		{
			if (Guid.IsEmpty)
			{
				return ObjectId == 0;
			}
			return false;
		}
	}

	public bool Equals(AssetId other)
	{
		if (Guid.Equals(other.Guid))
		{
			return ObjectId == other.ObjectId;
		}
		return false;
	}

	public override bool Equals(object obj)
	{
		if (obj is AssetId other)
		{
			return Equals(other);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Guid.Hi, Guid.Lo, ObjectId);
	}

	public int CompareTo(AssetId other)
	{
		int num = Guid.CompareTo(other.Guid);
		if (num == 0)
		{
			return ObjectId.CompareTo(other.ObjectId);
		}
		return num;
	}

	public static bool operator ==(AssetId a, AssetId b)
	{
		return a.Equals(b);
	}

	public static bool operator !=(AssetId a, AssetId b)
	{
		return !a.Equals(b);
	}

	public override string ToString()
	{
		if (ObjectId != 0L)
		{
			return $"{Guid}:{ObjectId}";
		}
		return Guid.ToString();
	}
}
