using System;
using System.Buffers;
using System.IO;
using System.IO.Compression;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public readonly ref struct CookedTexture
{
	private unsafe readonly byte* _base;

	public unsafe ref readonly TextureFormatHeader Header => ref *(TextureFormatHeader*)_base;

	public unsafe bool IsValid => _base != null;

	public int Width => Header.Width;

	public int Height => Header.Height;

	public TextureFlags Flags => Header.Flags;

	public bool Linear => (Header.Flags & TextureFlags.Linear) != 0;

	public int MipCount => Header.MipCount;

	public unsafe ReadOnlySpan<byte> Name => new ReadOnlySpan<byte>(_base + Header.Name.Offset, (int)Header.Name.Count);

	public unsafe ReadOnlySpan<byte> Data => new ReadOnlySpan<byte>(_base + Header.Data.Offset, (int)Header.Data.Count);

	private unsafe CookedTexture(byte* data)
	{
		_base = data;
	}

	public unsafe static bool TryOpen(byte* data, long length, out CookedTexture texture)
	{
		texture = default;
		if (data == null || length < sizeof(TextureFormatHeader))
		{
			return false;
		}
		ref TextureFormatHeader reference = ref *(TextureFormatHeader*)data;
		if (reference.Magic != 1480938566 || reference.Version != 1 || reference.HeaderSize != sizeof(TextureFormatHeader) || reference.Kind != CookedKind.Texture || reference.TotalSize > length)
		{
			return false;
		}
		if (!CookedAsset.InBounds(in reference.Data, 1, reference.TotalSize) || !CookedAsset.InBounds(in reference.Name, 1, reference.TotalSize))
		{
			return false;
		}
		if (reference.Width <= 0 || reference.Height <= 0 || reference.Format != 4 || reference.PixelBytes != (long)reference.Width * (long)reference.Height * 4)
		{
			return false;
		}
		if (reference.Compression == TextureCompression.None && reference.Data.Count != reference.PixelBytes)
		{
			return false;
		}
		texture = new CookedTexture(data);
		return true;
	}

	[AllowAllocations("A texture's pixels are decoded once, when it's loaded")]
	public unsafe void DecodePixels(Span<byte> pixels)
	{
		ref readonly TextureFormatHeader header = ref Header;
		if (pixels.Length < header.PixelBytes)
		{
			throw new ArgumentException("the pixel buffer is smaller than the texture", "pixels");
		}
		if (header.Compression == TextureCompression.None)
		{
			Data.CopyTo(pixels);
			return;
		}
		if (header.Compression != TextureCompression.FilteredDeflate)
		{
			throw new InvalidDataException($"unknown texture compression {header.Compression}");
		}
		int num = header.Width * 4;
		int num2 = num + 1;
		byte[] array = ArrayPool<byte>.Shared.Rent(num2 * header.Height);
		try
		{
			using (UnmanagedMemoryStream stream = new UnmanagedMemoryStream(_base + header.Data.Offset, header.Data.Count))
			{
				using ZLibStream zLibStream = new ZLibStream(stream, CompressionMode.Decompress);
				zLibStream.ReadExactly(array, 0, num2 * header.Height);
			}
			Unfilter(array, header.Height, num, 4, pixels);
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(array);
		}
	}

	public static void Unfilter(ReadOnlySpan<byte> raw, int height, int stride, int bytesPerPixel, Span<byte> pixels)
	{
		for (int i = 0; i < height; i++)
		{
			byte b = raw[i * (stride + 1)];
			ReadOnlySpan<byte> readOnlySpan = raw.Slice(i * (stride + 1) + 1, stride);
			Span<byte> span = pixels.Slice(i * stride, stride);
			Span<byte> span2 = ((i > 0) ? pixels.Slice((i - 1) * stride, stride) : default(Span<byte>));
			for (int j = 0; j < stride; j++)
			{
				int num = ((j >= bytesPerPixel) ? span[j - bytesPerPixel] : 0);
				int num2 = ((i > 0) ? span2[j] : 0);
				int c = ((i > 0 && j >= bytesPerPixel) ? span2[j - bytesPerPixel] : 0);
				int index = j;
				byte b2 = b switch
				{
					0 => readOnlySpan[j], 
					1 => (byte)(readOnlySpan[j] + num), 
					2 => (byte)(readOnlySpan[j] + num2), 
					3 => (byte)(readOnlySpan[j] + (num + num2 >> 1)), 
					4 => (byte)(readOnlySpan[j] + Paeth(num, num2, c)), 
					_ => throw new InvalidDataException($"row filter {b}"), 
				};
				span[index] = b2;
			}
		}
	}

	public static int Paeth(int a, int b, int c)
	{
		int num = a + b - c;
		int num2 = Math.Abs(num - a);
		int num3 = Math.Abs(num - b);
		int num4 = Math.Abs(num - c);
		if (num2 > num3 || num2 > num4)
		{
			if (num3 > num4)
			{
				return c;
			}
			return b;
		}
		return a;
	}
}
