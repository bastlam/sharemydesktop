using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.Core.Tests;

// Pipeline avec source, horloge et anneau factices (aucun GPU).
public sealed class FramePipelineTests : IDisposable
{
    private readonly UnmanagedRingMemory _memory = new();
    private readonly FakeClock _clock = new();
    private readonly FrameRingWriter _writer;
    private readonly FrameRingInspector _inspector;
    private readonly BroadcastController _controller = new();
    private readonly StaticFrames _frames;
    private readonly List<BroadcastEvent> _posted = [];
    private readonly FramePipeline _pipeline;
    private readonly byte[] _buffer = new byte[FrameRingLayout.FrameSize];
    private readonly MonitorInfo _monitor = new(1, @"\\.\DISPLAY1", 1, 0, 0, 1920, 1080, true);
    private (int X, int Y)? _cursor = (100, 100);

    public FramePipelineTests()
    {
        _writer = new FrameRingWriter(_memory, _clock, 1);
        _inspector = new FrameRingInspector(_memory, _clock);
        var neutral = new byte[FrameRingLayout.FrameSize];
        neutral.AsSpan().Fill(16);
        var unavailable = new byte[FrameRingLayout.FrameSize];
        unavailable.AsSpan().Fill(80);
        _frames = new StaticFrames(neutral, unavailable);
        var log = new FileLog(Path.Combine(Path.GetTempPath(), "smd-tests"), "pipeline", LogLevel.Error);
        _pipeline = new FramePipeline(_writer, _controller, _frames, _clock, log, _posted.Add)
        {
            CursorProvider = () => _cursor,
        };
    }

    private FrameReadResult Read() => _inspector.TryReadLatest(_buffer);

    private FakeFrameSource StartScreen()
    {
        _controller.Handle(new BroadcastEvent.SelectScreen(_monitor.DeviceName));
        var source = new FakeFrameSource(_controller.State.SourceGeneration, _clock);
        _pipeline.ActiveSource = source;
        _pipeline.CapturedMonitor = _monitor;
        return source;
    }

    [Fact]
    public void Without_source_publishes_static_frame_of_state()
    {
        _pipeline.Tick();
        Assert.Equal(ContentKind.Neutral, Read().Kind);
        Assert.Equal(16, _buffer[0]);

        _controller.Handle(new BroadcastEvent.SelectCamera());
        _controller.Handle(new BroadcastEvent.SourceFailed(_controller.State.SourceGeneration, UnavailableReason.CameraBusy));
        _pipeline.Tick();
        Assert.Equal(ContentKind.Unavailable, Read().Kind);
        Assert.Equal(80, _buffer[0]);
    }

    [Fact]
    public void Screen_starting_publishes_neutral_until_first_frame()
    {
        FakeFrameSource source = StartScreen();
        _pipeline.Tick();
        Assert.Equal(ContentKind.Neutral, Read().Kind);

        source.DeliverFrame();
        _controller.Handle(new BroadcastEvent.SourceStarted(source.Generation));
        _pipeline.Tick();
        FrameReadResult r = Read();
        Assert.Equal(ContentKind.Screen, r.Kind);
        Assert.Equal(200, _buffer[0]);
    }

    [Fact]
    public void Last_converted_frame_is_republished_without_new_texture()
    {
        FakeFrameSource source = StartScreen();
        source.DeliverFrame();
        _controller.Handle(new BroadcastEvent.SourceStarted(source.Generation));
        _pipeline.Tick();
        ulong first = Read().Sequence;

        source.Luma = 99; // ne doit pas apparaître : aucune nouvelle image livrée
        _pipeline.Tick();
        FrameReadResult r = Read();
        Assert.True(r.Sequence > first);
        Assert.Equal(ContentKind.Screen, r.Kind);
        Assert.Equal(200, _buffer[0]);
    }

    [Fact]
    public void No_screen_frame_after_stop_even_if_source_delivers()
    {
        FakeFrameSource source = StartScreen();
        source.DeliverFrame();
        _controller.Handle(new BroadcastEvent.SourceStarted(source.Generation));
        _pipeline.Tick();

        lock (_writer.SyncRoot)
        {
            _controller.Handle(new BroadcastEvent.Stop());
            _pipeline.PublishStaticNow(ContentKind.Neutral);
        }

        // La source n'est pas encore arrêtée et livre encore des images.
        source.DeliverFrame();
        for (int i = 0; i < 5; i++)
        {
            _pipeline.Tick();
            Assert.Equal(ContentKind.Neutral, Read().Kind);
            Assert.Equal(16, _buffer[0]);
        }
    }

    [Fact]
    public void Unavailable_never_republishes_old_screen_frame()
    {
        FakeFrameSource source = StartScreen();
        source.DeliverFrame();
        _controller.Handle(new BroadcastEvent.SourceStarted(source.Generation));
        _pipeline.Tick();
        _controller.Handle(new BroadcastEvent.SourceStalled(source.Generation));
        _pipeline.Tick();
        Assert.Equal(ContentKind.Unavailable, Read().Kind);
        Assert.Equal(80, _buffer[0]);
    }

    [Fact]
    public void Stall_is_reported_when_cursor_moves_without_frame_for_one_second()
    {
        FakeFrameSource source = StartScreen();
        source.DeliverFrame();
        _controller.Handle(new BroadcastEvent.SourceStarted(source.Generation));
        _pipeline.Tick();

        _clock.AdvanceMs(100);
        _cursor = (300, 300); // mouvement sur le moniteur capturé, aucune image ensuite
        _pipeline.Tick();
        _clock.AdvanceMs(900);
        _pipeline.Tick();
        Assert.Empty(_posted.OfType<BroadcastEvent.SourceStalled>());

        _clock.AdvanceMs(150);
        _pipeline.Tick();
        BroadcastEvent.SourceStalled stalled = Assert.Single(_posted.OfType<BroadcastEvent.SourceStalled>());
        Assert.Equal(source.Generation, stalled.Generation);
    }

    [Fact]
    public void Still_screen_without_cursor_movement_is_not_a_stall()
    {
        FakeFrameSource source = StartScreen();
        source.DeliverFrame();
        _controller.Handle(new BroadcastEvent.SourceStarted(source.Generation));
        for (int i = 0; i < 100; i++)
        {
            _clock.AdvanceMs(100);
            _pipeline.Tick();
        }

        Assert.Empty(_posted);
    }

    [Fact]
    public void Cursor_moving_with_frames_is_not_a_stall()
    {
        FakeFrameSource source = StartScreen();
        source.DeliverFrame();
        _controller.Handle(new BroadcastEvent.SourceStarted(source.Generation));
        for (int i = 0; i < 50; i++)
        {
            _clock.AdvanceMs(100);
            _cursor = (100 + i, 100);
            _pipeline.Tick();
            _clock.AdvanceMs(10);
            source.DeliverFrame();
        }

        Assert.Empty(_posted);
    }

    [Fact]
    public void Cursor_moving_on_another_monitor_is_ignored()
    {
        FakeFrameSource source = StartScreen();
        source.DeliverFrame();
        _controller.Handle(new BroadcastEvent.SourceStarted(source.Generation));
        _pipeline.Tick();
        _cursor = (2500, 300); // hors du moniteur 1920×1080
        _pipeline.Tick();
        _clock.AdvanceMs(2000);
        _pipeline.Tick();
        Assert.Empty(_posted);
    }

    [Fact]
    public void Image_state_publishes_cached_image()
    {
        var image = new byte[FrameRingLayout.FrameSize];
        image.AsSpan().Fill(150);
        _pipeline.ImageFrame = image;
        _controller.Handle(new BroadcastEvent.SelectImage("a.png"));
        _pipeline.Tick();
        Assert.Equal(ContentKind.Image, Read().Kind);
        Assert.Equal(150, _buffer[0]);
    }

    public void Dispose()
    {
        _pipeline.Dispose();
        _memory.Dispose();
    }
}
