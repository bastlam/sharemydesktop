using System.Text.Json;
using System.Text.Json.Serialization;
using ShareMyDesktop.Core.Logging;

namespace ShareMyDesktop.Core.Settings;

// Réglages de l'utilisateur. La source active n'est JAMAIS enregistrée :
// l'application démarre toujours sur l'image neutre.
public sealed record AppSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    public string Hotkey { get; init; } = "Ctrl+Alt+Shift+S";

    public string? ChosenImagePath { get; init; }

    // Présélection du menu uniquement.
    public string? LastMonitorDeviceName { get; init; }

    // Webcam relayée par « Ma caméra » (identifiant Windows) ; null = la première trouvée.
    public string? CameraDeviceId { get; init; }

    public bool FirstScreenTipShown { get; init; }

    public bool TrayPinTipShown { get; init; }

    public string LogLevel { get; init; } = "Information";
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext;

// Lecture et écriture de settings.json. Fichier illisible ou de version inconnue :
// valeurs par défaut, noté dans le journal. Écriture atomique (temporaire puis remplacement).
public sealed class SettingsStore
{
    private readonly string _path;
    private readonly FileLog _log;

    public SettingsStore(string path, FileLog log)
    {
        _path = path;
        _log = log;
    }

    public string Path => _path;

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(_path);
            AppSettings? settings = JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings);
            if (settings is null || settings.Version != AppSettings.CurrentVersion)
            {
                _log.Warn($"Settings version unknown ({settings?.Version}); using defaults.");
                return new AppSettings();
            }

            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _log.Warn($"Settings unreadable ({ex.GetType().Name}); using defaults.");
            return new AppSettings();
        }
    }

    // Le moniteur mémorisé a disparu : on oublie la présélection.
    public static AppSettings ForgetMissingMonitor(AppSettings settings, IEnumerable<string> existingMonitors)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.LastMonitorDeviceName is { } name && !existingMonitors.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? settings with { LastMonitorDeviceName = null }
            : settings;
    }

    public void Save(AppSettings settings)
    {
        string? directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, AppSettingsJsonContext.Default.AppSettings));
        File.Move(temp, _path, overwrite: true);
    }
}
