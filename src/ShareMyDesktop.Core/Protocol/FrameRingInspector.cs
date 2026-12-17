namespace ShareMyDesktop.Core.Protocol;

// Résultat d'une lecture d'image dans l'anneau.
public readonly record struct FrameReadResult(bool Success, ulong Sequence, ContentKind Kind, long TimestampQpc);

// Instantané d'une case de lecteur (un filtre chargé dans Teams ou un navigateur).
public readonly record struct ReaderInfo(
    int Index,
    uint ProcessId,
    uint InstanceId,
    double MsSinceLastRead,
    ushort ProtocolMajor,
    ushort ProtocolMinor,
    ReaderStatus Status,
    uint FilterVersion)
{
    public bool IsActive => MsSinceLastRead < FrameRingLayout.ReaderExpiryMs;
}

// Instantané de l'en-tête pour l'écran « État » et le diagnostic.
public readonly record struct RingSnapshot(
    uint Magic,
    ushort ProtocolMajor,
    ushort ProtocolMinor,
    uint WriterProcessId,
    uint WriterGeneration,
    double MsSinceHeartbeat,
    ulong LatestSequence,
    bool ReaderOverflow,
    IReadOnlyList<ReaderInfo> Readers)
{
    public int ActiveReaderCount => Readers.Count(r => r.IsActive);
}

// Lecture C# de l'anneau (aperçu, écran « État », diagnostic), avec l'algorithme
// de lecture du contrat (seqlock, au plus 2 essais).
public sealed unsafe class FrameRingInspector
{
    private readonly byte* _base;
    private readonly IClock _clock;

    public FrameRingInspector(IRingMemory memory, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(clock);
        _base = memory.Base;
        _clock = clock;
    }

    private ref SmdHeader Header => ref *(SmdHeader*)_base;

    private ref SmdSlot Slot(int k) => ref *(SmdSlot*)(_base + FrameRingLayout.SlotOffset(k));

    private ref SmdReaderSlot Reader(int r) => ref *(SmdReaderSlot*)(_base + FrameRingLayout.ReaderOffset(r));

    // Numéro de la dernière image publiée (0 = aucune).
    public ulong LatestSequence => Volatile.Read(ref Header.LatestSequence);

    // Copie la dernière image publiée dans destination (taille d'une image NV12).
    public FrameReadResult TryReadLatest(Span<byte> destination)
    {
        if (destination.Length < FrameRingLayout.FrameSize)
        {
            throw new ArgumentException("Destination buffer too small.", nameof(destination));
        }

        for (int attempt = 0; attempt < 2; attempt++)
        {
            ulong n = Volatile.Read(ref Header.LatestSequence);
            if (n == 0)
            {
                return default;
            }

            int k = (int)(n % FrameRingLayout.SlotCount);
            ref SmdSlot slot = ref Slot(k);
            ulong s1 = Volatile.Read(ref slot.Seqlock);
            if ((s1 & 1) != 0)
            {
                continue;
            }

            new ReadOnlySpan<byte>(_base + FrameRingLayout.FrameOffset(k), FrameRingLayout.FrameSize).CopyTo(destination);
            Interlocked.MemoryBarrier();
            ulong s2 = Volatile.Read(ref slot.Seqlock);
            if (s1 == s2 && slot.Sequence == n)
            {
                return new FrameReadResult(true, n, (ContentKind)slot.ContentKind, slot.TimestampQpc);
            }
        }

        return default;
    }

    public RingSnapshot Snapshot()
    {
        long now = _clock.NowQpc;
        ref SmdHeader h = ref Header;
        var readers = new List<ReaderInfo>();
        for (int r = 0; r < FrameRingLayout.ReaderCount; r++)
        {
            ref SmdReaderSlot slot = ref Reader(r);
            uint pid = Volatile.Read(ref slot.ProcessId);
            if (pid == 0)
            {
                continue;
            }

            long lastRead = Volatile.Read(ref slot.LastReadQpc);
            readers.Add(new ReaderInfo(
                r,
                pid,
                slot.InstanceId,
                lastRead == 0 ? double.PositiveInfinity : _clock.ElapsedMs(lastRead, now),
                slot.FilterProtocolMajor,
                slot.FilterProtocolMinor,
                (ReaderStatus)slot.Status,
                slot.FilterVersion));
        }

        long heartbeat = Volatile.Read(ref h.WriterHeartbeatQpc);
        return new RingSnapshot(
            h.Magic,
            h.ProtocolMajor,
            h.ProtocolMinor,
            h.WriterProcessId,
            h.WriterGeneration,
            heartbeat == 0 ? double.PositiveInfinity : _clock.ElapsedMs(heartbeat, now),
            Volatile.Read(ref h.LatestSequence),
            Volatile.Read(ref h.ReaderOverflow) != 0,
            readers);
    }

    // Nombre de lecteurs actifs (lastReadQpc de moins de 2 s), ou null si la table a débordé.
    public int? ActiveReaderCount()
    {
        RingSnapshot snapshot = Snapshot();
        return snapshot.ReaderOverflow ? null : snapshot.ActiveReaderCount;
    }
}
