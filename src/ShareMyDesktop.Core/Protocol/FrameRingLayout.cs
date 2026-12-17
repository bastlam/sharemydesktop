using System.Runtime.InteropServices;

namespace ShareMyDesktop.Core.Protocol;

// Copie C# du contrat v1 (src/protocol/smd_protocol.h). Les deux doivent rester identiques :
// ProtocolLayoutTests vérifie chaque taille et chaque position.
public static class FrameRingLayout
{
    public const string SharedName = @"Local\ShareMyDesktop.Frames.v1";

    // « SMD1 » en little-endian.
    public const uint Magic = 0x31444D53;
    public const ushort ProtocolMajor = 1;
    public const ushort ProtocolMinor = 0;

    public const int Width = 1280;
    public const int Height = 720;
    public const int Stride = Width;
    public const int FrameRateNumerator = 24;
    public const int FrameRateDenominator = 1;
    public const uint FourCcNv12 = 0x3231564E;

    public const int HeaderSize = 4096;
    public const int SlotCount = 3;
    public const int ReaderCount = 16;
    public const int LumaSize = Width * Height;
    public const int FrameSize = LumaSize * 3 / 2; // 1 382 400
    public const int TotalSize = HeaderSize + SlotCount * FrameSize; // 4 151 296

    public const int OffsetSlots = 128;
    public const int OffsetReaders = 512;
    public const int OffsetFrames = HeaderSize;
    public const int SlotStride = 64;
    public const int ReaderStride = 64;

    // Seuils de l'algorithme.
    public const int StaleMs = 500;
    public const int ReaderExpiryMs = 2000;
    public const int ReadersLostMs = 5000;

    public static int SlotOffset(int k) => OffsetSlots + SlotStride * k;

    public static int ReaderOffset(int r) => OffsetReaders + ReaderStride * r;

    public static int FrameOffset(int k) => OffsetFrames + FrameSize * k;
}

// Source de l'image publiée (champ contentKind d'une case).
public enum ContentKind : uint
{
    Neutral = 0,
    Screen = 1,
    Camera = 2,
    Image = 3,
    Unavailable = 4,
}

// État d'un filtre lecteur (champ status d'une case de lecteur).
public enum ReaderStatus : uint
{
    Ok = 0,
    IncompatibleVersion = 1,
    InvalidHeader = 2,
}

// En-tête : positions 0..127 (voir la table du contrat).
[StructLayout(LayoutKind.Explicit, Size = 128)]
public struct SmdHeader
{
    [FieldOffset(0)] public uint Magic;
    [FieldOffset(4)] public ushort ProtocolMajor;
    [FieldOffset(6)] public ushort ProtocolMinor;
    [FieldOffset(8)] public uint HeaderSize;
    [FieldOffset(12)] public uint TotalSize;
    [FieldOffset(16)] public uint Width;
    [FieldOffset(20)] public uint Height;
    [FieldOffset(24)] public uint PixelFormat;
    [FieldOffset(28)] public uint Stride;
    [FieldOffset(32)] public uint FrameSize;
    [FieldOffset(36)] public uint FrameRateNumerator;
    [FieldOffset(40)] public uint FrameRateDenominator;
    [FieldOffset(44)] public uint WriterProcessId;
    [FieldOffset(48)] public uint WriterGeneration;
    [FieldOffset(52)] public uint Reserved0;
    [FieldOffset(56)] public long WriterHeartbeatQpc;
    [FieldOffset(64)] public long QpcFrequency;
    [FieldOffset(72)] public ulong LatestSequence;
    [FieldOffset(80)] public uint ReaderOverflow;
}

// Case d'image k : position 128 + 64·k.
[StructLayout(LayoutKind.Explicit, Size = 64)]
public struct SmdSlot
{
    [FieldOffset(0)] public ulong Seqlock;
    [FieldOffset(8)] public ulong Sequence;
    [FieldOffset(16)] public long TimestampQpc;
    [FieldOffset(24)] public uint ContentKind;
}

// Case de lecteur r : position 512 + 64·r.
[StructLayout(LayoutKind.Explicit, Size = 64)]
public struct SmdReaderSlot
{
    [FieldOffset(0)] public uint ProcessId;
    [FieldOffset(4)] public uint InstanceId;
    [FieldOffset(8)] public long LastReadQpc;
    [FieldOffset(16)] public ushort FilterProtocolMajor;
    [FieldOffset(18)] public ushort FilterProtocolMinor;
    [FieldOffset(20)] public uint Status;
    [FieldOffset(24)] public uint FilterVersion;
}
