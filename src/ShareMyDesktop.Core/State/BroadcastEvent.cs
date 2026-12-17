namespace ShareMyDesktop.Core.State;

// Événements de la machine à états (table état × événement du document de conception).
public abstract record BroadcastEvent
{
    public sealed record Stop : BroadcastEvent;

    public sealed record SessionLocked : BroadcastEvent;

    public sealed record SessionUnlocked : BroadcastEvent;

    public sealed record SecureDesktopEntered : BroadcastEvent;

    public sealed record SecureDesktopLeft : BroadcastEvent;

    public sealed record Suspended : BroadcastEvent;

    public sealed record Resumed : BroadcastEvent;

    public sealed record SelectScreen(string MonitorId) : BroadcastEvent;

    public sealed record SelectCamera : BroadcastEvent;

    // Path null = image neutre. Loaded faux = fichier illisible (retour à Neutral avec un message).
    public sealed record SelectImage(string? Path, bool Loaded = true) : BroadcastEvent;

    // Événements de source : Generation identifie la source qui les émet.
    public sealed record SourceStarted(int Generation) : BroadcastEvent;

    public sealed record SourceFailed(int Generation, UnavailableReason Reason) : BroadcastEvent;

    public sealed record SourceStalled(int Generation) : BroadcastEvent;

    public sealed record ReadersLost : BroadcastEvent;
}
