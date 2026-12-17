using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Diagnostics;

// Contenu à exporter, rassemblé par l'appelant (l'application) au moment de l'export.
public sealed record DiagnosticInput(
    string? CurrentState,
    string? LastError,
    RingSnapshot? Ring,
    FilterRegistration? Filter,
    IReadOnlyList<string> DirectShowCameras,
    IReadOnlyList<string> Webcams,
    IReadOnlyList<MonitorInfo> Monitors,
    string? SettingsPath,
    IReadOnlyList<string> LogDirectories);

// Export du diagnostic : une archive ZIP unique, caviardée (noms de machine et d'utilisateur
// remplacés par <machine> et <user>, chemin de l'image choisie réduit à son nom de fichier).
// Aucune image, rien n'est envoyé sur le réseau.
public static partial class DiagnosticExporter
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".bin", ".webp", ".heic"];

    public static string Export(DiagnosticInput input, string outputDirectory, DateTime? now = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        Directory.CreateDirectory(outputDirectory);
        DateTime stamp = now ?? DateTime.Now;
        string path = Path.Combine(outputDirectory, $"ShareMyDesktop-diagnostic-{stamp:yyyyMMdd-HHmmss}.zip");

        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            AddText(zip, "summary.txt", BuildSummary(input, stamp));
            if (input.SettingsPath is { } settings && File.Exists(settings))
            {
                AddText(zip, "settings.json", RedactSettings(ReadShared(settings)));
            }

            foreach (string directory in input.LogDirectories.Where(Directory.Exists))
            {
                foreach (string log in Directory.EnumerateFiles(directory, "*.log*"))
                {
                    if (IsImage(log))
                    {
                        continue;
                    }

                    AddText(zip, "logs/" + Path.GetFileName(log), Redact(ReadShared(log)));
                }
            }
        }

        return path;
    }

    public static string BuildSummary(DiagnosticInput input, DateTime stamp)
    {
        ArgumentNullException.ThrowIfNull(input);
        var sb = new StringBuilder();
        string appVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "?";
        sb.AppendLine(CultureInfo.InvariantCulture, $"ShareMyDesktop diagnostic - {stamp:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Application version: {appVersion}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Protocol (application): {FrameRingLayout.ProtocolMajor}.{FrameRingLayout.ProtocolMinor}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Windows: {Environment.OSVersion.VersionString} (build {Environment.OSVersion.Version.Build})");
        sb.AppendLine(CultureInfo.InvariantCulture, $"64-bit OS: {Environment.Is64BitOperatingSystem}");
        sb.AppendLine();

        sb.AppendLine(CultureInfo.InvariantCulture, $"State: {input.CurrentState ?? "?"}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Last error: {input.LastError ?? "none"}");
        sb.AppendLine();

        sb.AppendLine("Camera filter registration:");
        if (input.Filter is { } f)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"  CLSID registered: {f.ClsidRegistered}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  DLL: {Redact(f.DllPath ?? "-")} (exists: {f.DllExists}, version: {f.DllVersion ?? "-"})");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  In video input category: {f.InVideoCategory}");
        }
        else
        {
            sb.AppendLine("  unknown");
        }

        sb.AppendLine();
        sb.AppendLine("DirectShow cameras (ICreateDevEnum):");
        foreach (string name in input.DirectShowCameras)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"  - {name}");
        }

        sb.AppendLine("Webcams (Windows):");
        foreach (string name in input.Webcams)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"  - {name}");
        }

        sb.AppendLine();
        sb.AppendLine("Monitors:");
        foreach (MonitorInfo m in input.Monitors)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"  - {m.Index}: {m.DeviceName} {m.Width}x{m.Height} at ({m.Left},{m.Top}){(m.IsPrimary ? " primary" : string.Empty)}");
        }

        sb.AppendLine();
        sb.AppendLine("Shared memory:");
        if (input.Ring is { } r)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"  magic=0x{r.Magic:X8} protocol={r.ProtocolMajor}.{r.ProtocolMinor} writerPid={r.WriterProcessId} generation={r.WriterGeneration}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  heartbeat age={FormatMs(r.MsSinceHeartbeat)} latestSequence={r.LatestSequence} readerOverflow={r.ReaderOverflow}");
            sb.AppendLine(CultureInfo.InvariantCulture, $"  readers ({r.ActiveReaderCount} active):");
            foreach (ReaderInfo reader in r.Readers)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"    [{reader.Index}] pid={reader.ProcessId} instance={reader.InstanceId} lastRead={FormatMs(reader.MsSinceLastRead)} filterProtocol={reader.ProtocolMajor}.{reader.ProtocolMinor} filterVersion=0x{reader.FilterVersion:X8} status={reader.Status}");
            }
        }
        else
        {
            sb.AppendLine("  not open");
        }

        return Redact(sb.ToString());
    }

    // Remplace les noms de machine et d'utilisateur.
    public static string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string result = text;
        string user = Environment.UserName;
        string machine = Environment.MachineName;
        if (!string.IsNullOrEmpty(machine))
        {
            result = Regex.Replace(result, Regex.Escape(machine), "<machine>", RegexOptions.IgnoreCase);
        }

        if (!string.IsNullOrEmpty(user))
        {
            result = Regex.Replace(result, Regex.Escape(user), "<user>", RegexOptions.IgnoreCase);
        }

        return result;
    }

    // Le chemin de l'image choisie est réduit à son nom de fichier.
    public static string RedactSettings(string json)
    {
        string reduced = ChosenImagePathRegex().Replace(json, m =>
        {
            string raw = Regex.Unescape(m.Groups["path"].Value);
            return $"{m.Groups["prefix"].Value}\"{Path.GetFileName(raw)}\"";
        });
        return Redact(reduced);
    }

    private static bool IsImage(string path) =>
        ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    // Lecture tolérante d'un fichier encore ouvert par son écrivain.
    private static string ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void AddText(ZipArchive zip, string name, string content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static string FormatMs(double ms) =>
        double.IsInfinity(ms) ? "never" : string.Create(CultureInfo.InvariantCulture, $"{ms:F0} ms");

    [GeneratedRegex("(?<prefix>\"chosenImagePath\"\\s*:\\s*)\"(?<path>(?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex ChosenImagePathRegex();
}
