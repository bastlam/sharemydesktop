using System.Globalization;
using System.Text;

namespace ShareMyDesktop.Core.Logging;

public enum LogLevel
{
    Debug,
    Information,
    Warning,
    Error,
}

// Journal de l'application : fichiers dans %LOCALAPPDATA%\ShareMyDesktop\logs\,
// 5 Mo par fichier, 5 fichiers gardés. Messages en anglais, une ligne par événement.
// N'échoue jamais : une erreur d'écriture désactive le journal sans exception.
public sealed class FileLog : IDisposable
{
    public const long MaxFileBytes = 5 * 1024 * 1024;
    public const int KeptFiles = 5;

    private readonly object _gate = new();
    private readonly string _directory;
    private readonly string _baseName;
    private StreamWriter? _writer;
    private bool _disabled;

    public FileLog(string directory, string baseName = "app", LogLevel minimumLevel = LogLevel.Information)
    {
        _directory = directory;
        _baseName = baseName;
        MinimumLevel = minimumLevel;
    }

    // Journal partagé par toute l'application ; un journal muet tant qu'il n'est pas configuré.
    public static FileLog Shared { get; set; } = new(Path.Combine(Path.GetTempPath(), "ShareMyDesktop"), "app", LogLevel.Error);

    public LogLevel MinimumLevel { get; set; }

    public string Directory => _directory;

    public string CurrentPath => Path.Combine(_directory, _baseName + ".log");

    public static string DefaultDirectory => Path.Combine(AppPaths.Root, "logs");

    public void Debug(string message) => Write(LogLevel.Debug, message);

    public void Info(string message) => Write(LogLevel.Information, message);

    public void Warn(string message) => Write(LogLevel.Warning, message);

    public void Error(string message, Exception? exception = null) =>
        Write(LogLevel.Error, exception is null ? message : $"{message}: {exception.GetType().Name}: {exception.Message}");

    public void Write(LogLevel level, string message)
    {
        if (level < MinimumLevel || _disabled)
        {
            return;
        }

        // Heure locale et compteur QPC : les délais (200 ms, 500 ms, 1 s) se mesurent dans le journal.
        string line = string.Create(
            CultureInfo.InvariantCulture,
            $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} qpc={System.Diagnostics.Stopwatch.GetTimestamp()} [{level}] [t{Environment.CurrentManagedThreadId}] {message}");

        lock (_gate)
        {
            try
            {
                EnsureWriter();
                _writer!.WriteLine(line);
                _writer.Flush();
                if (_writer.BaseStream.Length >= MaxFileBytes)
                {
                    Rotate();
                }
            }
            catch (IOException)
            {
                Disable();
            }
            catch (UnauthorizedAccessException)
            {
                Disable();
            }
        }
    }

    private void EnsureWriter()
    {
        if (_writer is not null)
        {
            return;
        }

        System.IO.Directory.CreateDirectory(_directory);
        var stream = new FileStream(CurrentPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(stream, new UTF8Encoding(false));
    }

    // app.log → app.1.log → … → app.4.log ; le plus ancien est supprimé.
    private void Rotate()
    {
        _writer?.Dispose();
        _writer = null;
        for (int i = KeptFiles - 1; i >= 1; i--)
        {
            string from = i == 1 ? CurrentPath : Path.Combine(_directory, $"{_baseName}.{i - 1}.log");
            string to = Path.Combine(_directory, $"{_baseName}.{i}.log");
            if (File.Exists(from))
            {
                File.Move(from, to, overwrite: true);
            }
        }
    }

    private void Disable()
    {
        _disabled = true;
        try
        {
            _writer?.Dispose();
        }
        catch (IOException)
        {
            // Rien à faire : le journal est désactivé.
        }

        _writer = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}

// Emplacements des données de l'utilisateur.
public static class AppPaths
{
    public static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShareMyDesktop");

    public static string Logs => Path.Combine(Root, "logs");

    public static string Diagnostics => Path.Combine(Root, "diagnostics");

    public static string SettingsFile => Path.Combine(Root, "settings.json");
}
