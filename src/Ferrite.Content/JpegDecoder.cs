using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Ferrite.Content;

[AllowAllocations("Decoding an image: LoadImage and the texture cook, never per frame")]
public static class JpegDecoder
{
	private sealed class JpegComponent
	{
		public int Id;

		public int H;

		public int V;

		public int QuantTable;

		public int DcTable;

		public int AcTable;

		public int BlocksX;

		public int BlocksY;

		public int SamplesX;

		public int SamplesY;

		public byte[] Samples;

		public byte[] Coefficients;

		public ushort[] Quant;

		public int Predictor;

		public Span<short> Block(int blockX, int blockY)
		{
			return MemoryMarshal.Cast<byte, short>(Coefficients.AsSpan((blockY * BlocksX + blockX) * 64 * 2, 128));
		}
	}

	private readonly record struct JpegScanParameters(bool Progressive, int Ss, int Se, int Ah, int Al, JpegHuffman[] DcTables, JpegHuffman[] AcTables, int RestartInterval);

	private sealed class JpegHuffman
	{
		public readonly int[] MaxCode = new int[17];

		public readonly int[] ValueOffset = new int[17];

		public readonly byte[] Values = new byte[256];

		public readonly ushort[] Fast = new ushort[512];

		public readonly int[] FastAc = new int[512];
	}

	private sealed class JpegPlane
	{
		private readonly byte[] _samples;

		private readonly int _stride;

		private readonly bool _full;

		private readonly int[] _x0;

		private readonly int[] _x1;

		private readonly int[] _y0;

		private readonly int[] _y1;

		private readonly float[] _tx;

		private readonly float[] _ty;

		private readonly float[] _across0;

		private readonly float[] _across1;

		private int _acrossRow0 = -1;

		private int _acrossRow1 = -1;

		private readonly float[] _sampleRow;

		public JpegPlane(JpegComponent c, int maxH, int maxV, int width, int height)
		{
			_samples = c.Samples;
			_stride = c.BlocksX * 8;
			_full = c.H == maxH && c.V == maxV;
			if (!_full)
			{
				Axis(width, c.H, maxH, c.SamplesX, out _x0, out _x1, out _tx);
				Axis(height, c.V, maxV, c.SamplesY, out _y0, out _y1, out _ty);
				_across0 = new float[width];
				_across1 = new float[width];
				_sampleRow = new float[_stride];
			}
		}

		private static void Axis(int size, int factor, int max, int samples, out int[] first, out int[] second, out float[] weight)
		{
			first = new int[size];
			second = new int[size];
			weight = new float[size];
			for (int i = 0; i < size; i++)
			{
				float num = ((float)i + 0.5f) * (float)factor / (float)max - 0.5f;
				int num2 = (int)MathF.Floor(num);
				weight[i] = num - (float)num2;
				first[i] = Math.Clamp(num2, 0, samples - 1);
				second[i] = Math.Clamp(num2 + 1, 0, samples - 1);
			}
		}

		public void Row(int y, float[] into)
		{
			if (_full)
			{
				Span<byte> span = _samples.AsSpan(y * _stride, into.Length);
				for (int i = 0; i < into.Length; i += 8)
				{
					Vector256.ConvertToSingle(Vector256.WidenLower(Vector256.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(in span[i])).AsByte().ToVector256Unsafe())).AsInt32()).StoreUnsafe(ref into[0], (nuint)i);
				}
				return;
			}
			float[] array = Across(_y0[y], null);
			float[] array2 = Across(_y1[y], array);
			float num = _ty[y];
			int j;
			for (j = 0; j + 8 <= array.Length; j += 8)
			{
				Vector256<float> vector = Vector256.LoadUnsafe(in array[0], (nuint)j);
				Vector256<float> vector2 = Vector256.LoadUnsafe(in array2[0], (nuint)j);
				(vector + (vector2 - vector) * Vector256.Create(num)).StoreUnsafe(ref into[0], (nuint)j);
			}
			for (; j < array.Length; j++)
			{
				into[j] = array[j] + (array2[j] - array[j]) * num;
			}
		}

		private float[] Across(int row, float[] keep)
		{
			if (row == _acrossRow0)
			{
				return _across0;
			}
			if (row == _acrossRow1)
			{
				return _across1;
			}
			float[] array;
			if (keep == _across0)
			{
				array = _across1;
			}
			else if (keep == _across1)
			{
				array = _across0;
			}
			else
			{
				array = ((_acrossRow0 < _acrossRow1) ? _across0 : _across1);
			}
			if (array == _across0)
			{
				_acrossRow0 = row;
			}
			else
			{
				_acrossRow1 = row;
			}
			Span<byte> span = _samples.AsSpan(row * _stride, _stride);
			for (int i = 0; i < _stride; i += 8)
			{
				Vector256.ConvertToSingle(Vector256.WidenLower(Vector256.WidenLower(Vector128.CreateScalarUnsafe(Unsafe.ReadUnaligned<ulong>(in span[i])).AsByte().ToVector256Unsafe())).AsInt32()).StoreUnsafe(ref _sampleRow[0], (nuint)i);
			}
			for (int j = 0; j < array.Length; j++)
			{
				float num = _sampleRow[_x0[j]];
				float num2 = _sampleRow[_x1[j]];
				array[j] = num + (num2 - num) * _tx[j];
			}
			return array;
		}
	}

	private ref struct JpegBits(ReadOnlySpan<byte> data, int position)
	{
		private readonly ReadOnlySpan<byte> _data = data;

		public int Position = position;

		private ulong _bits = 0uL;

		private int _count = 0;

		private bool _atMarker = false;

		private void Fill()
		{
			if (!_atMarker && Position + 8 <= _data.Length)
			{
				ulong num = BinaryPrimitives.ReadUInt64BigEndian(_data.Slice(Position));
				ulong num2 = ~num;
				if (((num2 - 72340172838076673L) & ~num2 & 0x8080808080808080uL) == 0L)
				{
					int num3 = 64 - _count >> 3;
					ulong num4 = ((num3 == 8) ? num : (num & ~(ulong.MaxValue >> num3 * 8)));
					_bits |= num4 >> _count;
					Position += num3;
					_count += num3 * 8;
					return;
				}
			}
			while (_count <= 56)
			{
				ulong num5 = 0uL;
				if (!_atMarker && Position < _data.Length)
				{
					num5 = _data[Position];
					if (num5 != 255)
					{
						Position++;
					}
					else if (Position + 1 < _data.Length && _data[Position + 1] == 0)
					{
						Position += 2;
					}
					else
					{
						_atMarker = true;
						num5 = 0uL;
					}
				}
				_bits |= num5 << 56 - _count;
				_count += 8;
			}
		}

		public int Peek(int n)
		{
			if (_count < n)
			{
				Fill();
			}
			return (int)(_bits >> 64 - n);
		}

		public void Skip(int n)
		{
			_bits <<= n;
			_count -= n;
		}

		public int Bits(int n)
		{
			if (n == 0)
			{
				return 0;
			}
			int result = Peek(n);
			Skip(n);
			return result;
		}

		public int Receive(int n)
		{
			int num = Bits(n);
			if (n <= 0 || num >= 1 << n - 1)
			{
				return num;
			}
			return num - (1 << n) + 1;
		}

		public int Decode(JpegHuffman table)
		{
			ushort num = table.Fast[Peek(9)];
			if (num != 0)
			{
				Skip(num >> 8);
				return num & 0xFF;
			}
			int num2 = Peek(16);
			for (int i = 10; i <= 16; i++)
			{
				int num3 = num2 >> 16 - i;
				if (num3 <= table.MaxCode[i])
				{
					Skip(i);
					return table.Values[num3 + table.ValueOffset[i]];
				}
			}
			throw new InvalidDataException("corrupt JPEG data: a Huffman code its table doesn't have");
		}

		public void Restart()
		{
			_bits = 0uL;
			_count = 0;
			_atMarker = false;
			while (Position + 1 < _data.Length)
			{
				if (_data[Position] == byte.MaxValue)
				{
					byte b = _data[Position + 1];
					if (b >= 208 && b <= 215)
					{
						Position += 2;
						break;
					}
					if (b != 0 && b != byte.MaxValue)
					{
						_atMarker = true;
						break;
					}
				}
				Position++;
			}
		}
	}

	private static readonly byte[] JpegZigZag = MakeJpegZigZag();

	private static readonly float[] JpegBasis = MakeJpegBasis();

	public static byte[] Decode(ReadOnlySpan<byte> jpeg, out int width, out int height, ArrayPool<byte> pool = null)
	{
		if (jpeg.Length < 4 || jpeg[0] != byte.MaxValue || jpeg[1] != 216)
		{
			throw new InvalidDataException("not a JPEG");
		}
		ushort[][] array = new ushort[4][];
		JpegHuffman[] array2 = new JpegHuffman[4];
		JpegHuffman[] array3 = new JpegHuffman[4];
		JpegComponent[] array4 = null;
		bool flag = false;
		width = 0;
		height = 0;
		int num = 1;
		int num2 = 1;
		int num3 = 0;
		int num4 = 0;
		int restartInterval = 0;
		int num5 = -1;
		bool flag2 = false;
		int num6 = 0;
		int num7 = 2;
		JpegComponent[] array6;
		while (num7 + 1 < jpeg.Length)
		{
			if (jpeg[num7] != byte.MaxValue)
			{
				num7++;
				continue;
			}
			int num8 = jpeg[num7 + 1];
			if (num8 == 255)
			{
				num7++;
				continue;
			}
			if (num8 == 217)
			{
				break;
			}
			bool flag3;
			switch (num8)
			{
			case 0:
			case 1:
			case 208:
			case 209:
			case 210:
			case 211:
			case 212:
			case 213:
			case 214:
			case 215:
			case 216:
				flag3 = true;
				break;
			default:
				flag3 = false;
				break;
			}
			if (flag3)
			{
				num7 += 2;
				continue;
			}
			if (num7 + 4 > jpeg.Length)
			{
				throw new InvalidDataException("truncated JPEG");
			}
			int num9 = (jpeg[num7 + 2] << 8) | jpeg[num7 + 3];
			if (num9 < 2 || num7 + 2 + num9 > jpeg.Length)
			{
				throw new InvalidDataException("truncated JPEG segment");
			}
			ReadOnlySpan<byte> readOnlySpan = jpeg.Slice(num7 + 4, num9 - 2);
			num7 += 2 + num9;
			switch (num8)
			{
			case 219:
				JpegQuantTables(readOnlySpan, array);
				break;
			case 196:
				JpegHuffmanTables(readOnlySpan, array2, array3);
				break;
			case 221:
				if (readOnlySpan.Length < 2)
				{
					throw new InvalidDataException("malformed JPEG restart interval");
				}
				restartInterval = (readOnlySpan[0] << 8) | readOnlySpan[1];
				break;
			case 224:
				flag2 |= readOnlySpan.StartsWith("JFIF\0"u8);
				break;
			case 238:
				if (readOnlySpan.Length >= 12 && readOnlySpan.StartsWith("Adobe"u8))
				{
					num5 = readOnlySpan[11];
				}
				break;
			case 192:
			case 193:
			case 194:
				if (array4 != null)
				{
					throw new InvalidDataException("a JPEG with a second frame");
				}
				flag = num8 == 194;
				array4 = JpegFrame(readOnlySpan, out width, out height);
				array6 = array4;
				foreach (JpegComponent jpegComponent2 in array6)
				{
					num = Math.Max(num, jpegComponent2.H);
					num2 = Math.Max(num2, jpegComponent2.V);
				}
				num3 = (width + 8 * num - 1) / (8 * num);
				num4 = (height + 8 * num2 - 1) / (8 * num2);
				array6 = array4;
				foreach (JpegComponent jpegComponent3 in array6)
				{
					jpegComponent3.BlocksX = num3 * jpegComponent3.H;
					jpegComponent3.BlocksY = num4 * jpegComponent3.V;
					jpegComponent3.SamplesX = (width * jpegComponent3.H + num - 1) / num;
					jpegComponent3.SamplesY = (height * jpegComponent3.V + num2 - 1) / num2;
					int num11 = jpegComponent3.BlocksX * 8 * jpegComponent3.BlocksY * 8;
					jpegComponent3.Samples = Buffer(pool, num11);
					if (flag)
					{
						jpegComponent3.Coefficients = Buffer(pool, jpegComponent3.BlocksX * jpegComponent3.BlocksY * 64 * 2);
						jpegComponent3.Coefficients.AsSpan(0, jpegComponent3.BlocksX * jpegComponent3.BlocksY * 64 * 2).Clear();
						jpegComponent3.Samples.AsSpan(0, num11).Clear();
					}
					else
					{
						jpegComponent3.Samples.AsSpan(0, num11).Fill(128);
					}
				}
				break;
			case 195:
				throw new InvalidDataException("lossless JPEGs (SOF3) aren't read");
			case 197:
			case 198:
			case 199:
				throw new InvalidDataException($"hierarchical JPEGs (SOF{num8 - 192}) aren't read");
			case 222:
			case 223:
				throw new InvalidDataException("hierarchical JPEGs (a DHP or EXP marker) aren't read");
			case 201:
			case 202:
			case 203:
			case 205:
			case 206:
			case 207:
				throw new InvalidDataException($"arithmetic-coded JPEGs (SOF{num8 - 192}) aren't read");
			case 247:
				throw new InvalidDataException("JPEG-LS files (SOF55, ITU-T T.87) aren't read");
			case 218:
			{
				if (array4 == null)
				{
					throw new InvalidDataException("a JPEG scan before its frame header");
				}
				JpegComponent[] array5 = JpegScanHeader(readOnlySpan, array4, flag, out var ss, out var se, out var ah, out var al);
				array6 = array5;
				foreach (JpegComponent jpegComponent in array6)
				{
					if (!flag || jpegComponent.Quant == null)
					{
						jpegComponent.Quant = array[jpegComponent.QuantTable] ?? throw new InvalidDataException($"a JPEG scan that uses quantisation table {jpegComponent.QuantTable}, which isn't defined");
					}
					bool num10 = !flag || (ss == 0 && ah == 0);
					bool flag4 = !flag || ss > 0;
					if ((num10 && array2[jpegComponent.DcTable] == null) || (flag4 && array3[jpegComponent.AcTable] == null))
					{
						throw new InvalidDataException("a JPEG scan that uses a Huffman table that isn't defined");
					}
				}
				JpegScanParameters p = new JpegScanParameters(flag, ss, se, ah, al, array2, array3, restartInterval);
				num7 = JpegScan(jpeg, num7, array5, in p, num3, num4);
				num6++;
				break;
			}
			}
		}
		if (array4 == null || num6 == 0)
		{
			throw new InvalidDataException("a JPEG without a frame or scan");
		}
		if (flag)
		{
			Span<float> span = stackalloc float[64];
			Span<float> t = stackalloc float[64];
			array6 = array4;
			foreach (JpegComponent jpegComponent4 in array6)
			{
				ushort[] array7 = jpegComponent4.Quant ?? array[jpegComponent4.QuantTable] ?? throw new InvalidDataException($"a JPEG component whose quantisation table {jpegComponent4.QuantTable} isn't defined");
				int num12 = (jpegComponent4.SamplesX + 7) / 8;
				int num13 = (jpegComponent4.SamplesY + 7) / 8;
				for (int j = 0; j < num13; j++)
				{
					for (int k = 0; k < num12; k++)
					{
						ref short reference = ref MemoryMarshal.GetReference(jpegComponent4.Block(k, j));
						ref ushort arrayDataReference = ref MemoryMarshal.GetArrayDataReference(array7);
						ref float reference2 = ref MemoryMarshal.GetReference(span);
						for (nuint num14 = 0u; num14 < 64; num14 += 16)
						{
							var (vector, vector2) = Vector256.Widen(Vector256.LoadUnsafe(in reference, num14));
							var (vector3, vector4) = Vector256.Widen(Vector256.LoadUnsafe(in arrayDataReference, num14));
							Vector256.ConvertToSingle(vector * vector3.AsInt32()).StoreUnsafe(ref reference2, num14);
							Vector256.ConvertToSingle(vector2 * vector4.AsInt32()).StoreUnsafe(ref reference2, num14 + 8);
						}
						JpegInverseDct(span, t, jpegComponent4, k, j);
					}
				}
				Free(pool, jpegComponent4.Coefficients);
				jpegComponent4.Coefficients = null;
			}
		}
		bool isRgb = array4.Length == 3 && (num5 == 0 || (num5 < 0 && !flag2 && array4[0].Id == 82 && array4[1].Id == 71 && array4[2].Id == 66));
		byte[] result = JpegPixels(array4, num, num2, width, height, isRgb, pool);
		array6 = array4;
		foreach (JpegComponent jpegComponent5 in array6)
		{
			Free(pool, jpegComponent5.Samples);
		}
		return result;
	}

	private static byte[] Buffer(ArrayPool<byte> pool, long length)
	{
		if (pool == null)
		{
			return new byte[length];
		}
		return pool.Rent(checked((int)length));
	}

	private static void Free(ArrayPool<byte> pool, byte[] buffer)
	{
		pool?.Return(buffer);
	}

	private static byte[] MakeJpegZigZag()
	{
		byte[] array = new byte[64];
		int num = 0;
		for (int i = 0; i < 15; i++)
		{
			for (int j = Math.Max(0, i - 7); j <= Math.Min(i, 7); j++)
			{
				int num2 = ((i % 2 == 0) ? (i - j) : j);
				array[num++] = (byte)(num2 * 8 + i - num2);
			}
		}
		return array;
	}

	private static float[] MakeJpegBasis()
	{
		float[] array = new float[64];
		for (int i = 0; i < 8; i++)
		{
			double num = ((i == 0) ? (1.0 / Math.Sqrt(2.0)) : 1.0);
			for (int j = 0; j < 8; j++)
			{
				array[i * 8 + j] = (float)(num / 2.0 * Math.Cos((double)((2 * j + 1) * i) * Math.PI / 16.0));
			}
		}
		return array;
	}

	private static void JpegQuantTables(ReadOnlySpan<byte> segment, ushort[][] tables)
	{
		int num = 0;
		while (num < segment.Length)
		{
			int num2 = segment[num] >> 4;
			int num3 = segment[num] & 0xF;
			if (num2 > 1 || num3 > 3)
			{
				throw new InvalidDataException("malformed JPEG quantisation table");
			}
			num++;
			int num4 = ((num2 == 0) ? 64 : 128);
			if (num + num4 > segment.Length)
			{
				throw new InvalidDataException("truncated JPEG quantisation table");
			}
			ushort[] array = new ushort[64];
			for (int i = 0; i < 64; i++)
			{
				array[JpegZigZag[i]] = ((num2 == 0) ? segment[num + i] : ((ushort)((segment[num + 2 * i] << 8) | segment[num + 2 * i + 1])));
			}
			tables[num3] = array;
			num += num4;
		}
	}

	private static void JpegHuffmanTables(ReadOnlySpan<byte> segment, JpegHuffman[] dcTables, JpegHuffman[] acTables)
	{
		int num3;
		for (int i = 0; i < segment.Length; i += 17 + num3)
		{
			if (i + 17 > segment.Length)
			{
				throw new InvalidDataException("truncated JPEG Huffman table");
			}
			int num = segment[i] >> 4;
			int num2 = segment[i] & 0xF;
			ReadOnlySpan<byte> readOnlySpan = segment.Slice(i + 1, 16);
			num3 = 0;
			ReadOnlySpan<byte> readOnlySpan2 = readOnlySpan;
			for (int j = 0; j < readOnlySpan2.Length; j++)
			{
				byte b = readOnlySpan2[j];
				num3 += b;
			}
			if (num > 1 || num2 > 3 || num3 > 256 || i + 17 + num3 > segment.Length)
			{
				throw new InvalidDataException("malformed JPEG Huffman table");
			}
			ReadOnlySpan<byte> readOnlySpan3 = segment.Slice(i + 17, num3);
			JpegHuffman jpegHuffman = new JpegHuffman();
			readOnlySpan3.CopyTo(jpegHuffman.Values);
			int num4 = 0;
			int num5 = 0;
			for (int k = 1; k <= 16; k++)
			{
				jpegHuffman.ValueOffset[k] = num5 - num4;
				if (num4 + readOnlySpan[k - 1] > 1 << k)
				{
					throw new InvalidDataException("malformed JPEG Huffman table: more codes than their lengths allow");
				}
				for (int l = 0; l < readOnlySpan[k - 1]; l++)
				{
					if (k <= 9)
					{
						int start = num4 << 9 - k;
						jpegHuffman.Fast.AsSpan(start, 1 << 9 - k).Fill((ushort)((k << 8) | readOnlySpan3[num5]));
					}
					num4++;
					num5++;
				}
				jpegHuffman.MaxCode[k] = ((readOnlySpan[k - 1] > 0) ? (num4 - 1) : (-1));
				num4 <<= 1;
			}
			if (num == 1)
			{
				FillFastAc(jpegHuffman);
			}
			((num == 0) ? dcTables : acTables)[num2] = jpegHuffman;
		}
	}

	private static void FillFastAc(JpegHuffman table)
	{
		for (int i = 0; i < 512; i++)
		{
			ushort num = table.Fast[i];
			int num2 = num >> 8;
			int num3 = (num & 0xFF) >> 4;
			int num4 = num & 0xF;
			if (num != 0 && num4 != 0 && num2 + num4 <= 9)
			{
				int num5 = (i >> 9 - num2 - num4) & ((1 << num4) - 1);
				int num6 = ((num5 < 1 << num4 - 1) ? (num5 - (1 << num4) + 1) : num5);
				table.FastAc[i] = (num6 << 16) | (num3 << 8) | (num2 + num4);
			}
		}
	}

	private static JpegComponent[] JpegFrame(ReadOnlySpan<byte> segment, out int width, out int height)
	{
		if (segment.Length < 6)
		{
			throw new InvalidDataException("malformed JPEG frame header");
		}
		if (segment[0] != 8)
		{
			throw new InvalidDataException($"{segment[0]}-bit JPEG samples aren't read (only 8-bit)");
		}
		height = (segment[1] << 8) | segment[2];
		width = (segment[3] << 8) | segment[4];
		int num = segment[5];
		if (height == 0)
		{
			throw new InvalidDataException("a JPEG whose height is left to a DNL marker isn't read");
		}
		if (width == 0 || (long)width * (long)height * 4 > Array.MaxLength)
		{
			throw new InvalidDataException($"a JPEG of {width}x{height}");
		}
		switch (num)
		{
		case 4:
			throw new InvalidDataException("four-component JPEGs (CMYK or YCCK) aren't read");
		case 1:
		case 3:
			if (segment.Length >= 6 + 3 * num)
			{
				JpegComponent[] array = new JpegComponent[num];
				int num2 = 0;
				while (num2 < num)
				{
					JpegComponent jpegComponent = new JpegComponent
					{
						Id = segment[6 + 3 * num2],
						H = segment[7 + 3 * num2] >> 4,
						V = (segment[7 + 3 * num2] & 0xF),
						QuantTable = segment[8 + 3 * num2]
					};
					int h = jpegComponent.H;
					if (h >= 1 && h <= 4)
					{
						h = jpegComponent.V;
						if (h >= 1 && h <= 4 && jpegComponent.QuantTable <= 3)
						{
							array[num2] = jpegComponent;
							num2++;
							continue;
						}
					}
					throw new InvalidDataException("malformed JPEG frame header: a sampling factor outside 1 to 4 or a quantisation table past 3");
				}
				return array;
			}
			goto default;
		default:
			throw new InvalidDataException($"{num}-component JPEGs aren't read (only grey and three components)");
		}
	}

	private static JpegComponent[] JpegScanHeader(ReadOnlySpan<byte> segment, JpegComponent[] components, bool progressive, out int ss, out int se, out int ah, out int al)
	{
		int num = ((segment.Length > 0) ? segment[0] : 0);
		if (num < 1 || num > components.Length || segment.Length < 4 + 2 * num)
		{
			throw new InvalidDataException("malformed JPEG scan header");
		}
		JpegComponent[] array = new JpegComponent[num];
		for (int i = 0; i < num; i++)
		{
			byte id = segment[1 + 2 * i];
			JpegComponent jpegComponent = Array.Find(components, (JpegComponent x) => x.Id == id) ?? throw new InvalidDataException("a JPEG scan of a component the frame doesn't have");
			jpegComponent.DcTable = segment[2 + 2 * i] >> 4;
			jpegComponent.AcTable = segment[2 + 2 * i] & 0xF;
			if (jpegComponent.DcTable > 3 || jpegComponent.AcTable > 3)
			{
				throw new InvalidDataException("malformed JPEG scan header: a Huffman table past 3");
			}
			array[i] = jpegComponent;
		}
		ss = segment[1 + 2 * num];
		se = segment[2 + 2 * num];
		ah = segment[3 + 2 * num] >> 4;
		al = segment[3 + 2 * num] & 0xF;
		if (progressive && (ss > se || se > 63 || (ss == 0 && se != 0) || (ss > 0 && num != 1) || al > 13))
		{
			throw new InvalidDataException("malformed JPEG progressive scan");
		}
		return array;
	}

	private static int JpegScan(ReadOnlySpan<byte> jpeg, int at, JpegComponent[] scan, in JpegScanParameters p, int mcusX, int mcusY)
	{
		JpegBits bits = new JpegBits(jpeg, at);
		Span<float> coefficients = stackalloc float[64];
		Span<float> scratch = stackalloc float[64];
		JpegComponent[] array = scan;
		for (int i = 0; i < array.Length; i++)
		{
			array[i].Predictor = 0;
		}
		int eobRun = 0;
		bool flag = scan.Length == 1;
		int num = (flag ? ((scan[0].SamplesX + 7) / 8) : mcusX);
		int num2 = (flag ? ((scan[0].SamplesY + 7) / 8) : mcusY);
		int num3 = num * num2;
		for (int j = 0; j < num3; j++)
		{
			if (p.RestartInterval > 0 && j > 0 && j % p.RestartInterval == 0)
			{
				bits.Restart();
				array = scan;
				for (int i = 0; i < array.Length; i++)
				{
					array[i].Predictor = 0;
				}
				eobRun = 0;
			}
			int num4 = j % num;
			int num5 = j / num;
			if (flag)
			{
				JpegBlock(ref bits, scan[0], num4, num5, in p, ref eobRun, coefficients, scratch);
				continue;
			}
			array = scan;
			foreach (JpegComponent jpegComponent in array)
			{
				for (int k = 0; k < jpegComponent.V; k++)
				{
					for (int l = 0; l < jpegComponent.H; l++)
					{
						JpegBlock(ref bits, jpegComponent, num4 * jpegComponent.H + l, num5 * jpegComponent.V + k, in p, ref eobRun, coefficients, scratch);
					}
				}
			}
		}
		int m;
		for (m = bits.Position; m + 1 < jpeg.Length; m++)
		{
			if (jpeg[m] == byte.MaxValue && jpeg[m + 1] != 0)
			{
				byte b = jpeg[m + 1];
				if (b < 208 || b > 215)
				{
					break;
				}
			}
		}
		return m;
	}

	private static void JpegBlock(ref JpegBits bits, JpegComponent c, int blockX, int blockY, in JpegScanParameters p, ref int eobRun, scoped Span<float> coefficients, scoped Span<float> scratch)
	{
		if (!p.Progressive)
		{
			JpegSequentialBlock(ref bits, c, p.DcTables[c.DcTable], p.AcTables[c.AcTable], coefficients);
			JpegInverseDct(coefficients, scratch, c, blockX, blockY);
			return;
		}
		Span<short> block = c.Block(blockX, blockY);
		if (p.Ss == 0)
		{
			if (p.Ah == 0)
			{
				c.Predictor += bits.Receive(JpegDcSize(bits.Decode(p.DcTables[c.DcTable])));
				block[0] = (short)(c.Predictor * (1 << p.Al));
			}
			else if (bits.Bits(1) != 0)
			{
				block[0] |= (short)(1 << p.Al);
			}
		}
		else if (p.Ah == 0)
		{
			JpegAcFirst(ref bits, p.AcTables[c.AcTable], block, p.Ss, p.Se, p.Al, ref eobRun);
		}
		else
		{
			JpegAcRefine(ref bits, p.AcTables[c.AcTable], block, p.Ss, p.Se, p.Al, ref eobRun);
		}
	}

	private static void JpegSequentialBlock(ref JpegBits bits, JpegComponent c, JpegHuffman dc, JpegHuffman ac, scoped Span<float> coefficients)
	{
		coefficients.Clear();
		c.Predictor += bits.Receive(JpegDcSize(bits.Decode(dc)));
		coefficients[0] = c.Predictor * c.Quant[0];
		int num = 1;
		while (num < 64)
		{
			int num2 = ac.FastAc[bits.Peek(9)];
			int num3;
			int num4;
			if (num2 != 0)
			{
				bits.Skip(num2 & 0xFF);
				num3 = num2 >> 16;
				num4 = (num2 >> 8) & 0xFF;
			}
			else
			{
				int num5 = bits.Decode(ac);
				int num6 = num5 & 0xF;
				num4 = num5 >> 4;
				if (num6 == 0)
				{
					if (num4 == 15)
					{
						num += 16;
						continue;
					}
					break;
				}
				num3 = bits.Receive(num6);
			}
			num += num4;
			if (num > 63)
			{
				throw new InvalidDataException("corrupt JPEG data: a coefficient past the end of its block");
			}
			byte b = JpegZigZag[num];
			coefficients[b] = num3 * c.Quant[b];
			num++;
		}
	}

	private static int JpegDcSize(int size)
	{
		if (size > 11)
		{
			throw new InvalidDataException($"corrupt JPEG data: a DC difference of {size} bits");
		}
		return size;
	}

	private static void JpegAcFirst(ref JpegBits bits, JpegHuffman ac, Span<short> block, int ss, int se, int al, ref int eobRun)
	{
		if (eobRun > 0)
		{
			eobRun--;
			return;
		}
		int num = ss;
		while (num <= se)
		{
			int num2 = ac.FastAc[bits.Peek(9)];
			int num3;
			int num4;
			if (num2 != 0)
			{
				bits.Skip(num2 & 0xFF);
				num3 = num2 >> 16;
				num4 = (num2 >> 8) & 0xFF;
			}
			else
			{
				int num5 = bits.Decode(ac);
				int num6 = num5 & 0xF;
				num4 = num5 >> 4;
				if (num6 == 0)
				{
					if (num4 < 15)
					{
						eobRun = (1 << num4) + bits.Bits(num4) - 1;
						break;
					}
					num += 16;
					continue;
				}
				num3 = bits.Receive(num6);
			}
			num += num4;
			if (num > se)
			{
				throw new InvalidDataException("corrupt JPEG data: a coefficient past the end of its band");
			}
			block[JpegZigZag[num]] = (short)(num3 * (1 << al));
			num++;
		}
	}

	private static void JpegAcRefine(ref JpegBits bits, JpegHuffman ac, Span<short> block, int ss, int se, int al, ref int eobRun)
	{
		int num = 1 << al;
		int i = ss;
		if (eobRun == 0)
		{
			for (; i <= se; i++)
			{
				int num2 = bits.Decode(ac);
				int num3 = num2 >> 4;
				int num4 = num2 & 0xF;
				int num5 = 0;
				if (num4 == 1)
				{
					num5 = ((bits.Bits(1) != 0) ? num : (-num));
				}
				else
				{
					if (num4 != 0)
					{
						throw new InvalidDataException("corrupt JPEG data: a refined coefficient of more than one bit");
					}
					if (num3 < 15)
					{
						eobRun = (1 << num3) + bits.Bits(num3);
						break;
					}
				}
				for (; i <= se; i++)
				{
					ref short reference = ref block[JpegZigZag[i]];
					if (reference != 0)
					{
						JpegCorrect(ref bits, ref reference, num);
						continue;
					}
					if (num3 == 0)
					{
						reference = (short)num5;
						break;
					}
					num3--;
				}
			}
		}
		if (eobRun <= 0)
		{
			return;
		}
		for (; i <= se; i++)
		{
			ref short reference2 = ref block[JpegZigZag[i]];
			if (reference2 != 0)
			{
				JpegCorrect(ref bits, ref reference2, num);
			}
		}
		eobRun--;
	}

	private static void JpegCorrect(ref JpegBits bits, ref short coefficient, int bit)
	{
		if (bits.Bits(1) != 0)
		{
			coefficient += (short)((coefficient > 0) ? bit : (-bit));
		}
	}

	private static void JpegInverseDct(Span<float> coefficients, Span<float> t, JpegComponent c, int blockX, int blockY)
	{
		int num = c.BlocksX * 8;
		Span<byte> span = c.Samples.AsSpan(blockY * 8 * num + blockX * 8);
		if (((ReadOnlySpan<float>)coefficients.Slice(1)).IndexOfAnyExcept(0f) < 0)
		{
			byte value = JpegSample(coefficients[0] / 8f);
			for (int i = 0; i < 8; i++)
			{
				span.Slice(i * num, 8).Fill(value);
			}
			return;
		}
		ref float arrayDataReference = ref MemoryMarshal.GetArrayDataReference(JpegBasis);
		ref float reference = ref MemoryMarshal.GetReference(coefficients);
		ref float reference2 = ref MemoryMarshal.GetReference(t);
		int num2 = 0;
		for (int j = 0; j < 8; j++)
		{
			Vector256<float> zero = Vector256<float>.Zero;
			bool flag = false;
			for (int k = 0; k < 8; k++)
			{
				float num3 = Unsafe.Add(ref reference, j * 8 + k);
				if (num3 != 0f)
				{
					zero += Vector256.Create(num3) * Vector256.LoadUnsafe(in arrayDataReference, (nuint)(k * 8));
					flag = true;
				}
			}
			if (flag)
			{
				zero.StoreUnsafe(ref reference2, (nuint)(j * 8));
				num2 |= 1 << j;
			}
		}
		Vector256<float> vector = Vector256.Create(128.5f);
		Vector256<float> right = Vector256.Create(255f);
		ref byte reference3 = ref MemoryMarshal.GetReference(span);
		for (int l = 0; l < 8; l++)
		{
			Vector256<float> zero2 = Vector256<float>.Zero;
			for (int m = 0; m < 8; m++)
			{
				if ((num2 & (1 << m)) != 0)
				{
					zero2 += Vector256.Create(Unsafe.Add(ref arrayDataReference, m * 8 + l)) * Vector256.LoadUnsafe(in reference2, (nuint)(m * 8));
				}
			}
			Vector256<int> values = Vector256.ConvertToInt32(Vector256.Min(Vector256.Max(Vector256.Floor(zero2 + vector), Vector256<float>.Zero), right));
			Unsafe.WriteUnaligned(ref Unsafe.Add(ref reference3, l * num), Bytes(values));
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static ulong Bytes(Vector256<int> values)
	{
		Vector256<short> vector = Vector256.Narrow(values, values);
		return Vector256.Narrow(vector, vector).AsUInt64().ToScalar();
	}

	private static byte JpegSample(float value)
	{
		return (byte)Math.Clamp((int)MathF.Floor(value + 128.5f), 0, 255);
	}

	private static byte[] JpegPixels(JpegComponent[] components, int maxH, int maxV, int width, int height, bool isRgb, ArrayPool<byte> pool)
	{
		byte[] array = Buffer(pool, (long)width * (long)height * 4);
		JpegPlane[] array2 = new JpegPlane[components.Length];
		for (int i = 0; i < array2.Length; i++)
		{
			array2[i] = new JpegPlane(components[i], maxH, maxV, width, height);
		}
		int num = (width + 7) & -8;
		float[] array3 = new float[num];
		float[] array4 = ((array2.Length > 1) ? new float[num] : null);
		float[] array5 = ((array2.Length > 1) ? new float[num] : null);
		Span<uint> span = stackalloc uint[8];
		for (int j = 0; j < height; j++)
		{
			array2[0].Row(j, array3);
			if (array2.Length > 1)
			{
				array2[1].Row(j, array4);
				array2[2].Row(j, array5);
			}
			Span<uint> span2 = MemoryMarshal.Cast<byte, uint>(array.AsSpan(j * width * 4, width * 4));
			for (int k = 0; k < width; k += 8)
			{
				Vector256<float> vector = Vector256.LoadUnsafe(in array3[0], (nuint)k);
				Vector256<int> vector2;
				Vector256<int> vector3;
				Vector256<int> vector4;
				if (array2.Length == 1)
				{
					vector2 = (vector3 = (vector4 = JpegBytes(vector)));
				}
				else if (isRgb)
				{
					vector2 = JpegBytes(vector);
					vector3 = JpegBytes(Vector256.LoadUnsafe(in array4[0], (nuint)k));
					vector4 = JpegBytes(Vector256.LoadUnsafe(in array5[0], (nuint)k));
				}
				else
				{
					Vector256<float> vector5 = Vector256.LoadUnsafe(in array4[0], (nuint)k) - Vector256.Create(128f);
					Vector256<float> vector6 = Vector256.LoadUnsafe(in array5[0], (nuint)k) - Vector256.Create(128f);
					vector2 = JpegBytes(vector + Vector256.Create(1.402f) * vector6);
					vector3 = JpegBytes(vector - Vector256.Create(0.344136f) * vector5 - Vector256.Create(0.714136f) * vector6);
					vector4 = JpegBytes(vector + Vector256.Create(1.772f) * vector5);
				}
				Vector256<uint> source = (vector2 | (vector3 << 8) | (vector4 << 16) | Vector256.Create(-16777216)).AsUInt32();
				if (k + 8 <= width)
				{
					source.StoreUnsafe(ref span2[0], (nuint)k);
					continue;
				}
				source.StoreUnsafe(ref span[0]);
				span.Slice(0, width - k).CopyTo(span2.Slice(k));
			}
		}
		return array;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector256<int> JpegBytes(Vector256<float> values)
	{
		return Vector256.ConvertToInt32(Vector256.Min(Vector256.Max(Vector256.Floor(values + Vector256.Create(0.5f)), Vector256<float>.Zero), Vector256.Create(255f)));
	}
}
