// Lecture de l'anneau de mémoire partagée (protocole v1) côté filtre caméra.
// Voir « Contrat en mémoire partagée » dans docs/designs/sharemydesktop.md.
#pragma once

#include <windows.h>

#include <cstdint>
#include <memory>

namespace smdcam {

// Résultat d'une lecture. Seul Fresh donne une image à afficher ; les autres
// valeurs signifient « image neutre » (le filtre copie alors NeutralFrame).
enum class FrameStatus {
    Fresh,               // image récente copiée (nouvelle, ou répétée car récente)
    Stale,               // battement absent ou trop ancien
    NotConnected,        // objet absent, ou aucune image publiée
    IncompatibleVersion, // protocolMajor différent de celui du filtre
    InvalidHeader        // en-tête incohérent
};

class FrameRingReader {
public:
    FrameRingReader() noexcept;
    ~FrameRingReader();

    FrameRingReader(const FrameRingReader&) = delete;
    FrameRingReader& operator=(const FrameRingReader&) = delete;

    // Copie la dernière image récente dans dst (SMD_FRAME_SIZE octets).
    // Ne bloque jamais et n'alloue pas. Si le résultat n'est pas Fresh,
    // le contenu de dst n'est pas significatif.
    FrameStatus ReadFrame(std::uint8_t* dst) noexcept;

    // Libère la case de lecteur et démappe l'objet partagé. Idempotent.
    void Release() noexcept;

private:
    enum class State { Closed, Ready, Incompatible };
    enum class CopyResult { Ok, Torn, GenerationChanged };

    bool TryOpen(std::int64_t nowQpc) noexcept;
    void CloseView() noexcept;
    bool TryReserveReader(std::int64_t nowQpc) noexcept;
    void ReleaseReader() noexcept;
    void WriteReaderStatus(std::uint32_t status) noexcept;
    void SetProtocolState(State state) noexcept;
    CopyResult CopyFromRing(std::uint64_t sequence, std::uint32_t generation,
                            std::uint8_t* dst) noexcept;
    bool IsRecent(std::int64_t nowQpc, std::int64_t heartbeatQpc) const noexcept;

    HANDLE m_mapping = nullptr;
    std::uint8_t* m_view = nullptr;       // vue mappée de SMD_TOTAL_SIZE octets au moins
    bool m_canWrite = false;              // vue ouverte en lecture-écriture
    State m_state = State::Closed;

    std::int64_t m_localFrequency = 1;    // fréquence QPC locale (secours et case de lecteur)
    std::int64_t m_qpcFrequency = 1;      // qpcFrequency de l'écrivain, lue à l'ouverture
    std::int64_t m_nextOpenQpc = 0;       // pas de nouvelle ouverture avant cette date
    std::int64_t m_nextReserveQpc = 0;    // pas de nouvelle réservation de case avant cette date

    std::int32_t m_readerIndex = -1;      // case de lecteur réservée, -1 si aucune
    std::uint32_t m_instanceId = 0;       // identifiant de cette instance du filtre
    bool m_overflowLogged = false;        // table de lecteurs pleine déjà journalisée

    std::uint32_t m_lastGeneration = 0;   // writerGeneration vue en dernier
    bool m_hasGeneration = false;

    // Dernière image valide, conservée pour la répéter tant qu'elle reste récente.
    // Allouée à la première ouverture, puis réutilisée (aucune allocation par image).
    std::unique_ptr<std::uint8_t[]> m_lastGood;
    std::uint64_t m_lastGoodSequence = 0;
    bool m_hasLastGood = false;
};

} // namespace smdcam
