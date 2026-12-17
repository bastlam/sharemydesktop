using ShareMyDesktop.Core.Platform;
using ShareMyDesktop.Core.Protocol;
using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.App.Resources;

// Message d'erreur en trois parties : ce qui s'est passé, ce que voient les autres, quoi faire.
public sealed record ReasonText(string WhatHappened, string WhatOthersSee, string WhatToDo)
{
    public override string ToString() => $"{WhatHappened}\nLes autres voient : {WhatOthersSee}\n{WhatToDo}";
}

// Textes de l'interface, en français (une entrée par raison d'indisponibilité).
public static class Strings
{
    public const string AppName = "ShareMyDesktop";

    public const string MenuCamera = "Ma caméra";
    public const string MenuScreen = "Mon écran";
    public const string MenuImage = "Image";
    public const string MenuImageNeutral = "Image neutre";
    public const string MenuImageChoose = "Choisir une image…";
    public const string MenuStop = "Arrêter";
    public const string MenuPreview = "Aperçu…";
    public const string MenuStatus = "État…";
    public const string MenuSettings = "Réglages…";
    public const string MenuQuit = "Quitter";
    public const string NoCamera = "Aucune webcam détectée sur ce poste.";
    public const string NoMonitor = "Aucun moniteur détecté.";

    public const string PausedImage = "L'image « diffusion en pause ».";
    public const string UnavailableImage = "L'image « source indisponible ».";

    public const string TipPinTitle = "ShareMyDesktop est lancé";
    public const string TipPin =
        "Épinglez l'icône ShareMyDesktop dans la barre des tâches pour voir d'un coup d'œil si votre écran est diffusé. "
        + "Cliquez ici pour ouvrir les paramètres de la barre des tâches (« Autres icônes de la barre d'état système »).";

    public const string TaskbarSettingsLink = "Épingler l'icône : _paramètres de la barre des tâches…";

    public const string TipScreenTitle = "ShareMyDesktop — votre écran est diffusé";

    public const string TipFirstScreen =
        "Votre écran est maintenant diffusé dans la caméra « ShareMyDesktop ».\n\n"
        + "• Mettez Teams sur un autre écran que celui diffusé : sinon la réunion apparaît dans le flux, "
        + "en images imbriquées à l'infini.\n"
        + "• L'icône rouge et la bordure jaune indiquent la diffusion.\n"
        + "• Coupez à tout moment avec « Arrêter » ou le raccourci {0}.\n"
        + "• Désactivez « Mettre ma vidéo en miroir » dans Teams.\n"
        + "• Activez le mode Concentration de Windows pour éviter les notifications à l'écran.";

    public const string TipSingleMonitor =
        "Vous diffusez votre seul écran : la réunion Teams apparaît dans le flux, en images imbriquées. "
        + "Si possible, branchez un second écran et mettez Teams dessus, ou réduisez la fenêtre de Teams pendant la démonstration.";

    public const string TipDontShowAgain = "_Ne plus afficher ce conseil";

    public const string TipOk = "_J'ai compris";

    public const string HotkeyTaken =
        "Le raccourci « {0} » est déjà utilisé par une autre application. Choisissez-en un autre dans les réglages.";

    public const string HotkeyInvalid = "Raccourci invalide. Exemple : Ctrl+Alt+Maj+S.";

    // Raccourci affiché à la française : « Shift » devient « Maj » (les deux sont acceptés en saisie).
    public static string HotkeyDisplay(string text) =>
        string.Join('+', text.Split('+', StringSplitOptions.TrimEntries)
            .Select(p => string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase) ? "Maj" : p));

    // « Moniteur n » plutôt que le nom de périphérique (\\.\DISPLAY1).
    public static string MonitorName(string? deviceName)
    {
        if (deviceName is null)
        {
            return "?";
        }

        MonitorInfo? monitor = MonitorEnumerator.GetMonitors()
            .FirstOrDefault(m => string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
        return monitor is null ? deviceName : $"moniteur {monitor.Index}";
    }

    public const string ImageUnreadable = "L'image choisie n'a pas pu être lue (format, taille maximale 8192 pixels et 50 Mo). La caméra montre l'image neutre.";

    public const string RingError =
        "La mémoire partagée de la caméra n'a pas pu être ouverte. La caméra montrera l'image « en pause ». Exportez le diagnostic depuis l'écran « État ».";

    public static string ModeLabel(BroadcastState state) => state.Mode switch
    {
        BroadcastMode.Screen => state.IsLive ? $"Écran diffusé ({MonitorName(state.MonitorId)})" : $"Démarrage de la capture de l'écran ({MonitorName(state.MonitorId)})",
        BroadcastMode.Camera => state.IsLive ? "Ma caméra" : "Démarrage de la webcam",
        BroadcastMode.Image => $"Image : {Path.GetFileName(state.ImagePath)}",
        BroadcastMode.Unavailable => $"Indisponible : {Reason(state.Reason).WhatHappened}",
        _ => "Image neutre (diffusion en pause)",
    };

    public static string Tooltip(BroadcastState state) => state.IsScreenBroadcasting
        ? "ShareMyDesktop — ÉCRAN DIFFUSÉ"
        : $"ShareMyDesktop — {ModeLabel(state)}";

    public static string ContentLabel(ContentKind kind) => kind switch
    {
        ContentKind.Screen => "écran",
        ContentKind.Camera => "webcam",
        ContentKind.Image => "image",
        ContentKind.Unavailable => "source indisponible",
        _ => "image neutre",
    };

    public static ReasonText Reason(UnavailableReason reason) => reason switch
    {
        UnavailableReason.SessionLocked => new("Votre session est verrouillée ou déconnectée.", PausedImage, "Déverrouillez, puis choisissez à nouveau votre écran."),
        UnavailableReason.SecureDesktop => new("Une demande d'autorisation Windows (UAC) est affichée.", PausedImage, "Répondez à la demande, puis choisissez à nouveau votre écran."),
        UnavailableReason.Suspended => new("L'ordinateur s'est mis en veille.", PausedImage, "Choisissez à nouveau votre écran."),
        UnavailableReason.MonitorLost => new("L'écran diffusé a été débranché ou désactivé.", PausedImage, "Choisissez un autre écran dans le menu."),
        UnavailableReason.CaptureStalled => new("La capture de l'écran ne répond plus.", UnavailableImage, "Choisissez à nouveau votre écran ; si cela se répète, exportez le diagnostic."),
        UnavailableReason.GpuDeviceLost => new("Le pilote graphique a redémarré.", UnavailableImage, "La capture de l'écran redémarre seule dans quelques secondes ; sinon, choisissez à nouveau votre source."),
        UnavailableReason.CameraLost => new("La webcam a été débranchée.", UnavailableImage, "Rebranchez-la ou choisissez une autre source."),
        UnavailableReason.CameraBusy => new("La webcam est utilisée par une autre application en mode exclusif, ou ne livre aucune image.", UnavailableImage, "Fermez l'autre application, puis choisissez « Ma caméra »."),
        UnavailableReason.CameraAccessDenied => new("Windows refuse l'accès à la webcam.", UnavailableImage, "Autorisez l'accès dans Paramètres > Confidentialité > Caméra."),
        _ => new("Aucune erreur.", PausedImage, string.Empty),
    };

    public static ReasonText OldFilter(string process) =>
        new($"Une ancienne version de la caméra est encore chargée dans {process}.", PausedImage, $"Fermez {process}, puis rouvrez-le.");
}
