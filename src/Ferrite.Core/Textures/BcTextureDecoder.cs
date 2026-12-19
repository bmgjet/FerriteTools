using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ferrite.Core;

	public enum GpuPixelFormat : byte
	{
		None = 0,
		Bc1Rgb = 1,
		Bc3 = 3,
		Bc4 = 4,
		Bc5 = 5,
		Bc7 = 7,
		Rgba8 = 8
	}

	public static class GpuTexturePixels
	{
		private ref struct Bits(ReadOnlySpan<byte> block)
		{
			private readonly ulong _low = BinaryPrimitives.ReadUInt64LittleEndian(block);

			private readonly ulong _high = BinaryPrimitives.ReadUInt64LittleEndian(block.Slice(8));

			private int _at = 0;

			public int Read(int count)
			{
				if (count == 0)
				{
					return 0;
				}
				int num = 0;
				int num2 = 0;
				while (num2 < count)
				{
					ulong num3 = ((_at < 64) ? ((_low >> _at) & 1) : ((_high >> _at - 64) & 1));
					num |= (int)num3 << num2;
					num2++;
					_at++;
				}
				return num;
			}
		}

		private static readonly (int Subsets, int PartitionBits, int RotationBits, int SelectionBits, int ColorBits, int AlphaBits, int EndpointPBits, int SharedPBits, int IndexBits, int Index2Bits)[] Modes = new (int, int, int, int, int, int, int, int, int, int)[8]
		{
			(3, 4, 0, 0, 4, 0, 1, 0, 3, 0),
			(2, 6, 0, 0, 6, 0, 0, 1, 3, 0),
			(3, 6, 0, 0, 5, 0, 0, 0, 2, 0),
			(2, 6, 0, 0, 7, 0, 1, 0, 2, 0),
			(1, 0, 2, 1, 5, 6, 0, 0, 2, 3),
			(1, 0, 2, 0, 7, 8, 0, 0, 2, 2),
			(1, 0, 0, 0, 7, 7, 1, 0, 4, 0),
			(2, 6, 0, 0, 5, 5, 1, 0, 2, 0)
		};

		private static readonly byte[] Weights2 = new byte[4] { 0, 21, 43, 64 };

		private static readonly byte[] Weights3 = new byte[8] { 0, 9, 18, 27, 37, 46, 55, 64 };

		private static readonly byte[] Weights4 = new byte[16]
		{
			0, 4, 9, 13, 17, 21, 26, 30, 34, 38,
			43, 47, 51, 55, 60, 64
		};

		private static ReadOnlySpan<byte> Partition2 => new byte[1024]
		{
			0, 0, 1, 1, 0, 0, 1, 1, 0, 0,
			1, 1, 0, 0, 1, 1, 0, 0, 0, 1,
			0, 0, 0, 1, 0, 0, 0, 1, 0, 0,
			0, 1, 0, 1, 1, 1, 0, 1, 1, 1,
			0, 1, 1, 1, 0, 1, 1, 1, 0, 0,
			0, 1, 0, 0, 1, 1, 0, 0, 1, 1,
			0, 1, 1, 1, 0, 0, 0, 0, 0, 0,
			0, 1, 0, 0, 0, 1, 0, 0, 1, 1,
			0, 0, 1, 1, 0, 1, 1, 1, 0, 1,
			1, 1, 1, 1, 1, 1, 0, 0, 0, 1,
			0, 0, 1, 1, 0, 1, 1, 1, 1, 1,
			1, 1, 0, 0, 0, 0, 0, 0, 0, 1,
			0, 0, 1, 1, 0, 1, 1, 1, 0, 0,
			0, 0, 0, 0, 0, 0, 0, 0, 0, 1,
			0, 0, 1, 1, 0, 0, 1, 1, 0, 1,
			1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
			0, 0, 0, 0, 0, 0, 0, 1, 0, 1,
			1, 1, 1, 1, 1, 1, 0, 0, 0, 0,
			0, 0, 0, 0, 0, 0, 0, 1, 0, 1,
			1, 1, 0, 0, 0, 1, 0, 1, 1, 1,
			1, 1, 1, 1, 1, 1, 1, 1, 0, 0,
			0, 0, 0, 0, 0, 0, 1, 1, 1, 1,
			1, 1, 1, 1, 0, 0, 0, 0, 1, 1,
			1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
			0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
			0, 0, 1, 1, 1, 1, 0, 0, 0, 0,
			1, 0, 0, 0, 1, 1, 1, 0, 1, 1,
			1, 1, 0, 1, 1, 1, 0, 0, 0, 1,
			0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
			0, 0, 0, 0, 0, 0, 1, 0, 0, 0,
			1, 1, 1, 0, 0, 1, 1, 1, 0, 0,
			1, 1, 0, 0, 0, 1, 0, 0, 0, 0,
			0, 0, 1, 1, 0, 0, 0, 1, 0, 0,
			0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
			1, 0, 0, 0, 1, 1, 0, 0, 1, 1,
			1, 0, 0, 0, 0, 0, 0, 0, 0, 0,
			1, 0, 0, 0, 1, 1, 0, 0, 0, 1,
			1, 1, 0, 0, 1, 1, 0, 0, 1, 1,
			0, 0, 0, 1, 0, 0, 1, 1, 0, 0,
			0, 1, 0, 0, 0, 1, 0, 0, 0, 0,
			0, 0, 0, 0, 1, 0, 0, 0, 1, 0,
			0, 0, 1, 1, 0, 0, 0, 1, 1, 0,
			0, 1, 1, 0, 0, 1, 1, 0, 0, 1,
			1, 0, 0, 0, 1, 1, 0, 1, 1, 0,
			0, 1, 1, 0, 1, 1, 0, 0, 0, 0,
			0, 1, 0, 1, 1, 1, 1, 1, 1, 0,
			1, 0, 0, 0, 0, 0, 0, 0, 1, 1,
			1, 1, 1, 1, 1, 1, 0, 0, 0, 0,
			0, 1, 1, 1, 0, 0, 0, 1, 1, 0,
			0, 0, 1, 1, 1, 0, 0, 0, 1, 1,
			1, 0, 0, 1, 1, 0, 0, 1, 1, 1,
			0, 0, 0, 1, 0, 1, 0, 1, 0, 1,
			0, 1, 0, 1, 0, 1, 0, 1, 0, 0,
			0, 0, 1, 1, 1, 1, 0, 0, 0, 0,
			1, 1, 1, 1, 0, 1, 0, 1, 1, 0,
			1, 0, 0, 1, 0, 1, 1, 0, 1, 0,
			0, 0, 1, 1, 0, 0, 1, 1, 1, 1,
			0, 0, 1, 1, 0, 0, 0, 0, 1, 1,
			1, 1, 0, 0, 0, 0, 1, 1, 1, 1,
			0, 0, 0, 1, 0, 1, 0, 1, 0, 1,
			1, 0, 1, 0, 1, 0, 1, 0, 0, 1,
			1, 0, 1, 0, 0, 1, 0, 1, 1, 0,
			1, 0, 0, 1, 0, 1, 0, 1, 1, 0,
			1, 0, 1, 0, 1, 0, 0, 1, 0, 1,
			0, 1, 1, 1, 0, 0, 1, 1, 1, 1,
			0, 0, 1, 1, 1, 0, 0, 0, 0, 1,
			0, 0, 1, 1, 1, 1, 0, 0, 1, 0,
			0, 0, 0, 0, 1, 1, 0, 0, 1, 0,
			0, 1, 0, 0, 1, 1, 0, 0, 0, 0,
			1, 1, 1, 0, 1, 1, 1, 1, 0, 1,
			1, 1, 0, 0, 0, 1, 1, 0, 1, 0,
			0, 1, 1, 0, 0, 1, 0, 1, 1, 0,
			0, 0, 1, 1, 1, 1, 0, 0, 1, 1,
			0, 0, 0, 0, 1, 1, 0, 1, 1, 0,
			0, 1, 1, 0, 1, 0, 0, 1, 1, 0,
			0, 1, 0, 0, 0, 0, 0, 1, 1, 0,
			0, 1, 1, 0, 0, 0, 0, 0, 0, 1,
			0, 0, 1, 1, 1, 0, 0, 1, 0, 0,
			0, 0, 0, 0, 0, 0, 1, 0, 0, 1,
			1, 1, 0, 0, 1, 0, 0, 0, 0, 0,
			0, 0, 0, 0, 0, 0, 1, 0, 0, 1,
			1, 1, 0, 0, 1, 0, 0, 0, 0, 0,
			0, 1, 0, 0, 1, 1, 1, 0, 0, 1,
			0, 0, 0, 1, 1, 0, 1, 1, 0, 0,
			1, 0, 0, 1, 0, 0, 1, 1, 0, 0,
			1, 1, 0, 1, 1, 0, 1, 1, 0, 0,
			1, 0, 0, 1, 0, 1, 1, 0, 0, 0,
			1, 1, 1, 0, 0, 1, 1, 1, 0, 0,
			0, 0, 1, 1, 1, 0, 0, 1, 1, 1,
			0, 0, 0, 1, 1, 0, 0, 1, 1, 0,
			1, 1, 0, 0, 1, 1, 0, 0, 1, 0,
			0, 1, 0, 1, 1, 0, 0, 0, 1, 1,
			0, 0, 1, 1, 1, 0, 0, 1, 0, 1,
			1, 1, 1, 1, 1, 0, 1, 0, 0, 0,
			0, 0, 0, 1, 0, 0, 0, 1, 1, 0,
			0, 0, 1, 1, 1, 0, 0, 1, 1, 1,
			0, 0, 0, 0, 1, 1, 1, 1, 0, 0,
			1, 1, 0, 0, 1, 1, 0, 0, 1, 1,
			0, 0, 1, 1, 1, 1, 1, 1, 0, 0,
			0, 0, 0, 0, 1, 0, 0, 0, 1, 0,
			1, 1, 1, 0, 1, 1, 1, 0, 0, 1,
			0, 0, 0, 1, 0, 0, 0, 1, 1, 1,
			0, 1, 1, 1
		};

		private static ReadOnlySpan<byte> Partition3 => new byte[1024]
		{
			0, 0, 1, 1, 0, 0, 1, 1, 0, 2,
			2, 1, 2, 2, 2, 2, 0, 0, 0, 1,
			0, 0, 1, 1, 2, 2, 1, 1, 2, 2,
			2, 1, 0, 0, 0, 0, 2, 0, 0, 1,
			2, 2, 1, 1, 2, 2, 1, 1, 0, 2,
			2, 2, 0, 0, 2, 2, 0, 0, 1, 1,
			0, 1, 1, 1, 0, 0, 0, 0, 0, 0,
			0, 0, 1, 1, 2, 2, 1, 1, 2, 2,
			0, 0, 1, 1, 0, 0, 1, 1, 0, 0,
			2, 2, 0, 0, 2, 2, 0, 0, 2, 2,
			0, 0, 2, 2, 1, 1, 1, 1, 1, 1,
			1, 1, 0, 0, 1, 1, 0, 0, 1, 1,
			2, 2, 1, 1, 2, 2, 1, 1, 0, 0,
			0, 0, 0, 0, 0, 0, 1, 1, 1, 1,
			2, 2, 2, 2, 0, 0, 0, 0, 1, 1,
			1, 1, 1, 1, 1, 1, 2, 2, 2, 2,
			0, 0, 0, 0, 1, 1, 1, 1, 2, 2,
			2, 2, 2, 2, 2, 2, 0, 0, 1, 2,
			0, 0, 1, 2, 0, 0, 1, 2, 0, 0,
			1, 2, 0, 1, 1, 2, 0, 1, 1, 2,
			0, 1, 1, 2, 0, 1, 1, 2, 0, 1,
			2, 2, 0, 1, 2, 2, 0, 1, 2, 2,
			0, 1, 2, 2, 0, 0, 1, 1, 0, 1,
			1, 2, 1, 1, 2, 2, 1, 2, 2, 2,
			0, 0, 1, 1, 2, 0, 0, 1, 2, 2,
			0, 0, 2, 2, 2, 0, 0, 0, 0, 1,
			0, 0, 1, 1, 0, 1, 1, 2, 1, 1,
			2, 2, 0, 1, 1, 1, 0, 0, 1, 1,
			2, 0, 0, 1, 2, 2, 0, 0, 0, 0,
			0, 0, 1, 1, 2, 2, 1, 1, 2, 2,
			1, 1, 2, 2, 0, 0, 2, 2, 0, 0,
			2, 2, 0, 0, 2, 2, 1, 1, 1, 1,
			0, 1, 1, 1, 0, 1, 1, 1, 0, 2,
			2, 2, 0, 2, 2, 2, 0, 0, 0, 1,
			0, 0, 0, 1, 2, 2, 2, 1, 2, 2,
			2, 1, 0, 0, 0, 0, 0, 0, 1, 1,
			0, 1, 2, 2, 0, 1, 2, 2, 0, 0,
			0, 0, 1, 1, 0, 0, 2, 2, 1, 0,
			2, 2, 1, 0, 0, 1, 2, 2, 0, 1,
			2, 2, 0, 0, 1, 1, 0, 0, 0, 0,
			0, 0, 1, 2, 0, 0, 1, 2, 1, 1,
			2, 2, 2, 2, 2, 2, 0, 1, 1, 0,
			1, 2, 2, 1, 1, 2, 2, 1, 0, 1,
			1, 0, 0, 0, 0, 0, 0, 1, 1, 0,
			1, 2, 2, 1, 1, 2, 2, 1, 0, 0,
			2, 2, 1, 1, 0, 2, 1, 1, 0, 2,
			0, 0, 2, 2, 0, 1, 1, 0, 0, 1,
			1, 0, 2, 0, 0, 2, 2, 2, 2, 2,
			0, 0, 1, 1, 0, 1, 2, 2, 0, 1,
			2, 2, 0, 0, 1, 1, 0, 0, 0, 0,
			2, 0, 0, 0, 2, 2, 1, 1, 2, 2,
			2, 1, 0, 0, 0, 0, 0, 0, 0, 2,
			1, 1, 2, 2, 1, 2, 2, 2, 0, 2,
			2, 2, 0, 0, 2, 2, 0, 0, 1, 2,
			0, 0, 1, 1, 0, 0, 1, 1, 0, 0,
			1, 2, 0, 0, 2, 2, 0, 2, 2, 2,
			0, 1, 2, 0, 0, 1, 2, 0, 0, 1,
			2, 0, 0, 1, 2, 0, 0, 0, 0, 0,
			1, 1, 1, 1, 2, 2, 2, 2, 0, 0,
			0, 0, 0, 1, 2, 0, 1, 2, 0, 1,
			2, 0, 1, 2, 0, 1, 2, 0, 0, 1,
			2, 0, 2, 0, 1, 2, 1, 2, 0, 1,
			0, 1, 2, 0, 0, 0, 1, 1, 2, 2,
			0, 0, 1, 1, 2, 2, 0, 0, 1, 1,
			0, 0, 1, 1, 1, 1, 2, 2, 2, 2,
			0, 0, 0, 0, 1, 1, 0, 1, 0, 1,
			0, 1, 0, 1, 2, 2, 2, 2, 2, 2,
			2, 2, 0, 0, 0, 0, 0, 0, 0, 0,
			2, 1, 2, 1, 2, 1, 2, 1, 0, 0,
			2, 2, 1, 1, 2, 2, 0, 0, 2, 2,
			1, 1, 2, 2, 0, 0, 2, 2, 0, 0,
			1, 1, 0, 0, 2, 2, 0, 0, 1, 1,
			0, 2, 2, 0, 1, 2, 2, 1, 0, 2,
			2, 0, 1, 2, 2, 1, 0, 1, 0, 1,
			2, 2, 2, 2, 2, 2, 2, 2, 0, 1,
			0, 1, 0, 0, 0, 0, 2, 1, 2, 1,
			2, 1, 2, 1, 2, 1, 2, 1, 0, 1,
			0, 1, 0, 1, 0, 1, 0, 1, 0, 1,
			2, 2, 2, 2, 0, 2, 2, 2, 0, 1,
			1, 1, 0, 2, 2, 2, 0, 1, 1, 1,
			0, 0, 0, 2, 1, 1, 1, 2, 0, 0,
			0, 2, 1, 1, 1, 2, 0, 0, 0, 0,
			2, 1, 1, 2, 2, 1, 1, 2, 2, 1,
			1, 2, 0, 2, 2, 2, 0, 1, 1, 1,
			0, 1, 1, 1, 0, 2, 2, 2, 0, 0,
			0, 2, 1, 1, 1, 2, 1, 1, 1, 2,
			0, 0, 0, 2, 0, 1, 1, 0, 0, 1,
			1, 0, 0, 1, 1, 0, 2, 2, 2, 2,
			0, 0, 0, 0, 0, 0, 0, 0, 2, 1,
			1, 2, 2, 1, 1, 2, 0, 1, 1, 0,
			0, 1, 1, 0, 2, 2, 2, 2, 2, 2,
			2, 2, 0, 0, 2, 2, 0, 0, 1, 1,
			0, 0, 1, 1, 0, 0, 2, 2, 0, 0,
			2, 2, 1, 1, 2, 2, 1, 1, 2, 2,
			0, 0, 2, 2, 0, 0, 0, 0, 0, 0,
			0, 0, 0, 0, 0, 0, 2, 1, 1, 2,
			0, 0, 0, 2, 0, 0, 0, 1, 0, 0,
			0, 2, 0, 0, 0, 1, 0, 2, 2, 2,
			1, 2, 2, 2, 0, 2, 2, 2, 1, 2,
			2, 2, 0, 1, 0, 1, 2, 2, 2, 2,
			2, 2, 2, 2, 2, 2, 2, 2, 0, 1,
			1, 1, 2, 0, 1, 1, 2, 2, 0, 1,
			2, 2, 2, 0
		};

		private static ReadOnlySpan<byte> AnchorSecondOf2 => new byte[64]
		{
			15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
			15, 15, 15, 15, 15, 15, 15, 2, 8, 2,
			2, 8, 8, 15, 2, 8, 2, 2, 8, 8,
			2, 2, 15, 15, 6, 8, 2, 8, 15, 15,
			2, 8, 2, 2, 2, 15, 15, 6, 6, 2,
			6, 8, 15, 15, 2, 2, 15, 15, 15, 15,
			15, 2, 2, 15
		};

		private static ReadOnlySpan<byte> AnchorSecondOf3 => new byte[64]
		{
			3, 3, 15, 15, 8, 3, 15, 15, 8, 8,
			6, 6, 6, 5, 3, 3, 3, 3, 8, 15,
			3, 3, 6, 10, 5, 8, 8, 6, 8, 5,
			15, 15, 8, 15, 3, 5, 6, 10, 8, 15,
			15, 3, 15, 5, 15, 15, 15, 15, 3, 15,
			5, 5, 5, 8, 5, 10, 5, 10, 8, 13,
			15, 12, 3, 3
		};

		private static ReadOnlySpan<byte> AnchorThirdOf3 => new byte[64]
		{
			15, 8, 8, 3, 15, 15, 3, 8, 15, 15,
			15, 15, 15, 15, 15, 8, 15, 8, 15, 3,
			15, 8, 15, 8, 3, 15, 6, 10, 15, 15,
			10, 8, 15, 3, 15, 10, 10, 8, 9, 10,
			6, 15, 8, 15, 3, 6, 6, 8, 15, 3,
			15, 15, 15, 15, 15, 15, 15, 15, 15, 15,
			3, 15, 15, 8
		};

		public static byte[] Decode(ReadOnlySpan<byte> data, int width, int height, GpuPixelFormat format)
		{
			byte[] array = new byte[width * height * 4];
			if (format == GpuPixelFormat.Rgba8)
			{
				data.Slice(0, array.Length).CopyTo(array);
				return array;
			}
			int num = GpuTextureFormat.UnitBytes(format);
			int num2 = (width + 3) / 4;
			int num3 = (height + 3) / 4;
			Span<byte> rgba = stackalloc byte[64];
			for (int i = 0; i < num3; i++)
			{
				for (int j = 0; j < num2; j++)
				{
					ReadOnlySpan<byte> block = data.Slice((i * num2 + j) * num, num);
					switch (format)
					{
					case GpuPixelFormat.Bc1Rgb:
						DecodeBc1(block, rgba, opaque: true);
						break;
					case GpuPixelFormat.Bc3:
						DecodeBc1(block.Slice(8, 8), rgba, opaque: true, fourColours: true);
						DecodeBc4(block.Slice(0, 8), rgba, 3);
						break;
					case GpuPixelFormat.Bc4:
					{
						rgba.Clear();
						DecodeBc4(block, rgba, 0);
						for (int l = 0; l < 16; l++)
						{
							rgba[l * 4 + 3] = byte.MaxValue;
						}
						break;
					}
					case GpuPixelFormat.Bc5:
					{
						rgba.Clear();
						DecodeBc4(block.Slice(0, 8), rgba, 0);
						DecodeBc4(block.Slice(8, 8), rgba, 1);
						for (int k = 0; k < 16; k++)
						{
							rgba[k * 4 + 3] = byte.MaxValue;
						}
						break;
					}
					case GpuPixelFormat.Bc7:
						DecodeBc7(block, rgba);
						break;
					}
					for (int m = 0; m < 16; m++)
					{
						int num4 = j * 4 + (m & 3);
						int num5 = i * 4 + (m >> 2);
						if (num4 < width && num5 < height)
						{
							rgba.Slice(m * 4, 4).CopyTo(array.AsSpan((num5 * width + num4) * 4, 4));
						}
					}
				}
			}
			return array;
		}

		public static void DecodeBc1(ReadOnlySpan<byte> block, Span<byte> rgba, bool opaque, bool fourColours = false)
		{
			ushort num = BinaryPrimitives.ReadUInt16LittleEndian(block);
			ushort num2 = BinaryPrimitives.ReadUInt16LittleEndian(block.Slice(2));
			uint num3 = BinaryPrimitives.ReadUInt32LittleEndian(block.Slice(4));
			Span<int> span = stackalloc int[16];
			Expand565(num, span.Slice(0, 4));
			Expand565(num2, span.Slice(4, 4));
			bool flag = (num > num2) | fourColours;
			for (int i = 0; i < 3; i++)
			{
				if (flag)
				{
					span[8 + i] = (2 * span[i] + span[4 + i] + 1) / 3;
					span[12 + i] = (span[i] + 2 * span[4 + i] + 1) / 3;
				}
				else
				{
					span[8 + i] = (span[i] + span[4 + i]) / 2;
					span[12 + i] = 0;
				}
			}
			span[3] = (span[7] = (span[11] = 255));
			span[15] = ((flag | opaque) ? 255 : 0);
			for (int j = 0; j < 16; j++)
			{
				int num4 = (int)((num3 >> j * 2) & 3);
				for (int k = 0; k < 4; k++)
				{
					rgba[j * 4 + k] = (byte)span[num4 * 4 + k];
				}
			}
		}

		private static void Expand565(ushort c, Span<int> rgb)
		{
			int num = (c >> 11) & 0x1F;
			int num2 = (c >> 5) & 0x3F;
			int num3 = c & 0x1F;
			rgb[0] = (num << 3) | (num >> 2);
			rgb[1] = (num2 << 2) | (num2 >> 4);
			rgb[2] = (num3 << 3) | (num3 >> 2);
			rgb[3] = 255;
		}

		public static void DecodeBc4(ReadOnlySpan<byte> block, Span<byte> rgba, int channel)
		{
			int num = block[0];
			int num2 = block[1];
			Span<int> span = stackalloc int[8];
			span[0] = num;
			span[1] = num2;
			if (num > num2)
			{
				for (int i = 1; i < 7; i++)
				{
					span[i + 1] = ((7 - i) * num + i * num2 + 3) / 7;
				}
			}
			else
			{
				for (int j = 1; j < 5; j++)
				{
					span[j + 1] = ((5 - j) * num + j * num2 + 2) / 5;
				}
				span[6] = 0;
				span[7] = 255;
			}
			ulong num3 = 0uL;
			for (int k = 0; k < 6; k++)
			{
				num3 |= (ulong)block[2 + k] << 8 * k;
			}
			for (int l = 0; l < 16; l++)
			{
				rgba[l * 4 + channel] = (byte)span[(int)(num3 >> 3 * l) & 7];
			}
		}

		private static ReadOnlySpan<byte> WeightsFor(int bits)
		{
			return bits switch
			{
				2 => Weights2, 
				3 => Weights3, 
				_ => Weights4, 
			};
		}

		public static void DecodeBc7(ReadOnlySpan<byte> block, Span<byte> rgba)
		{
			int i;
			for (i = 0; i < 8 && (block[0] & (1 << i)) == 0; i++)
			{
			}
			if (i == 8)
			{
				rgba.Slice(0, 64).Clear();
				return;
			}
			(int, int, int, int, int, int, int, int, int, int) tuple = Modes[i];
			Bits bits = new Bits(block);
			bits.Read(i + 1);
			int num = bits.Read(tuple.Item2);
			int num2 = bits.Read(tuple.Item3);
			int num3 = bits.Read(tuple.Item4);
			int num4 = tuple.Item1 * 2;
			Span<int> span = stackalloc int[24];
			for (int j = 0; j < 3; j++)
			{
				for (int k = 0; k < num4; k++)
				{
					span[k * 4 + j] = bits.Read(tuple.Item5);
				}
			}
			for (int l = 0; l < num4; l++)
			{
				span[l * 4 + 3] = ((tuple.Item6 > 0) ? bits.Read(tuple.Item6) : 255);
			}
			int num5 = tuple.Item5;
			int num6 = tuple.Item6;
			if (tuple.Item7 > 0 || tuple.Item8 > 0)
			{
				Span<int> span2 = stackalloc int[6];
				if (tuple.Item7 > 0)
				{
					for (int m = 0; m < num4; m++)
					{
						span2[m] = bits.Read(1);
					}
				}
				else
				{
					for (int n = 0; n < tuple.Item1; n++)
					{
						span2[n * 2] = (span2[n * 2 + 1] = bits.Read(1));
					}
				}
				for (int num7 = 0; num7 < num4; num7++)
				{
					for (int num8 = 0; num8 < 3; num8++)
					{
						span[num7 * 4 + num8] = (span[num7 * 4 + num8] << 1) | span2[num7];
					}
					if (num6 > 0)
					{
						span[num7 * 4 + 3] = (span[num7 * 4 + 3] << 1) | span2[num7];
					}
				}
				num5++;
				if (num6 > 0)
				{
					num6++;
				}
			}
			for (int num9 = 0; num9 < num4; num9++)
			{
				for (int num10 = 0; num10 < 3; num10++)
				{
					span[num9 * 4 + num10] = Expand(span[num9 * 4 + num10], num5);
				}
				if (num6 > 0)
				{
					span[num9 * 4 + 3] = Expand(span[num9 * 4 + 3], num6);
				}
			}
			Span<int> span3 = stackalloc int[16];
			int num11 = 0;
			int num12 = 0;
			if (tuple.Item1 == 2)
			{
				for (int num13 = 0; num13 < 16; num13++)
				{
					span3[num13] = Partition2[num * 16 + num13];
				}
				num11 = AnchorSecondOf2[num];
			}
			else if (tuple.Item1 == 3)
			{
				for (int num14 = 0; num14 < 16; num14++)
				{
					span3[num14] = Partition3[num * 16 + num14];
				}
				num11 = AnchorSecondOf3[num];
				num12 = AnchorThirdOf3[num];
			}
			else
			{
				span3.Clear();
			}
			Span<int> span4 = stackalloc int[16];
			Span<int> span5 = stackalloc int[16];
			for (int num15 = 0; num15 < 16; num15++)
			{
				bool flag = num15 == 0 || (tuple.Item1 >= 2 && num15 == num11) || (tuple.Item1 == 3 && num15 == num12);
				span4[num15] = bits.Read(tuple.Item9 - (flag ? 1 : 0));
			}
			if (tuple.Item10 > 0)
			{
				for (int num16 = 0; num16 < 16; num16++)
				{
					span5[num16] = bits.Read(tuple.Item10 - ((num16 == 0) ? 1 : 0));
				}
			}
			for (int num17 = 0; num17 < 16; num17++)
			{
				int num18 = span3[num17];
				int num19 = num18 * 2 * 4;
				int num20 = (num18 * 2 + 1) * 4;
				int num21 = span4[num17];
				int num22 = span4[num17];
				int num23 = tuple.Item9;
				int num24 = tuple.Item9;
				if (tuple.Item10 > 0)
				{
					num22 = span5[num17];
					num24 = tuple.Item10;
					if (num3 == 1)
					{
						int num25 = num22;
						num22 = num21;
						num21 = num25;
						int num26 = num24;
						num24 = num23;
						num23 = num26;
					}
				}
				byte w = WeightsFor(num23)[num21];
				byte w2 = WeightsFor(num24)[num22];
				int num27 = Lerp(span[num19], span[num20], w);
				int num28 = Lerp(span[num19 + 1], span[num20 + 1], w);
				int num29 = Lerp(span[num19 + 2], span[num20 + 2], w);
				int num30 = Lerp(span[num19 + 3], span[num20 + 3], w2);
				switch (num2)
				{
				case 1:
				{
					int num33 = num30;
					num30 = num27;
					num27 = num33;
					break;
				}
				case 2:
				{
					int num32 = num30;
					num30 = num28;
					num28 = num32;
					break;
				}
				case 3:
				{
					int num31 = num30;
					num30 = num29;
					num29 = num31;
					break;
				}
				}
				rgba[num17 * 4] = (byte)num27;
				rgba[num17 * 4 + 1] = (byte)num28;
				rgba[num17 * 4 + 2] = (byte)num29;
				rgba[num17 * 4 + 3] = (byte)num30;
			}
		}

		private static int Expand(int value, int bits)
		{
			if (bits < 8)
			{
				return (value << 8 - bits) | (value >> 2 * bits - 8);
			}
			return value;
		}

		private static int Lerp(int a, int b, int w)
		{
			return (64 - w) * a + w * b + 32 >> 6;
		}
	}

internal static class GpuTextureFormat
{
    public static int UnitBytes(GpuPixelFormat format) => format switch
    {
        GpuPixelFormat.Bc1Rgb or GpuPixelFormat.Bc4 => 8,
        GpuPixelFormat.Bc3 or GpuPixelFormat.Bc5 or GpuPixelFormat.Bc7 => 16,
        GpuPixelFormat.Rgba8 => 4,
        _ => 0,
    };
}
