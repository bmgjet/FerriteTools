using System;
using System.Runtime.InteropServices;

namespace Ferrite.Content;

public readonly struct UnsharedBlob : IDisposable
{
	private readonly bool _owns;

	public bool Owned => _owns;

	public unsafe byte* Data { get; }

	public long Length { get; }

	internal unsafe UnsharedBlob(byte* data, long length, bool owns)
	{
		Data = data;
		Length = length;
		_owns = owns;
	}

	public unsafe bool TryOpenMesh(out CookedMesh mesh)
	{
		mesh = default;
		if (Data != null)
		{
			return CookedMesh.TryOpen(Data, Length, out mesh);
		}
		return false;
	}

	public unsafe void Dispose()
	{
		if (_owns && Data != null)
		{
			NativeMemory.AlignedFree(Data);
		}
	}
}
