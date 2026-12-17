using ShareMyDesktop.Core.State;

namespace ShareMyDesktop.Core.Sources;

// Source de capture (écran ou webcam). Elle livre des images 1280×720 en NV12, avec bandes noires.
// Generation relie ses événements à la sélection qui l'a créée (les événements tardifs
// d'une ancienne source sont ignorés par la machine à états).
public interface IFrameSource : IDisposable
{
    int Generation { get; }

    // Instant QPC de la dernière image reçue de Windows (0 = aucune) : règle de vivacité.
    long LastFrameQpc { get; }

    // Première image reçue.
    event Action<IFrameSource>? Started;

    // Échec de la source (moniteur perdu, GPU perdu, webcam perdue, occupée ou refusée).
    event Action<IFrameSource, UnavailableReason>? Failed;

    Task StartAsync(CancellationToken cancellationToken);

    // Appelé par la boucle de production : si une image plus récente que lastFrameNumber existe,
    // la met à l'échelle, la convertit en NV12 dans destination, met à jour lastFrameNumber et renvoie vrai.
    bool TryProduce(ref long lastFrameNumber, Span<byte> nv12Destination);
}
