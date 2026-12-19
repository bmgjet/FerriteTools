using System;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedBlock
{
	private readonly CookedAsset _asset;

	private readonly int _first;

	private readonly int _count;

	private readonly bool _isMap;

	public int Count => _count;

	public bool IsMap => _isMap;

	public int First => _first;

	public CookedValueRef this[int i]
	{
		get
		{
			if ((uint)i >= (uint)_count)
			{
				throw new ArgumentOutOfRangeException("i");
			}
			return new CookedValueRef(_asset, _first + i);
		}
	}

	public CookedAsset Asset => _asset;

	internal CookedBlock(CookedAsset asset, int first, int count, bool isMap)
	{
		_asset = asset;
		_first = first;
		_count = count;
		_isMap = isMap;
	}

	public ref readonly CookedValue ValueAt(int i)
	{
		if ((uint)i >= (uint)_count)
		{
			throw new ArgumentOutOfRangeException("i");
		}
		return ref _asset.Values[_first + i];
	}

	public ReadOnlySpan<byte> KeyAt(int i)
	{
		int num = _asset.Keys[_first + i];
		if (num >= 0)
		{
			return _asset.String(num);
		}
		return default;
	}

	public int KeyIndexAt(int i)
	{
		return _asset.Keys[_first + i];
	}

	public bool TryGet(ReadOnlySpan<byte> key, out CookedValueRef value)
	{
		ReadOnlySpan<int> keys = _asset.Keys;
		for (int i = 0; i < _count; i++)
		{
			int num = keys[_first + i];
			if (num >= 0 && _asset.String(num).SequenceEqual(key))
			{
				value = new CookedValueRef(_asset, _first + i);
				return true;
			}
		}
		value = default;
		return false;
	}
}
