using System.Buffers.Binary;

namespace Ferrite.Core;

/// <summary>Little-endian primitive read/write helpers over byte spans.</summary>
public static class Le
{
    public static ushort U16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16LittleEndian(b.Slice(o, 2));
    public static uint U32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32LittleEndian(b.Slice(o, 4));
    public static ulong U64(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt64LittleEndian(b.Slice(o, 8));
    public static short I16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadInt16LittleEndian(b.Slice(o, 2));
    public static int I32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadInt32LittleEndian(b.Slice(o, 4));
    public static long I64(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadInt64LittleEndian(b.Slice(o, 8));
    public static float F32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadSingleLittleEndian(b.Slice(o, 4));
    public static double F64(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadDoubleLittleEndian(b.Slice(o, 8));

    public static void P16(Span<byte> b, int o, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(o, 2), v);
    public static void P32(Span<byte> b, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.Slice(o, 4), v);
    public static void P64(Span<byte> b, int o, ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(b.Slice(o, 8), v);

    /// <summary>Reads a 4-byte ASCII magic as a string (e.g. "FPAK").</summary>
    public static string Magic4(ReadOnlySpan<byte> b, int o = 0) =>
        new string(new[] { (char)b[o], (char)b[o + 1], (char)b[o + 2], (char)b[o + 3] });
}