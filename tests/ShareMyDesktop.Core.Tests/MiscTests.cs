using System.IO.Compression;
using ShareMyDesktop.Core.Diagnostics;
using ShareMyDesktop.Core.Logging;
using ShareMyDesktop.Core.Pipeline;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.Settings;
using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.Core.Tests;

public class ReadersLostDetectorTests
{
    [Fact]
    public void Fires_after_5s_without_reader_once_a_reader_was_seen()
    {
        var clock = new FakeClock();
        var d = new ReadersLostDetector(clock);
        Assert.False(d.Update(true, 1));
        Assert.False(d.Update(true, 0));
        clock.AdvanceMs(4900);
        Assert.False(d.Update(true, 0));
        clock.AdvanceMs(200);
        Assert.True(d.Update(true, 0));
    }

    [Fact]
    public void Never_fires_before_a_reader_was_seen()
    {
        var clock = new FakeClock();
        var d = new ReadersLostDetector(clock);
        for (int i = 0; i < 20; i++)
        {
            clock.AdvanceMs(1000);
            Assert.False(d.Update(true, 0));
        }
    }

    [Fact]
    public void Reader_coming_back_resets_the_delay()
    {
        var clock = new FakeClock();
        var d = new ReadersLostDetector(clock);
        d.Update(true, 2);
        d.Update(true, 0);
        clock.AdvanceMs(4000);
        Assert.False(d.Update(true, 1)); // Teams rouvre la caméra
        Assert.False(d.Update(true, 0));
        clock.AdvanceMs(4000);
        Assert.False(d.Update(true, 0));
    }

    [Fact]
    public void Never_fires_with_reader_overflow()
    {
        var clock = new FakeClock();
        var d = new ReadersLostDetector(clock);
        d.Update(true, 1);
        for (int i = 0; i < 10; i++)
        {
            clock.AdvanceMs(1000);
            Assert.False(d.Update(true, null));
        }
    }
}

public class SessionWatcherTests
{
    [Theory]
    [InlineData(0x02B1, 0x7, typeof(BroadcastEvent.SessionLocked))]
    [InlineData(0x02B1, 0x8, typeof(BroadcastEvent.SessionUnlocked))]
    [InlineData(0x02B1, 0x2, typeof(BroadcastEvent.SessionLocked))]
    [InlineData(0x02B1, 0x3, typeof(BroadcastEvent.SessionLocked))]
    [InlineData(0x0218, 0x4, typeof(BroadcastEvent.Suspended))]
    [InlineData(0x0218, 0x12, typeof(BroadcastEvent.Resumed))]
    public void Translates_system_messages(int message, int wParam, Type expected)
    {
        BroadcastEvent? evt = SessionWatcher.Translate((uint)message, wParam);
        Assert.NotNull(evt);
        Assert.IsType(expected, evt);
    }

    [Fact]
    public void Ignores_other_messages()
    {
        Assert.Null(SessionWatcher.Translate(0x02B1, 0x5));
        Assert.Null(SessionWatcher.Translate(0x0001, 0));
    }

    [Fact]
    public void Secure_desktop_probe_runs() => _ = SecureDesktopProbe.IsSecureDesktopActive();
}

public class StaticFramesTests
{
    [Fact]
    public void Embedded_neutral_is_byte_identical_to_asset_used_by_filter()
    {
        byte[] embedded = StaticFrames.LoadResource(StaticFrames.NeutralResource);
        Assert.Equal(File.ReadAllBytes(TestPaths.Asset("neutral_nv12.bin")), embedded);
    }

    [Fact]
    public void Each_state_gets_the_frame_of_its_table_column()
    {
        StaticFrames frames = StaticFrames.LoadEmbedded();
        Assert.Same(frames.Neutral, frames.For(new BroadcastState(BroadcastMode.Unavailable, Reason: UnavailableReason.MonitorLost).PublishedContent));
        Assert.Same(frames.Neutral, frames.For(new BroadcastState(BroadcastMode.Unavailable, Reason: UnavailableReason.SessionLocked).PublishedContent));
        Assert.Same(frames.Unavailable, frames.For(new BroadcastState(BroadcastMode.Unavailable, Reason: UnavailableReason.CaptureStalled).PublishedContent));
        Assert.Same(frames.Unavailable, frames.For(new BroadcastState(BroadcastMode.Unavailable, Reason: UnavailableReason.CameraBusy).PublishedContent));
        Assert.Same(frames.Neutral, frames.For(BroadcastState.Initial.PublishedContent));
        Assert.NotEqual(frames.Neutral, frames.Unavailable);
    }
}

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smd-settings-" + Guid.NewGuid().ToString("N"));
    private readonly FileLog _log;

    public SettingsStoreTests()
    {
        _log = new FileLog(_dir, "test", LogLevel.Debug);
    }

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    [Fact]
    public void Missing_file_gives_defaults() =>
        Assert.Equal(new AppSettings(), new SettingsStore(SettingsPath, _log).Load());

    [Fact]
    public void Round_trip_and_atomic_write()
    {
        var store = new SettingsStore(SettingsPath, _log);
        var settings = new AppSettings { Hotkey = "Ctrl+Alt+F9", ChosenImagePath = @"C:\x.png", TrayPinTipShown = true };
        store.Save(settings);
        Assert.False(File.Exists(SettingsPath + ".tmp"));
        Assert.Equal(settings, store.Load());
        Assert.Contains("\"hotkey\"", File.ReadAllText(SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Corrupted_file_gives_defaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ not json");
        Assert.Equal(new AppSettings(), new SettingsStore(SettingsPath, _log).Load());
    }

    [Fact]
    public void Unknown_version_gives_defaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ \"version\": 99, \"hotkey\": \"Ctrl+Q\" }");
        Assert.Equal(new AppSettings(), new SettingsStore(SettingsPath, _log).Load());
    }

    [Fact]
    public void Missing_monitor_is_forgotten()
    {
        var s = new AppSettings { LastMonitorDeviceName = @"\\.\DISPLAY9" };
        Assert.Null(SettingsStore.ForgetMissingMonitor(s, [@"\\.\DISPLAY1"]).LastMonitorDeviceName);
        Assert.NotNull(SettingsStore.ForgetMissingMonitor(s, [@"\\.\DISPLAY9"]).LastMonitorDeviceName);
    }

    [Theory]
    [InlineData("Ctrl+Alt+Shift+S", true)]
    [InlineData("Ctrl+F12", true)]
    [InlineData("S", false)]
    [InlineData("Ctrl+Alt", false)]
    [InlineData("Ctrl+Banana", false)]
    public void Hotkey_parsing(string text, bool valid) => Assert.Equal(valid, Hotkey.TryParse(text, out _));

    public void Dispose()
    {
        _log.Dispose();
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}

public sealed class DiagnosticExporterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "smd-diag-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Archive_has_expected_entries_no_images_and_is_redacted()
    {
        string logs = Path.Combine(_dir, "logs");
        Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(logs, "app.log"), $"user {Environment.UserName} on {Environment.MachineName}");
        File.WriteAllText(Path.Combine(logs, "camera-teams-12.log"), "filter loaded");
        File.WriteAllBytes(Path.Combine(logs, "shot.png.log.png"), [1, 2, 3]);
        string settings = Path.Combine(_dir, "settings.json");
        File.WriteAllText(settings, "{ \"chosenImagePath\": \"C:\\\\Users\\\\someone\\\\Secret\\\\photo.png\" }");

        var input = new DiagnosticInput(
            "Neutral", null, null, new FilterRegistration(true, @"C:\Program Files\ShareMyDesktop\camera\x.dll", false, null, true),
            ["OBS Virtual Camera"], ["Integrated Camera"],
            [new MonitorInfo(1, @"\\.\DISPLAY1", 1, 0, 0, 1920, 1080, true)],
            settings, [logs]);

        string zipPath = DiagnosticExporter.Export(input, Path.Combine(_dir, "out"), new DateTime(2026, 12, 17, 10, 11, 12));
        Assert.EndsWith("ShareMyDesktop-diagnostic-20261217-101112.zip", zipPath, StringComparison.Ordinal);

        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        string[] names = zip.Entries.Select(e => e.FullName).ToArray();
        Assert.Contains("summary.txt", names);
        Assert.Contains("settings.json", names);
        Assert.Contains("logs/app.log", names);
        Assert.Contains("logs/camera-teams-12.log", names);
        Assert.DoesNotContain(names, n => n.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

        string settingsText = Read(zip, "settings.json");
        Assert.Contains("\"photo.png\"", settingsText, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret", settingsText, StringComparison.Ordinal);

        string app = Read(zip, "logs/app.log");
        Assert.Contains("<user>", app, StringComparison.Ordinal);
        Assert.Contains("<machine>", app, StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.MachineName, app, StringComparison.OrdinalIgnoreCase);

        string summary = Read(zip, "summary.txt");
        Assert.Contains("DISPLAY1", summary, StringComparison.Ordinal);
        Assert.Contains("OBS Virtual Camera", summary, StringComparison.Ordinal);
    }

    private static string Read(ZipArchive zip, string name)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}

// Énumération DirectShow réelle : ne dépend pas des caméras présentes sur le poste.
public sealed class DirectShowDeviceListerTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public void Enumeration_never_throws_and_every_camera_has_a_name()
    {
        IReadOnlyList<DirectShowCamera> cameras = DirectShowDeviceLister.GetCameras();
        foreach (DirectShowCamera camera in cameras)
        {
            output.WriteLine(camera.ToString());
            Assert.False(string.IsNullOrWhiteSpace(camera.Name));
        }
    }

    [Fact]
    public void Hardware_and_ShareMyDesktop_are_recognized()
    {
        var webcam = new DirectShowCamera("Webcam", @"\\?\usb#vid_045e", null);
        var ours = new DirectShowCamera("ShareMyDesktop", null, FilterRegistrationProbe.FilterClsid.ToLowerInvariant());
        Assert.True(webcam.IsHardware);
        Assert.False(webcam.IsShareMyDesktop);
        Assert.False(ours.IsHardware);
        Assert.True(ours.IsShareMyDesktop);
    }
}
