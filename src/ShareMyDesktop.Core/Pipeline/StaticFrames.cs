using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.Pipeline;

// Images statiques NV12 : neutre (identique à celle intégrée au filtre) et « source indisponible ».
// Aucun texte de raison n'est jamais ajouté au flux.
public sealed class StaticFrames
{
    public const string NeutralResource = "ShareMyDesktop.neutral_nv12.bin";
    public const string UnavailableResource = "ShareMyDesktop.unavailable_nv12.bin";

    public StaticFrames(byte[] neutral, byte[] unavailable)
    {
        ArgumentNullException.ThrowIfNull(neutral);
        ArgumentNullException.ThrowIfNull(unavailable);
        if (neutral.Length != FrameRingLayout.FrameSize || unavailable.Length != FrameRingLayout.FrameSize)
        {
            throw new ArgumentException("Static frames must be NV12 1280x720.");
        }

        Neutral = neutral;
        Unavailable = unavailable;
    }

    public byte[] Neutral { get; }

    public byte[] Unavailable { get; }

    // Charge les deux images intégrées à l'assembly ; repli sur un gris uni si une ressource manque.
    public static StaticFrames LoadEmbedded()
    {
        return new StaticFrames(
            LoadOrFallback(NeutralResource, 32, 32, 36),
            LoadOrFallback(UnavailableResource, 60, 20, 20));
    }

    // Image à publier pour un contenu statique (colonne « Image publiée » de la table).
    public byte[] For(ContentKind kind) => kind == ContentKind.Unavailable ? Unavailable : Neutral;

    public static byte[] LoadResource(string name)
    {
        using Stream? stream = typeof(StaticFrames).Assembly.GetManifestResourceStream(name);
        if (stream is null || stream.Length != FrameRingLayout.FrameSize)
        {
            throw new InvalidOperationException($"Embedded frame '{name}' missing or invalid.");
        }

        var data = new byte[FrameRingLayout.FrameSize];
        stream.ReadExactly(data);
        return data;
    }

    private static byte[] LoadOrFallback(string name, byte r, byte g, byte b)
    {
        try
        {
            return LoadResource(name);
        }
        catch (InvalidOperationException)
        {
            var frame = new byte[FrameRingLayout.FrameSize];
            Nv12Converter.Fill(frame, r, g, b);
            return frame;
        }
    }
}
