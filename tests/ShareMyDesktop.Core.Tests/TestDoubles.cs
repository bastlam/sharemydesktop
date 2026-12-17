using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.Sources;
using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.Core.Tests;

// Horloge factice : 10 MHz, avancée à la main.
public sealed class FakeClock : IClock
{
    public long NowQpc { get; set; } = 1_000_000_000;

    public long Frequency => 10_000_000;

    public void AdvanceMs(double ms) => NowQpc += (long)(ms * Frequency / 1000);
}

// Source factice : livre une image unie dont la luminance identifie le numéro d'image.
public sealed class FakeFrameSource(int generation, IClock clock) : IFrameSource
{
    private long _frameNumber;

    public int Generation { get; } = generation;

    public long LastFrameQpc { get; private set; }

    public byte Luma { get; set; } = 200;

    public bool Disposed { get; private set; }

    public event Action<IFrameSource>? Started;

    public event Action<IFrameSource, UnavailableReason>? Failed;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // Simule l'arrivée d'une image de Windows.
    public void DeliverFrame()
    {
        _frameNumber++;
        LastFrameQpc = clock.NowQpc;
        if (_frameNumber == 1)
        {
            Started?.Invoke(this);
        }
    }

    public void Fail(UnavailableReason reason) => Failed?.Invoke(this, reason);

    public bool TryProduce(ref long lastFrameNumber, Span<byte> nv12Destination)
    {
        if (_frameNumber == lastFrameNumber)
        {
            return false;
        }

        nv12Destination[..FrameRingLayout.LumaSize].Fill(Luma);
        nv12Destination[FrameRingLayout.LumaSize..].Fill(128);
        lastFrameNumber = _frameNumber;
        return true;
    }

    public void Dispose() => Disposed = true;
}

public static class TestPaths
{
    public static string Asset(string name) => Path.Combine(AppContext.BaseDirectory, "assets", name);
}
