using System.Diagnostics;
using System.Globalization;
using ShareMyDesktop.Core;
using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.State;

// Usage :
//   TestPatternWriter                     mire animée (barres de couleur, compteur, heure) à 24 i/s
//   TestPatternWriter --screen <n>        capture du moniteur n par le vrai pipeline, avec mesures
//   --seconds <s>                         durée (par défaut : jusqu'à Ctrl+C)
int? screen = null;
double seconds = double.PositiveInfinity;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--screen" && i + 1 < args.Length)
    {
        screen = int.Parse(args[++i], CultureInfo.InvariantCulture);
    }
    else if (args[i] == "--seconds" && i + 1 < args.Length)
    {
        seconds = double.Parse(args[++i], CultureInfo.InvariantCulture);
    }
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};
if (!double.IsInfinity(seconds))
{
    cts.CancelAfter(TimeSpan.FromSeconds(seconds));
}

var log = new FileLog(AppPaths.Logs, "testpattern", LogLevel.Debug);
FileLog.Shared = log;
return screen is { } n ? RunScreen(n, log, cts.Token) : RunPattern(log, cts.Token);

static int RunPattern(FileLog log, CancellationToken token)
{
    using SharedRingMemory memory = SharedRingMemory.CreateOrOpen();
    var writer = new FrameRingWriter(memory, QpcClock.Instance, (uint)Environment.ProcessId);
    var inspector = new FrameRingInspector(memory, QpcClock.Instance);
    Console.WriteLine($"Ring {FrameRingLayout.SharedName} open (existed={memory.Existed}, generation={writer.Generation}). Ctrl+C to stop.");
    var bgra = new byte[FrameRingLayout.Width * FrameRingLayout.Height * 4];
    var start = Stopwatch.StartNew();
    long frame = 0;
    while (!token.IsCancellationRequested)
    {
        DrawPattern(bgra, frame);
        Nv12Converter.Convert(bgra, FrameRingLayout.Width * 4, FrameRingLayout.Width, FrameRingLayout.Height, writer.BeginFrame());
        writer.CommitFrame(ContentKind.Image);
        if (frame % 24 == 0)
        {
            RingSnapshot s = inspector.Snapshot();
            Console.WriteLine($"frame {frame,6}  readers={(s.ReaderOverflow ? "?" : s.ActiveReaderCount.ToString(CultureInfo.InvariantCulture))}  {string.Join(' ', s.Readers.Where(r => r.IsActive).Select(r => $"pid{r.ProcessId}:{r.Status}"))}");
        }

        frame++;
        long due = (long)(frame * 1000.0 / 24);
        int wait = (int)(due - start.ElapsedMilliseconds);
        if (wait > 0)
        {
            Thread.Sleep(wait);
        }
    }

    writer.MarkStopped();
    Console.WriteLine("Stopped: the filter falls back to its neutral frame within 500 ms.");
    return 0;
}

// Barres de couleur verticales, bande qui défile et compteur binaire (sans police).
static void DrawPattern(byte[] bgra, long frame)
{
    const int w = FrameRingLayout.Width;
    const int h = FrameRingLayout.Height;
    (byte R, byte G, byte B)[] bars = [(235, 235, 235), (235, 235, 16), (16, 235, 235), (16, 235, 16), (235, 16, 235), (235, 16, 16), (16, 16, 235), (16, 16, 16)];
    int band = (int)(frame * 8 % w);
    for (int y = 0; y < h; y++)
    {
        for (int x = 0; x < w; x++)
        {
            (byte r, byte g, byte b) = bars[x * bars.Length / w];
            if (y > h * 3 / 4)
            {
                bool bit = ((frame >> (x * 16 / w)) & 1) != 0;
                (r, g, b) = bit ? ((byte)255, (byte)255, (byte)255) : ((byte)0, (byte)0, (byte)0);
            }
            else if (Math.Abs(x - band) < 12)
            {
                (r, g, b) = (255, 128, 0);
            }

            int o = ((y * w) + x) * 4;
            bgra[o] = b;
            bgra[o + 1] = g;
            bgra[o + 2] = r;
            bgra[o + 3] = 255;
        }
    }
}

static int RunScreen(int index, FileLog log, CancellationToken token)
{
    MonitorInfo? monitor = MonitorEnumerator.GetMonitors().FirstOrDefault(m => m.Index == index);
    if (monitor is null)
    {
        Console.Error.WriteLine($"Monitor {index} not found.");
        return 2;
    }

    using SharedRingMemory memory = SharedRingMemory.CreateOrOpen();
    using var broadcaster = new Broadcaster(memory, StaticFrames.LoadEmbedded(), log);
    broadcaster.Start(watchSystem: false);
    broadcaster.SelectScreen(monitor);
    Console.WriteLine($"Capturing {monitor.Label}. Ctrl+C to stop.");
    var nv12 = new byte[FrameRingLayout.FrameSize];
    while (!token.WaitHandle.WaitOne(1000))
    {
        BroadcastStatus s = broadcaster.GetStatus();
        FrameReadResult r = broadcaster.Inspector.TryReadLatest(nv12);
        Console.WriteLine($"state={s.State} fps={s.Pipeline.ActualFps:F1} produce={s.Pipeline.AverageProduceMs:F2}ms lastKind={r.Kind} seq={r.Sequence} readers={s.ActiveReaders?.ToString(CultureInfo.InvariantCulture) ?? "?"} luma0={nv12[FrameRingLayout.LumaSize / 2 + 640]}");
    }

    broadcaster.StopNow(Stopwatch.GetTimestamp());
    Thread.Sleep(100);
    FrameReadResult last = broadcaster.Inspector.TryReadLatest(nv12);
    Console.WriteLine($"After stop: kind={last.Kind}");
    return 0;
}
