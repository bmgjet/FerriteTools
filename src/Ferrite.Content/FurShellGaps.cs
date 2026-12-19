using System;
using System.Buffers;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public static class FurShellGaps
{
	public const float MetresAStep = 0.0002f;

	public static bool TryWrite(CookedRenderMesh mesh, ReadOnlySpan<byte> colors, Span<byte> into)
	{
		int vertexCount = mesh.VertexCount;
		if (colors.Length >= vertexCount * 4 && into.Length >= vertexCount * 4 && mesh.TryGetStream(MeshAttribute.TexCoord0, out var stream))
		{
			int stride = stream.Stride;
			if (stride == 4 || stride == 8)
			{
				Vector3[] array = ArrayPool<Vector3>.Shared.Rent(vertexCount);
				ulong[] array2 = ArrayPool<ulong>.Shared.Rent(vertexCount);
				ulong[] array3 = ArrayPool<ulong>.Shared.Rent(vertexCount);
				int[] array4 = ArrayPool<int>.Shared.Rent(vertexCount);
				byte[] array5 = ArrayPool<byte>.Shared.Rent(vertexCount);
				ReadOnlySpan<byte> readOnlySpan = mesh.StreamBytes(in stream);
				for (int i = 0; i < vertexCount; i++)
				{
					array[i] = mesh.Position(i);
					array2[i] = ((stream.Stride == 4) ? BitConverter.ToUInt32(readOnlySpan.Slice(i * 4, 4)) : BitConverter.ToUInt64(readOnlySpan.Slice(i * 8, 8)));
				}
				colors.Slice(0, vertexCount * 4).CopyTo(into);
				bool result = Write(array.AsSpan(0, vertexCount), array2.AsSpan(0, vertexCount), into.Slice(0, vertexCount * 4), array3, array4, array5.AsSpan(0, vertexCount)) > 0;
				ReadOnlySpan<RenderSubMesh> subMeshes = mesh.SubMeshes;
				for (stride = 0; stride < subMeshes.Length; stride++)
				{
					ref readonly RenderSubMesh reference = ref subMeshes[stride];
					bool flag = false;
					for (int j = 0; j < reference.IndexCount; j++)
					{
						if (flag)
						{
							break;
						}
						flag = array5[mesh.Index(reference.FirstIndex + j)] != 0;
					}
					if (!flag)
					{
						continue;
					}
					for (int k = 0; k < reference.IndexCount; k++)
					{
						int num = (int)mesh.Index(reference.FirstIndex + k);
						if (array5[num] == 0 && into[num * 4] == into[num * 4 + 1] && into[num * 4] == into[num * 4 + 2])
						{
							into[num * 4 + 1] = (into[num * 4 + 2] = 0);
						}
						array5[num] = 1;
					}
				}
				ArrayPool<Vector3>.Shared.Return(array);
				ArrayPool<ulong>.Shared.Return(array2);
				ArrayPool<ulong>.Shared.Return(array3);
				ArrayPool<int>.Shared.Return(array4);
				ArrayPool<byte>.Shared.Return(array5);
				return result;
			}
		}
		return false;
	}

	public static int Write(ReadOnlySpan<Vector3> positions, ReadOnlySpan<ulong> uvs, Span<byte> colors, Span<ulong> keys, Span<int> order, Span<byte> strand)
	{
		int length = positions.Length;
		int num = 0;
		strand.Slice(0, length).Clear();
		for (int i = 0; i < length; i++)
		{
			if (colors[i * 4] == colors[i * 4 + 1] && colors[i * 4] == colors[i * 4 + 2])
			{
				keys[num] = (ulong)((((long)uvs[i] * -7046029254386353131L) & -256) | colors[i * 4]);
				order[num++] = i;
			}
		}
		keys.Slice(0, num).Sort(order.Slice(0, num));
		int num2 = 0;
		int num3 = 0;
		while (num3 < num)
		{
			int j;
			for (j = num3 + 1; j < num && (keys[j] ^ keys[num3]) < 256; j++)
			{
			}
			int num4 = order[num3];
			int num5 = order[j - 1];
			int num6 = colors[num4 * 4];
			int num7 = colors[num5 * 4];
			if (num7 > num6)
			{
				float num8 = Vector3.Distance(positions[num5], positions[num4]) / (float)(num7 - num6);
				int num9 = 0;
				int num10 = -1;
				int num11 = num4;
				for (int k = num3; k < j; k++)
				{
					int num12 = order[k];
					if (colors[num12 * 4] != colors[num11 * 4])
					{
						num10 = num11;
						num9 = colors[num11 * 4];
						num11 = num12;
					}
					byte b = colors[num12 * 4];
					float num13 = ((num10 < 0) ? (num8 * (float)(int)b) : Vector3.Distance(positions[num11], positions[num10]));
					colors[num12 * 4 + 1] = (byte)(b - num9);
					colors[num12 * 4 + 2] = (byte)Math.Clamp((int)MathF.Round(num13 / 0.0002f), 1, 255);
					strand[num12] = 1;
					num2++;
				}
			}
			num3 = j;
		}
		return num2;
	}
}
