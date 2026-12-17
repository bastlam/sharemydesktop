using ShareMyDesktop.Core.Protocol;

namespace ShareMyDesktop.Core.State;

// Règle des lecteurs : ReadersLost est émis en Screen(m, diffusion) quand on passe d'au moins
// un lecteur actif à zéro pendant 5 s de suite. La règle ne joue qu'après qu'un lecteur a été vu,
// et jamais si la table des lecteurs a débordé (nombre inconnu).
public sealed class ReadersLostDetector
{
    private readonly IClock _clock;
    private bool _readerSeen;
    private long _zeroSinceQpc;

    public ReadersLostDetector(IClock clock)
    {
        _clock = clock;
    }

    // activeReaders null = table pleine (readerOverflow). Renvoie vrai quand ReadersLost doit être émis.
    public bool Update(bool screenBroadcasting, int? activeReaders)
    {
        if (!screenBroadcasting || activeReaders is null)
        {
            if (!screenBroadcasting)
            {
                _readerSeen = false;
            }

            _zeroSinceQpc = 0;
            return false;
        }

        if (activeReaders > 0)
        {
            _readerSeen = true;
            _zeroSinceQpc = 0;
            return false;
        }

        if (!_readerSeen)
        {
            return false;
        }

        long now = _clock.NowQpc;
        if (_zeroSinceQpc == 0)
        {
            _zeroSinceQpc = now;
            return false;
        }

        if (_clock.ElapsedMs(_zeroSinceQpc, now) >= FrameRingLayout.ReadersLostMs)
        {
            _readerSeen = false;
            _zeroSinceQpc = 0;
            return true;
        }

        return false;
    }
}
