using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.State;

public enum BroadcastMode
{
    Neutral,
    Screen,
    Camera,
    Image,
    Unavailable,
}

// Raisons d'indisponibilité. Les trois premières sont les raisons « de session ».
public enum UnavailableReason
{
    None,
    SessionLocked,
    SecureDesktop,
    Suspended,
    MonitorLost,
    CaptureStalled,
    GpuDeviceLost,
    CameraLost,
    CameraBusy,
    CameraAccessDenied,
}

// État de la diffusion. IsLive distingue « démarrage » (aucune image reçue) de « diffusion ».
// SourceGeneration augmente à chaque sélection : les événements d'une ancienne source sont ignorés.
public sealed record BroadcastState(
    BroadcastMode Mode,
    bool IsLive = false,
    string? MonitorId = null,
    string? ImagePath = null,
    UnavailableReason Reason = UnavailableReason.None,
    int SourceGeneration = 0)
{
    public static BroadcastState Initial { get; } = new(BroadcastMode.Neutral);

    public static bool IsSessionReason(UnavailableReason reason) =>
        reason is UnavailableReason.SessionLocked or UnavailableReason.SecureDesktop or UnavailableReason.Suspended;

    public bool IsSessionUnavailable => Mode == BroadcastMode.Unavailable && IsSessionReason(Reason);

    // Seul indicateur qui fait foi pour l'icône : vrai uniquement en Screen(m, diffusion).
    public bool IsScreenBroadcasting => Mode == BroadcastMode.Screen && IsLive;

    // Une source (écran ou webcam) doit tourner dans cet état.
    public bool HasCaptureSource => Mode is BroadcastMode.Screen or BroadcastMode.Camera;

    // Image publiée, colonne « Image publiée » de la table état × événement.
    public ContentKind PublishedContent => Mode switch
    {
        BroadcastMode.Neutral => ContentKind.Neutral,
        BroadcastMode.Screen => IsLive ? ContentKind.Screen : ContentKind.Neutral,
        BroadcastMode.Camera => IsLive ? ContentKind.Camera : ContentKind.Neutral,
        BroadcastMode.Image => ContentKind.Image,
        BroadcastMode.Unavailable => Reason is UnavailableReason.MonitorLost || IsSessionReason(Reason)
            ? ContentKind.Neutral
            : ContentKind.Unavailable,
        _ => ContentKind.Neutral,
    };

    public override string ToString() => Mode switch
    {
        BroadcastMode.Screen => $"Screen({MonitorId}, {(IsLive ? "live" : "starting")})",
        BroadcastMode.Camera => IsLive ? "Camera" : "Camera(starting)",
        BroadcastMode.Image => $"Image({Path.GetFileName(ImagePath)})",
        BroadcastMode.Unavailable => $"Unavailable({Reason})",
        _ => "Neutral",
    };
}
