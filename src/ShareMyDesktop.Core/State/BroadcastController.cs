namespace ShareMyDesktop.Core.State;

// Résultat d'une transition. Handled faux : combinaison absente de la table, état inchangé.
public sealed record TransitionResult(BroadcastState Previous, BroadcastState Next, bool Handled, string? Message = null)
{
    // La source doit être arrêtée (et éventuellement remplacée).
    public bool SourceChanged => Previous.SourceGeneration != Next.SourceGeneration
        || (Previous.HasCaptureSource && !Next.HasCaptureSource);
}

// Machine à états de la diffusion. Transitions pures (Apply) + état courant protégé par un verrou.
// L'application démarre toujours en Neutral.
public sealed class BroadcastController
{
    private readonly object _gate = new();
    private BroadcastState _state = BroadcastState.Initial;

    public event EventHandler<TransitionResult>? StateChanged;

    public BroadcastState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    public bool IsScreenBroadcasting => State.IsScreenBroadcasting;

    public TransitionResult Handle(BroadcastEvent evt)
    {
        TransitionResult result;
        lock (_gate)
        {
            result = Apply(_state, evt);
            _state = result.Next;
        }

        if (result.Handled && result.Next != result.Previous)
        {
            StateChanged?.Invoke(this, result);
        }

        return result;
    }

    // Applique la table état × événement, qui fait foi.
    public static TransitionResult Apply(BroadcastState state, BroadcastEvent evt)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(evt);

        BroadcastState neutral = BroadcastState.Initial with { SourceGeneration = state.SourceGeneration };
        int nextGeneration = state.SourceGeneration + 1;

        switch (evt)
        {
            // tout état + Stop → Neutral
            case BroadcastEvent.Stop:
                return Ok(state, neutral);

            // tout état sauf Unavailable(session) + verrouillage / UAC / veille → Unavailable(raison)
            case BroadcastEvent.SessionLocked when !state.IsSessionUnavailable:
                return Ok(state, Unavailable(state, UnavailableReason.SessionLocked));
            case BroadcastEvent.SecureDesktopEntered when !state.IsSessionUnavailable:
                return Ok(state, Unavailable(state, UnavailableReason.SecureDesktop));
            case BroadcastEvent.Suspended when !state.IsSessionUnavailable:
                return Ok(state, Unavailable(state, UnavailableReason.Suspended));

            // Unavailable(session) + retour → Neutral (jamais de reprise automatique de l'écran)
            case BroadcastEvent.SessionUnlocked or BroadcastEvent.SecureDesktopLeft or BroadcastEvent.Resumed
                when state.IsSessionUnavailable:
                return Ok(state, neutral);

            // Unavailable(session) + Select* → ignoré
            case BroadcastEvent.SelectScreen or BroadcastEvent.SelectCamera or BroadcastEvent.SelectImage
                when state.IsSessionUnavailable:
                return Ignored(state, "Selection ignored while the session is unavailable.");

            case BroadcastEvent.SelectScreen select:
                return Ok(state, new BroadcastState(BroadcastMode.Screen, IsLive: false, MonitorId: select.MonitorId, SourceGeneration: nextGeneration));

            case BroadcastEvent.SelectCamera:
                return Ok(state, new BroadcastState(BroadcastMode.Camera, IsLive: false, SourceGeneration: nextGeneration));

            case BroadcastEvent.SelectImage { Path: null }:
                return Ok(state, neutral with { SourceGeneration = nextGeneration });
            case BroadcastEvent.SelectImage { Loaded: false }:
                return new TransitionResult(state, neutral with { SourceGeneration = nextGeneration }, true, "Image file could not be read.");
            case BroadcastEvent.SelectImage image:
                return Ok(state, new BroadcastState(BroadcastMode.Image, ImagePath: image.Path, SourceGeneration: nextGeneration));

            // Événements de source : ignorés s'ils viennent d'une ancienne source.
            case BroadcastEvent.SourceStarted started when started.Generation == state.SourceGeneration
                && state.HasCaptureSource && !state.IsLive:
                return Ok(state, state with { IsLive = true });

            case BroadcastEvent.SourceFailed failed when failed.Generation == state.SourceGeneration:
                return ApplySourceFailed(state, failed.Reason);

            case BroadcastEvent.SourceStalled stalled when stalled.Generation == state.SourceGeneration
                && state.Mode == BroadcastMode.Screen:
                return Ok(state, Unavailable(state, UnavailableReason.CaptureStalled));

            // Screen(m, diffusion) + plus aucun lecteur pendant 5 s → Neutral
            case BroadcastEvent.ReadersLost when state.IsScreenBroadcasting:
                return Ok(state, neutral);

            default:
                return Ignored(state, $"Event {evt.GetType().Name} ignored in state {state}.");
        }
    }

    private static TransitionResult ApplySourceFailed(BroadcastState state, UnavailableReason reason)
    {
        bool allowed = (state.Mode, reason) switch
        {
            (BroadcastMode.Screen, UnavailableReason.MonitorLost) => true,
            (BroadcastMode.Screen, UnavailableReason.GpuDeviceLost) => true,
            // Erreur de capture autre que le GPU, ou aucune image dans le délai de démarrage.
            (BroadcastMode.Screen, UnavailableReason.CaptureStalled) => true,
            (BroadcastMode.Camera, UnavailableReason.GpuDeviceLost) => true,
            (BroadcastMode.Camera, UnavailableReason.CameraLost) => true,
            (BroadcastMode.Camera, UnavailableReason.CameraBusy) => true,
            (BroadcastMode.Camera, UnavailableReason.CameraAccessDenied) => true,
            _ => false,
        };

        return allowed
            ? Ok(state, Unavailable(state, reason))
            : Ignored(state, $"Source failure {reason} ignored in state {state}.");
    }

    private static BroadcastState Unavailable(BroadcastState state, UnavailableReason reason) =>
        new(BroadcastMode.Unavailable, Reason: reason, SourceGeneration: state.SourceGeneration);

    private static TransitionResult Ok(BroadcastState previous, BroadcastState next) => new(previous, next, true);

    private static TransitionResult Ignored(BroadcastState state, string message) => new(state, state, false, message);
}
