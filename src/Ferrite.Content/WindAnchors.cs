using System;
using System.Buffers.Binary;
using System.Numerics;
using Ferrite.Content.Format;

namespace Ferrite.Content;

public static class WindAnchors
{
	public const float MaxReach = 16f;

	public const int Stride = 12;

	public const int ReachByte = 6;

	public const int StemByte = 7;

	public const int BaseByte = 8;

	public const int TwigByte = 9;

	public const int MaxTwig = 8388607;

	public const int RidesFlag = 8388608;

	private const int DirectionSteps = 2047;

	public static int DecodeTwig(ReadOnlySpan<byte> anchors, int vertex)
	{
		ReadOnlySpan<byte> readOnlySpan = anchors.Slice(vertex * 12 + 9, 3);
		return ((readOnlySpan[0] | (readOnlySpan[1] << 8) | (readOnlySpan[2] << 16)) & 0x7FFFFF) - 1;
	}

	public static int EncodeDirection(Vector3 d)
	{
		float num = MathF.Abs(d.X) + MathF.Abs(d.Y) + MathF.Abs(d.Z);
		if (!(num > 1E-12f))
		{
			return 0;
		}
		float num2 = d.X / num;
		float num3 = d.Z / num;
		if (d.Y < 0f)
		{
			float num4 = (1f - MathF.Abs(num3)) * (float)((num2 >= 0f) ? 1 : (-1));
			num3 = (1f - MathF.Abs(num2)) * (float)((num3 >= 0f) ? 1 : (-1));
			num2 = num4;
		}
		int num5 = (int)MathF.Round((Math.Clamp(num2, -1f, 1f) + 1f) * 0.5f * 2047f);
		int num6 = (int)MathF.Round((Math.Clamp(num3, -1f, 1f) + 1f) * 0.5f * 2047f);
		return 0x800000 | num5 | (num6 << 11);
	}

	public static Vector3 DecodeDirection(int bits)
	{
		if ((bits & 0x800000) == 0)
		{
			return Vector3.Zero;
		}
		float num = (float)(bits & 0x7FF) * 0.0009770396f - 1f;
		float num2 = (float)((bits >> 11) & 0x7FF) * 0.0009770396f - 1f;
		float num3 = 1f - MathF.Abs(num) - MathF.Abs(num2);
		if (num3 < 0f)
		{
			float num4 = (1f - MathF.Abs(num2)) * (float)((num >= 0f) ? 1 : (-1));
			num2 = (1f - MathF.Abs(num)) * (float)((num2 >= 0f) ? 1 : (-1));
			num = num4;
		}
		return Vector3.Normalize(new Vector3(num, num3, num2));
	}

	public static Vector3 DecodeBranch(ReadOnlySpan<byte> anchors, int vertex)
	{
		ReadOnlySpan<byte> readOnlySpan = anchors.Slice(vertex * 12 + 9, 3);
		return DecodeDirection(readOnlySpan[0] | (readOnlySpan[1] << 8) | (readOnlySpan[2] << 16));
	}

	public static bool DecodeRides(ReadOnlySpan<byte> anchors, int vertex)
	{
		return (anchors[vertex * 12 + 9 + 2] & 0x80) != 0;
	}

	public static float DecodeReach(byte q)
	{
		return (float)(q * q) * 0.0002460592f;
	}

	public static byte EncodeReach(float reach)
	{
		int i;
		for (i = (int)MathF.Ceiling(MathF.Sqrt(MathF.Max(reach, 0f) / 16f) * 255f); i < 255 && DecodeReach((byte)i) < reach; i++)
		{
		}
		return (byte)Math.Clamp(i, 1, 255);
	}

	public static RenderStream Describe(in RenderStream positions)
	{
		return new RenderStream
		{
			Attribute = MeshAttribute.WindAnchor,
			Format = MeshComponentFormat.UInt16,
			Dimension = 6,
			Encoding = RenderStreamEncoding.WindAnchor,
			Stride = 12,
			DecodeOffset = positions.DecodeOffset,
			DecodeScale = positions.DecodeScale
		};
	}

	public static bool TryGetStream(in CookedRenderMesh mesh, out RenderStream stream)
	{
		if (mesh.TryGetStream(MeshAttribute.WindAnchor, out stream) && stream.Encoding == RenderStreamEncoding.WindAnchor)
		{
			return stream.Stride == 12;
		}
		return false;
	}

	public static (Vector3 Anchor, float Reach, float StemGreen, float Base) Decode(in CookedRenderMesh mesh, ReadOnlySpan<byte> anchors, int vertex)
	{
		mesh.TryGetStream(MeshAttribute.Position, out var stream);
		ReadOnlySpan<byte> source = anchors.Slice(vertex * 12, 12);
		ushort num = BinaryPrimitives.ReadUInt16LittleEndian(source);
		ushort num2 = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(2));
		ushort num3 = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(4));
		return (Anchor: new Vector3(stream.DecodeOffset.X + (float)(int)num * stream.DecodeScale.X, stream.DecodeOffset.Y + (float)(int)num2 * stream.DecodeScale.Y, stream.DecodeOffset.Z + (float)(int)num3 * stream.DecodeScale.Z), Reach: DecodeReach(source[6]), StemGreen: (float)(int)source[7] / 255f, Base: (float)(int)source[8] / 255f);
	}
}
