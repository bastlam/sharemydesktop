using System.Diagnostics;

namespace ShareMyDesktop.Core.Protocol;

// Horloge QPC : même compteur que QueryPerformanceCounter côté filtre C++.
public interface IClock
{
    long NowQpc { get; }

    long Frequency { get; }
}

public static class ClockExtensions
{
    // Durée écoulée en millisecondes entre deux instants QPC.
    public static double ElapsedMs(this IClock clock, long fromQpc, long toQpc) =>
        (toQpc - fromQpc) * 1000.0 / clock.Frequency;

    public static double MsSince(this IClock clock, long fromQpc) =>
        clock.ElapsedMs(fromQpc, clock.NowQpc);

    public static long MsToTicks(this IClock clock, double ms) =>
        (long)(ms * clock.Frequency / 1000.0);
}

// Implémentation réelle : Stopwatch.GetTimestamp() est QueryPerformanceCounter sous Windows.
public sealed class QpcClock : IClock
{
    public static readonly QpcClock Instance = new();

    public long NowQpc => Stopwatch.GetTimestamp();

    public long Frequency => Stopwatch.Frequency;
}
