using System;

namespace Ferrite.Content;

public readonly struct AssetHandle : IEquatable<AssetHandle>
{
	internal readonly int Slot;

	public bool IsValid => Slot > 0;

	internal AssetHandle(int slot)
	{
		Slot = slot;
	}

	public bool Equals(AssetHandle other)
	{
		return Slot == other.Slot;
	}

	public override bool Equals(object obj)
	{
		if (obj is AssetHandle other)
		{
			return Equals(other);
		}
		return false;
	}

	public override int GetHashCode()
	{
		return Slot;
	}

	public static bool operator ==(AssetHandle a, AssetHandle b)
	{
		return a.Slot == b.Slot;
	}

	public static bool operator !=(AssetHandle a, AssetHandle b)
	{
		return a.Slot != b.Slot;
	}

	public override string ToString()
	{
		return $"AssetHandle({Slot})";
	}
}
