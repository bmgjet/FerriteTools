namespace Ferrite.Core;

/// <summary>
/// FACL — AudioClip container (.fblk in store/audio-clip).
/// Header layout confirmed by the client validator (RustClient.exe @ 0x2E5D670) and sample files:
/// <code>
/// +0x10 u64 payloadSize        (region size referenced by validator arithmetic)
/// +0x18 u64 sampleCount        (e.g. 233530 ≈ 5.3 s @ 44.1 kHz)
/// +0x20 i32 channels           (e.g. 2)
/// +0x24 i32 sampleRate         (e.g. 44100)
/// +0x28 u32 flags              (0x00010102 observed)
/// +0x2C f32 volume             (0.8 observed)
/// +0x30 i32 channels (repeat)
/// +0x34 i32 sampleRate (repeat)
/// +0x38 u64 blob0Offset        (file offset of the OggS stream — verified)
/// +0x40 u64 f40                (validator: payloadSize - f40 >= blob0Offset)
/// +0x48 u64 blob2Offset        (validator: payloadSize - f50 >= blob2Offset)
/// +0x50 u64 f50
/// </code>
/// The audio payload is an Ogg (Vorbis/Opus) stream starting at blob0Offset.
/// </summary>
public sealed class AudioClipContainer : FerriteContainer
{
    public ulong PayloadSize => U64At(0x10);
    public ulong SampleCount => U64At(0x18);
    public int Channels => Le.I32(Raw.Span, 0x20);
    public int SampleRate => Le.I32(Raw.Span, 0x24);
    public uint Flags => Le.U32(Raw.Span, 0x28);
    public float Volume => Le.F32(Raw.Span, 0x2C);
    public long Blob0Offset => (long)U64At(0x38);
    public ulong F40 => U64At(0x40);
    public long Blob2Offset => (long)U64At(0x48);
    public ulong F50 => U64At(0x50);

    internal static AudioClipContainer Create(byte[] data, ushort version, AssetType type, uint field08, uint headerSize)
    {
        var c = new AudioClipContainer
        {
            Magic = "FACL",
            Version = version,
            Type = type,
            Field08 = field08,
            HeaderSize = headerSize,
            Raw = data,
        };
        var blobs = new List<ContainerBlob>();
        long off = c.Blob0Offset;
        if (off > 0 && off < data.Length)
        {
            bool ogg = off + 4 <= data.Length && Le.Magic4(data, (int)off) == "OggS";
            blobs.Add(new ContainerBlob(0, off, data.Length - off,
                ogg ? "ogg-audio" : "payload (OggS marker not found — verify!)"));
        }
        c.Blobs = blobs;
        return c;
    }

    public override string DumpFields() => base.DumpFields() +
        $"payloadSize=0x{PayloadSize:X} sampleCount={SampleCount} channels={Channels} sampleRate={SampleRate}\n" +
        $"flags=0x{Flags:X} volume={Volume} blob0Offset=0x{Blob0Offset:X} f40={F40} blob2Offset=0x{Blob2Offset:X} f50={F50}\n" +
        $"blobs: {string.Join(", ", Blobs.Select(b => $"[{b.Index}] {b.Label} @0x{b.Offset:X} len {b.Length}"))}\n" +
        $"markers: {string.Join(", ", ScanMarkers().Take(5).Select(m => $"{m.Marker}@0x{m.Offset:X}"))}\n";
}