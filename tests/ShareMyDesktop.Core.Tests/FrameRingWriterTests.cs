using System.Runtime.InteropServices;
using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Tests;

public unsafe class FrameRingWriterTests
{
    private static byte[] Frame(byte luma)
    {
        var f = new byte[FrameRingLayout.FrameSize];
        f.AsSpan(0, FrameRingLayout.LumaSize).Fill(luma);
        f.AsSpan(FrameRingLayout.LumaSize).Fill(128);
        return f;
    }

    [Fact]
    public void Header_is_initialized_per_contract()
    {
        using var memory = new UnmanagedRingMemory();
        var clock = new FakeClock();
        var writer = new FrameRingWriter(memory, clock, 1234);
        ref SmdHeader h = ref writer.Header;
        Assert.Equal(0x31444D53u, h.Magic);
        Assert.Equal(1, h.ProtocolMajor);
        Assert.Equal(0, h.ProtocolMinor);
        Assert.Equal(4096u, h.HeaderSize);
        Assert.Equal(4_151_296u, h.TotalSize);
        Assert.Equal(1280u, h.Width);
        Assert.Equal(720u, h.Height);
        Assert.Equal(0x3231564Eu, h.PixelFormat);
        Assert.Equal(1280u, h.Stride);
        Assert.Equal(1_382_400u, h.FrameSize);
        Assert.Equal(24u, h.FrameRateNumerator);
        Assert.Equal(1u, h.FrameRateDenominator);
        Assert.Equal(1234u, h.WriterProcessId);
        Assert.Equal(1u, h.WriterGeneration);
        Assert.Equal(clock.Frequency, h.QpcFrequency);
        Assert.Equal(0UL, h.LatestSequence);
        Assert.Equal(0, h.WriterHeartbeatQpc); // aucun battement avant la première image
    }

    [Fact]
    public void Sequence_n_is_written_in_slot_n_mod_3_never_the_published_one()
    {
        using var memory = new UnmanagedRingMemory();
        var writer = new FrameRingWriter(memory, new FakeClock(), 1);
        for (byte i = 1; i <= 7; i++)
        {
            ulong published = writer.LatestSequence;
            Span<byte> target = writer.BeginFrame();
            int slot = (int)((published + 1) % 3);
            fixed (byte* p = target)
            {
                Assert.Equal((nint)(memory.Base + FrameRingLayout.FrameOffset(slot)), (nint)p);
            }

            if (published != 0)
            {
                Assert.NotEqual((int)(published % 3), slot);
            }

            ref SmdSlot s = ref *(SmdSlot*)(memory.Base + FrameRingLayout.SlotOffset(slot));
            Assert.Equal(1UL, s.Seqlock & 1); // impair pendant l'écriture
            Frame(i).CopyTo(target);
            ulong n = writer.CommitFrame(ContentKind.Screen);
            Assert.Equal((ulong)i, n);
            Assert.Equal(0UL, s.Seqlock & 1); // pair après publication
            Assert.Equal(n, s.Sequence);
            Assert.Equal((uint)ContentKind.Screen, s.ContentKind);
        }
    }

    [Fact]
    public void Heartbeat_starts_after_first_publish_and_follows_clock()
    {
        using var memory = new UnmanagedRingMemory();
        var clock = new FakeClock();
        var writer = new FrameRingWriter(memory, clock, 1);
        writer.Heartbeat();
        Assert.Equal(0, writer.Header.WriterHeartbeatQpc);
        writer.Publish(Frame(16), ContentKind.Neutral);
        Assert.Equal(clock.NowQpc, writer.Header.WriterHeartbeatQpc);
        clock.AdvanceMs(40);
        writer.Heartbeat();
        Assert.Equal(clock.NowQpc, writer.Header.WriterHeartbeatQpc);
        writer.MarkStopped();
        Assert.Equal(0, writer.Header.WriterHeartbeatQpc);
    }

    [Fact]
    public void Inspector_reads_back_the_latest_frame()
    {
        using var memory = new UnmanagedRingMemory();
        var clock = new FakeClock();
        var writer = new FrameRingWriter(memory, clock, 1);
        var inspector = new FrameRingInspector(memory, clock);
        var buffer = new byte[FrameRingLayout.FrameSize];
        Assert.False(inspector.TryReadLatest(buffer).Success);

        writer.Publish(Frame(50), ContentKind.Screen);
        writer.Publish(Frame(60), ContentKind.Camera);
        FrameReadResult r = inspector.TryReadLatest(buffer);
        Assert.True(r.Success);
        Assert.Equal(2UL, r.Sequence);
        Assert.Equal(ContentKind.Camera, r.Kind);
        Assert.Equal(60, buffer[0]);
        Assert.Equal(128, buffer[^1]);
    }

    [Fact]
    public void Inspector_rejects_slot_being_written()
    {
        using var memory = new UnmanagedRingMemory();
        var clock = new FakeClock();
        var writer = new FrameRingWriter(memory, clock, 1);
        var inspector = new FrameRingInspector(memory, clock);
        writer.Publish(Frame(10), ContentKind.Screen);

        // Écrivain qui a planté au milieu d'une écriture dans la case publiée (cas impossible
        // normalement, simulé ici) : seqlock impair → lecture refusée.
        ref SmdSlot s = ref *(SmdSlot*)(memory.Base + FrameRingLayout.SlotOffset(1));
        s.Seqlock++;
        Assert.False(inspector.TryReadLatest(new byte[FrameRingLayout.FrameSize]).Success);
    }

    [Fact]
    public void Existing_object_is_reopened_with_new_generation()
    {
        using var memory = new UnmanagedRingMemory();
        var clock = new FakeClock();
        var first = new FrameRingWriter(memory, clock, 100);
        first.Publish(Frame(30), ContentKind.Screen);
        first.Publish(Frame(31), ContentKind.Screen);

        // Un filtre lecteur garde l'objet ouvert ; l'application redémarre.
        ref SmdReaderSlot reader = ref *(SmdReaderSlot*)(memory.Base + FrameRingLayout.ReaderOffset(0));
        reader.ProcessId = 999;
        reader.LastReadQpc = clock.NowQpc;

        var reopened = new FrameRingWriter(new BorrowedMemory(memory), clock, 200);
        Assert.Equal(2u, reopened.Generation);
        Assert.Equal(200u, reopened.Header.WriterProcessId);
        Assert.Equal(0UL, reopened.LatestSequence);
        Assert.Equal(0, reopened.Header.WriterHeartbeatQpc);
        for (int k = 0; k < 3; k++)
        {
            Assert.Equal(0UL, ((SmdSlot*)(memory.Base + FrameRingLayout.SlotOffset(k)))->Seqlock);
        }

        Assert.Equal(999u, reader.ProcessId); // la table des lecteurs est conservée
        Assert.Equal(1UL, reopened.Publish(Frame(40), ContentKind.Neutral));
        Assert.NotEqual(0, reopened.Header.WriterHeartbeatQpc);
    }

    [Fact]
    public void Readers_expire_after_two_seconds()
    {
        using var memory = new UnmanagedRingMemory();
        var clock = new FakeClock();
        _ = new FrameRingWriter(memory, clock, 1);
        var inspector = new FrameRingInspector(memory, clock);
        ref SmdReaderSlot reader = ref *(SmdReaderSlot*)(memory.Base + FrameRingLayout.ReaderOffset(3));
        reader.ProcessId = 42;
        reader.InstanceId = 7;
        reader.LastReadQpc = clock.NowQpc;
        reader.Status = (uint)ReaderStatus.IncompatibleVersion;

        Assert.Equal(1, inspector.ActiveReaderCount());
        RingSnapshot snapshot = inspector.Snapshot();
        Assert.Equal(ReaderStatus.IncompatibleVersion, snapshot.Readers.Single().Status);

        clock.AdvanceMs(2001);
        Assert.Equal(0, inspector.ActiveReaderCount());

        ((SmdHeader*)memory.Base)->ReaderOverflow = 1;
        Assert.Null(inspector.ActiveReaderCount());
    }

    // L'écrivain efface readerOverflow ; un filtre sans case le remet à 1 à chaque essai.
    [Fact]
    public void Reader_overflow_is_taken_and_cleared_by_the_writer()
    {
        using var memory = new UnmanagedRingMemory();
        var clock = new FakeClock();
        var writer = new FrameRingWriter(memory, clock, 1);
        var inspector = new FrameRingInspector(memory, clock);

        Assert.False(writer.TakeReaderOverflow());
        ((SmdHeader*)memory.Base)->ReaderOverflow = 1;
        Assert.True(writer.TakeReaderOverflow());
        Assert.Equal(0, inspector.ActiveReaderCount());
        Assert.False(writer.TakeReaderOverflow());
    }

    [Fact]
    public void Wrong_size_frame_is_rejected()
    {
        using var memory = new UnmanagedRingMemory();
        var writer = new FrameRingWriter(memory, new FakeClock(), 1);
        Assert.Throws<ArgumentException>(() => writer.Publish(new byte[10], ContentKind.Neutral));
    }

    [Fact]
    public void Shared_object_is_created_with_explicit_descriptor()
    {
        string name = $@"Local\ShareMyDesktop.Test.{Guid.NewGuid():N}";
        using SharedRingMemory first = SharedRingMemory.CreateOrOpen(name);
        Assert.False(first.Existed);
        using SharedRingMemory second = SharedRingMemory.CreateOrOpen(name);
        Assert.True(second.Existed);
        first.Base[100] = 0xAB;
        Assert.Equal(0xAB, second.Base[100]);
        Assert.StartsWith("D:P(A;;GA;;;S-1-", SharedRingMemory.BuildSddl(), StringComparison.Ordinal);
        Assert.EndsWith("(A;;GA;;;SY)", SharedRingMemory.BuildSddl(), StringComparison.Ordinal);
    }

    // Vue « déjà existante » de la même mémoire, sans la libérer à la destruction.
    private sealed class BorrowedMemory(IRingMemory inner) : IRingMemory
    {
        public byte* Base => inner.Base;

        public long Size => inner.Size;

        public bool Existed => true;

        public void Dispose()
        {
        }
    }

    [Fact]
    public void Layout_structs_have_contract_sizes()
    {
        Assert.Equal(128, Marshal.SizeOf<SmdHeader>());
        Assert.Equal(64, Marshal.SizeOf<SmdSlot>());
        Assert.Equal(64, Marshal.SizeOf<SmdReaderSlot>());
    }
}
