namespace ShareMyDesktop.Core.Protocol;

// Écrivain unique de l'anneau (côté application), selon la section « Contrat en mémoire
// partagée » du document de conception. Aucun verrou n'est partagé entre processus :
// un processus qui plante ne bloque jamais l'autre.
public sealed unsafe class FrameRingWriter : IDisposable
{
    private readonly IRingMemory _memory;
    private readonly IClock _clock;
    private readonly byte* _base;
    private bool _hasPublished;
    private bool _writeInProgress;
    private int _pendingSlot;
    private ulong _pendingSequence;

    // Verrou de l'écrivain : pris par la publication d'une image de source ET par Stop.
    // La boucle vérifie l'état sous ce verrou : aucune image d'écran ne peut suivre un Stop.
    public object SyncRoot { get; } = new();

    public FrameRingWriter(IRingMemory memory, IClock clock, uint processId)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(clock);
        if (memory.Size < FrameRingLayout.TotalSize)
        {
            throw new ArgumentException("Ring memory is smaller than the protocol size.", nameof(memory));
        }

        _memory = memory;
        _clock = clock;
        _base = memory.Base;
        Initialize(processId);
    }

    public IRingMemory Memory => _memory;

    public ref SmdHeader Header => ref *(SmdHeader*)_base;

    public ulong LatestSequence => Volatile.Read(ref Header.LatestSequence);

    public uint Generation => Header.WriterGeneration;

    private ref SmdSlot Slot(int k) => ref *(SmdSlot*)(_base + FrameRingLayout.SlotOffset(k));

    // Initialise l'en-tête, ou le réinitialise dans l'ordre du cycle de vie si l'objet existait.
    private void Initialize(uint processId)
    {
        ref SmdHeader h = ref Header;
        bool reusable = _memory.Existed
            && h.Magic == FrameRingLayout.Magic
            && h.ProtocolMajor == FrameRingLayout.ProtocolMajor
            && h.TotalSize == FrameRingLayout.TotalSize;

        if (reusable)
        {
            // Ordre imposé : battement, seqlocks, dernière séquence, puis génération et PID.
            Volatile.Write(ref h.WriterHeartbeatQpc, 0);
            for (int k = 0; k < FrameRingLayout.SlotCount; k++)
            {
                Volatile.Write(ref Slot(k).Seqlock, 0UL);
            }

            Interlocked.Exchange(ref h.LatestSequence, 0UL);
            Interlocked.Increment(ref h.WriterGeneration);
            Volatile.Write(ref h.WriterProcessId, processId);
            return;
        }

        // Objet neuf (ou d'une version majeure inconnue) : on réécrit tout l'en-tête.
        uint previousGeneration = h.Magic == FrameRingLayout.Magic ? h.WriterGeneration : 0;
        new Span<byte>(_base, FrameRingLayout.OffsetReaders).Clear();
        h.Magic = FrameRingLayout.Magic;
        h.ProtocolMajor = FrameRingLayout.ProtocolMajor;
        h.ProtocolMinor = FrameRingLayout.ProtocolMinor;
        h.HeaderSize = FrameRingLayout.HeaderSize;
        h.TotalSize = FrameRingLayout.TotalSize;
        h.Width = FrameRingLayout.Width;
        h.Height = FrameRingLayout.Height;
        h.PixelFormat = FrameRingLayout.FourCcNv12;
        h.Stride = FrameRingLayout.Stride;
        h.FrameSize = FrameRingLayout.FrameSize;
        h.FrameRateNumerator = FrameRingLayout.FrameRateNumerator;
        h.FrameRateDenominator = FrameRingLayout.FrameRateDenominator;
        h.QpcFrequency = _clock.Frequency;
        h.WriterProcessId = processId;
        Interlocked.Exchange(ref h.WriterGeneration, previousGeneration + 1);
    }

    // Ouvre l'écriture de la séquence suivante et renvoie le tampon NV12 à remplir.
    // Le tampon k = n mod 3 n'est jamais le dernier publié.
    public Span<byte> BeginFrame()
    {
        if (_writeInProgress)
        {
            throw new InvalidOperationException("A frame write is already in progress.");
        }

        _pendingSequence = LatestSequence + 1;
        _pendingSlot = (int)(_pendingSequence % FrameRingLayout.SlotCount);
        Interlocked.Increment(ref Slot(_pendingSlot).Seqlock); // impair : écriture en cours
        _writeInProgress = true;
        return new Span<byte>(_base + FrameRingLayout.FrameOffset(_pendingSlot), FrameRingLayout.FrameSize);
    }

    // Termine l'écriture et publie la séquence.
    public ulong CommitFrame(ContentKind kind)
    {
        if (!_writeInProgress)
        {
            throw new InvalidOperationException("No frame write in progress.");
        }

        ref SmdSlot slot = ref Slot(_pendingSlot);
        slot.Sequence = _pendingSequence;
        slot.TimestampQpc = _clock.NowQpc;
        slot.ContentKind = (uint)kind;
        Interlocked.Increment(ref slot.Seqlock); // pair, barrière complète
        Interlocked.Exchange(ref Header.LatestSequence, _pendingSequence);
        _writeInProgress = false;
        _hasPublished = true;
        Heartbeat();
        return _pendingSequence;
    }

    // Copie une image NV12 complète et la publie.
    public ulong Publish(ReadOnlySpan<byte> nv12, ContentKind kind)
    {
        if (nv12.Length != FrameRingLayout.FrameSize)
        {
            throw new ArgumentException("NV12 frame has the wrong size.", nameof(nv12));
        }

        nv12.CopyTo(BeginFrame());
        return CommitFrame(kind);
    }

    // Battement écrit à chaque tour de boucle ; jamais avant la première image publiée.
    public void Heartbeat()
    {
        if (_hasPublished)
        {
            Volatile.Write(ref Header.WriterHeartbeatQpc, _clock.NowQpc);
        }
    }

    // Lit et efface readerOverflow. Un filtre sans case remet l'indicateur à 1 à chaque
    // nouvel essai de réservation (une fois par seconde) : l'indicateur reste vrai tant
    // que la table est pleine et retombe dès qu'une case s'est libérée.
    public bool TakeReaderOverflow() => Interlocked.Exchange(ref Header.ReaderOverflow, 0u) != 0;

    // À la fermeture : battement remis à 0 pour que le filtre serve l'image neutre tout de suite.
    public void MarkStopped()
    {
        Volatile.Write(ref Header.WriterHeartbeatQpc, 0);
        _hasPublished = false;
    }

    public void Dispose() => _memory.Dispose();
}
