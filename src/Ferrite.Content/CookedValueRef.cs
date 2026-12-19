using System;
using System.Buffers.Text;
using System.Runtime.CompilerServices;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedValueRef
{
	private readonly CookedAsset _asset;

	private readonly int _index;

	private ref readonly CookedValue V
	{
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		get
		{
			return ref _asset.Values[_index];
		}
	}

	public CookedValueKind Kind => V.Kind;

	public int Index => _index;

	public CookedAsset Asset => _asset;

	public CookedValueForm Form => V.Form;

	public ref readonly CookedValue Record => ref V;

	public ReadOnlySpan<byte> Text
	{
		get
		{
			if (!TryGetText(out var utf))
			{
				return default;
			}
			return utf;
		}
	}

	public int StringIndex
	{
		get
		{
			ref readonly CookedValue v = ref V;
			if (v.Kind != CookedValueKind.String)
			{
				return -1;
			}
			return v.A;
		}
	}

	public CookedBlock Block
	{
		get
		{
			ref readonly CookedValue v = ref V;
			CookedValueKind kind = v.Kind;
			if (kind != CookedValueKind.Map && kind != CookedValueKind.List)
			{
				return default;
			}
			return new CookedBlock(_asset, v.A, v.B, v.Kind == CookedValueKind.Map);
		}
	}

	public int LocalObject
	{
		get
		{
			if (V.Kind != CookedValueKind.LocalRef)
			{
				return -1;
			}
			return V.A;
		}
	}

	public bool IsNullReference => V.Kind == CookedValueKind.NullRef;

	internal CookedValueRef(CookedAsset asset, int index)
	{
		_asset = asset;
		_index = index;
	}

	public bool TryGetSingle(out float value)
	{
		ref readonly CookedValue v = ref V;
		if (CookedNumbers.IsNumber(v.Form))
		{
			value = CookedNumbers.Single(in v);
			return true;
		}
		value = 0f;
		return false;
	}

	public bool TryGetText(out ReadOnlySpan<byte> utf8)
	{
		ref readonly CookedValue v = ref V;
		if (v.Kind != CookedValueKind.String)
		{
			utf8 = default;
			return false;
		}
		utf8 = _asset.String(v.A);
		return true;
	}

	public bool TryGetInt64(out long value)
	{
		ref readonly CookedValue v = ref V;
		if (v.Form == CookedValueForm.Int32)
		{
			value = v.B;
			return true;
		}
		if (v.Form == CookedValueForm.UInt32)
		{
			value = (uint)v.B;
			return true;
		}
		value = 0L;
		if (TryGetText(out var utf) && Utf8Parser.TryParse(utf, out value, out int bytesConsumed, '\0'))
		{
			return bytesConsumed == utf.Length;
		}
		return false;
	}

	public bool TryGetDouble(out double value)
	{
		ref readonly CookedValue v = ref V;
		if (v.Form == CookedValueForm.Int32)
		{
			value = v.B;
			return true;
		}
		if (v.Form == CookedValueForm.UInt32)
		{
			value = (uint)v.B;
			return true;
		}
		value = 0.0;
		if (TryGetText(out var utf) && Utf8Parser.TryParse(utf, out value, out int bytesConsumed, '\0'))
		{
			return bytesConsumed == utf.Length;
		}
		return false;
	}

	public bool TryGetBlock(out CookedBlock block)
	{
		ref readonly CookedValue v = ref V;
		CookedValueKind kind = v.Kind;
		if (kind != CookedValueKind.Map && kind != CookedValueKind.List)
		{
			block = default;
			return false;
		}
		block = new CookedBlock(_asset, v.A, v.B, v.Kind == CookedValueKind.Map);
		return true;
	}

	public bool TryGetReference(out long fileId, out AssetGuid guid, out int type)
	{
		ref readonly CookedValue v = ref V;
		int num;
		if (v.Kind == CookedValueKind.Ref)
		{
			num = v.A;
		}
		else
		{
			num = ((v.Kind == CookedValueKind.LocalRef) ? v.B : (-1));
		}
		if (num < 0)
		{
			fileId = 0L;
			guid = default;
			type = 0;
			return false;
		}
		ref readonly CookedRef reference = ref _asset.Refs[num];
		fileId = reference.FileId;
		guid = ((reference.Guid >= 0) ? _asset.Guids[reference.Guid] : default(AssetGuid));
		type = reference.Type;
		return true;
	}
}
