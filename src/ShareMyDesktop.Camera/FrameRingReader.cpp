// Lecture de l'anneau de mémoire partagée (protocole v1) côté filtre caméra.
// Voir « Contrat en mémoire partagée » dans docs/designs/sharemydesktop.md.
#include "FrameRingReader.h"

#include "CameraLog.h"
#include "smd_protocol.h"
#include "Version.h"

#include <atomic>
#include <cstring>
#include <new>

namespace smdcam {

namespace {

// Version du filtre écrite dans sa case de lecteur : 0x00MMmmpp (1.0.0 = 0x00010000).
constexpr std::uint32_t kFilterVersion = static_cast<std::uint32_t>(SMD_VERSION_PACKED);

// Statuts d'une case de lecteur (reader[r].status).
constexpr std::uint32_t kStatusOk = SMD_READER_OK;
constexpr std::uint32_t kStatusIncompatible = SMD_READER_INCOMPATIBLE_VERSION;

// Intervalle minimal entre deux tentatives d'ouverture, en secondes.
constexpr std::int64_t kRetrySeconds = 1;

// Nombre de tours de la boucle « génération changée ».
constexpr int kMaxPasses = 2;

// Nombre d'essais de copie seqlock avant de renoncer.
constexpr int kMaxCopyAttempts = 2;

enum class HeaderCheck { Ok, Incompatible, Invalid };

// Accès atomique à un champ de la mémoire partagée (alignement naturel).
template <typename T>
std::atomic_ref<T> AtomicAt(std::uint8_t* base, std::size_t offset) noexcept {
    return std::atomic_ref<T>(*reinterpret_cast<T*>(base + offset));
}

std::int64_t QpcNow() noexcept {
    LARGE_INTEGER value{};
    QueryPerformanceCounter(&value);
    return value.QuadPart;
}

// Vérifie l'en-tête. Incompatible = autre protocolMajor (pas une erreur de
// contenu) ; Invalid = en-tête incohérent.
HeaderCheck CheckHeader(const SmdHeader& h) noexcept {
    if (h.magic != SMD_MAGIC) {
        return HeaderCheck::Invalid;
    }
    if (h.protocolMajor != SMD_PROTOCOL_MAJOR) {
        return HeaderCheck::Incompatible;
    }
    if (h.headerSize != SMD_HEADER_SIZE || h.totalSize != SMD_TOTAL_SIZE ||
        h.width != SMD_WIDTH || h.height != SMD_HEIGHT ||
        h.pixelFormat != SMD_FOURCC_NV12 || h.stride != SMD_WIDTH ||
        h.frameSize != SMD_FRAME_SIZE) {
        return HeaderCheck::Invalid;
    }
    return HeaderCheck::Ok;
}

// Identifiant d'instance : unique dans le processus, jamais nul.
std::uint32_t NextInstanceId() noexcept {
    static std::atomic<std::uint32_t> counter{0};
    const std::uint32_t n = ++counter;
    const std::uint32_t value = static_cast<std::uint32_t>(GetTickCount64()) ^ (n * 0x9E3779B9u);
    return value == 0 ? 1u : value;
}

} // namespace

FrameRingReader::FrameRingReader() noexcept {
    LARGE_INTEGER freq{};
    if (QueryPerformanceFrequency(&freq) && freq.QuadPart > 0) {
        m_localFrequency = freq.QuadPart;
    }
    m_qpcFrequency = m_localFrequency;
}

FrameRingReader::~FrameRingReader() {
    Release();
}

FrameStatus FrameRingReader::ReadFrame(std::uint8_t* dst) noexcept {
    try {
        const std::int64_t now = QpcNow();

        // Ouverture : au plus une tentative par seconde, jamais de création.
        if (m_state == State::Closed) {
            if (now < m_nextOpenQpc) {
                return FrameStatus::NotConnected;
            }
            m_nextOpenQpc = now + kRetrySeconds * m_localFrequency;
            if (!TryOpen(now)) {
                return FrameStatus::NotConnected;
            }
        }

        // En-tête relu à chaque image (128 octets).
        SmdHeader header{};
        std::memcpy(&header, m_view, sizeof(header));
        const HeaderCheck check = CheckHeader(header);
        if (check == HeaderCheck::Invalid) {
            LOG_EVENT(LogLevel::Warning, L"shared memory header is invalid; closing it");
            CloseView();
            m_nextOpenQpc = now + kRetrySeconds * m_localFrequency;
            return FrameStatus::InvalidHeader;
        }

        // Réservation de case de lecteur : nouvel essai au plus une fois par seconde.
        // Faite avant le test de version : un filtre incompatible doit rester visible
        // dans la fenêtre État (statut « version incompatible », battement à jour).
        // Sans case libre, chaque essai remet readerOverflow à 1 (l'écrivain l'efface).
        if (m_canWrite && m_readerIndex < 0 && now >= m_nextReserveQpc) {
            m_nextReserveQpc = now + kRetrySeconds * m_localFrequency;
            TryReserveReader(now);
        }
        if (m_readerIndex >= 0) {
            // Battement du lecteur : à chaque image lue.
            std::uint8_t* slot = m_view + SMD_OFFSET_READERS + static_cast<std::size_t>(m_readerIndex) * 64u;
            AtomicAt<std::int64_t>(slot, 8).store(now, std::memory_order_release);
        }

        if (check == HeaderCheck::Incompatible) {
            if (m_state != State::Incompatible) {
                SetProtocolState(State::Incompatible);
                LOG_EVENT(LogLevel::Error, L"writer protocol major %u is not supported (expected %u); serving neutral frame",
                          static_cast<unsigned>(header.protocolMajor), static_cast<unsigned>(SMD_PROTOCOL_MAJOR));
            }
            return FrameStatus::IncompatibleVersion;
        }
        if (m_state == State::Incompatible) {
            SetProtocolState(State::Ready);
            LOG_EVENT(LogLevel::Info, L"writer protocol is compatible again");
        }

        // Battement de l'écrivain : sans battement récent, image neutre.
        // L'horloge est relue APRÈS le battement : l'écrivain (cadencé lui aussi à 24 i/s)
        // peut l'avoir écrit après le QpcNow() du début de cette fonction ; comparé à
        // l'ancien « now », son âge serait négatif et l'image neutre servie à tort.
        const std::int64_t heartbeat = AtomicAt<std::int64_t>(m_view, 56).load(std::memory_order_acquire);
        if (!IsRecent(QpcNow(), heartbeat)) {
            return FrameStatus::Stale;
        }

        // Lecture de l'image. Au plus kMaxPasses tours : un tour est abandonné
        // si l'écrivain a redémarré (writerGeneration changé) pendant la copie.
        for (int pass = 0; pass < kMaxPasses; ++pass) {
            const std::uint32_t generation = AtomicAt<std::uint32_t>(m_view, 48).load(std::memory_order_acquire);
            if (!m_hasGeneration || generation != m_lastGeneration) {
                if (m_hasGeneration) {
                    LOG_EVENT(LogLevel::Info, L"writer generation changed (%u -> %u)",
                              static_cast<unsigned>(m_lastGeneration), static_cast<unsigned>(generation));
                }
                m_hasGeneration = true;
                m_lastGeneration = generation;
                m_hasLastGood = false;
            }

            const std::uint64_t sequence = AtomicAt<std::uint64_t>(m_view, 72).load(std::memory_order_acquire);
            if (sequence == 0) {
                return FrameStatus::NotConnected;   // aucune image publiée
            }
            if (m_hasLastGood && sequence == m_lastGoodSequence) {
                // Pas de nouvelle image : on répète la dernière, elle est récente.
                std::memcpy(dst, m_lastGood.get(), SMD_FRAME_SIZE);
                return FrameStatus::Fresh;
            }

            const CopyResult result = CopyFromRing(sequence, generation, dst);
            if (result == CopyResult::Ok) {
                if (m_lastGood) {
                    std::memcpy(m_lastGood.get(), dst, SMD_FRAME_SIZE);
                    m_lastGoodSequence = sequence;
                    m_hasLastGood = true;
                }
                return FrameStatus::Fresh;
            }
            if (result == CopyResult::Torn) {
                break;   // deux essais échoués : repli ci-dessous
            }
            // GenerationChanged : on relit la génération et latestSequence.
        }

        // Repli : dernière copie valide, encore récente (battement vérifié plus haut).
        if (m_hasLastGood) {
            std::memcpy(dst, m_lastGood.get(), SMD_FRAME_SIZE);
            return FrameStatus::Fresh;
        }
        return FrameStatus::Stale;
    } catch (...) {
        // Aucune exception ne doit sortir vers la pile vidéo.
        return FrameStatus::NotConnected;
    }
}

FrameRingReader::CopyResult FrameRingReader::CopyFromRing(std::uint64_t sequence,
                                                          std::uint32_t generation,
                                                          std::uint8_t* dst) noexcept {
    const std::uint32_t k = static_cast<std::uint32_t>(sequence % SMD_SLOT_COUNT);
    std::uint8_t* slotBase = m_view + SMD_OFFSET_SLOTS + static_cast<std::size_t>(k) * 64u;
    std::uint8_t* frame = m_view + SMD_OFFSET_FRAMES + static_cast<std::size_t>(k) * SMD_FRAME_SIZE;

    for (int attempt = 0; attempt < kMaxCopyAttempts; ++attempt) {
        // Seqlock : s1 doit être pair (pas d'écriture en cours).
        const std::uint64_t s1 = AtomicAt<std::uint64_t>(slotBase, 0).load(std::memory_order_acquire);
        if ((s1 & 1u) != 0) {
            continue;
        }
        std::memcpy(dst, frame, SMD_FRAME_SIZE);
        std::atomic_thread_fence(std::memory_order_acquire);
        const std::uint64_t s2 = AtomicAt<std::uint64_t>(slotBase, 0).load(std::memory_order_acquire);
        const std::uint64_t stored = AtomicAt<std::uint64_t>(slotBase, 8).load(std::memory_order_acquire);
        if (s1 == s2 && stored == sequence) {
            // Si l'écrivain a changé de génération pendant la copie, elle est suspecte.
            if (AtomicAt<std::uint32_t>(m_view, 48).load(std::memory_order_acquire) != generation) {
                return CopyResult::GenerationChanged;
            }
            return CopyResult::Ok;
        }
    }
    return CopyResult::Torn;
}

bool FrameRingReader::IsRecent(std::int64_t nowQpc, std::int64_t heartbeatQpc) const noexcept {
    if (heartbeatQpc == 0 || m_qpcFrequency <= 0) {
        return false;
    }
    const std::int64_t age = nowQpc - heartbeatQpc;
    if (age < 0) {
        // Battement daté juste après la lecture de l'horloge : récent. Au-delà d'une
        // seconde dans le futur, la valeur est incohérente.
        return -age < m_qpcFrequency;
    }
    // Évite le dépassement de age * 1000 : au-delà de 10 s, ce n'est jamais récent.
    if (age > m_qpcFrequency * 10) {
        return false;
    }
    return age * 1000 / m_qpcFrequency < SMD_STALE_MS;
}

bool FrameRingReader::TryOpen(std::int64_t nowQpc) noexcept {
    // Lecture-écriture d'abord ; en repli, lecture seule (sans case de lecteur).
    bool canWrite = true;
    HANDLE mapping = OpenFileMappingW(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, SMD_SHARED_NAME);
    if (mapping == nullptr) {
        canWrite = false;
        mapping = OpenFileMappingW(FILE_MAP_READ, FALSE, SMD_SHARED_NAME);
    }
    if (mapping == nullptr) {
        return false;   // absent : l'écrivain n'a pas encore créé l'objet
    }

    const DWORD access = canWrite ? (FILE_MAP_READ | FILE_MAP_WRITE) : FILE_MAP_READ;
    std::uint8_t* view = static_cast<std::uint8_t*>(MapViewOfFile(mapping, access, 0, 0, 0));
    if (view == nullptr) {
        CloseHandle(mapping);
        return false;
    }

    // La vue doit couvrir au moins tout le contrat.
    MEMORY_BASIC_INFORMATION info{};
    if (VirtualQuery(view, &info, sizeof(info)) == 0 || info.RegionSize < SMD_TOTAL_SIZE) {
        LOG_EVENT(LogLevel::Warning, L"shared memory is smaller than the contract; ignored");
        UnmapViewOfFile(view);
        CloseHandle(mapping);
        return false;
    }

    SmdHeader header{};
    std::memcpy(&header, view, sizeof(header));
    const HeaderCheck check = CheckHeader(header);
    if (check == HeaderCheck::Invalid) {
        LOG_EVENT(LogLevel::Warning, L"shared memory header is invalid at open; ignored");
        UnmapViewOfFile(view);
        CloseHandle(mapping);
        return false;
    }

    m_mapping = mapping;
    m_view = view;
    m_canWrite = canWrite;
    m_qpcFrequency = header.qpcFrequency > 0 ? header.qpcFrequency : m_localFrequency;

    // Tampon de copie répété : réservé à la connexion, pas à chaque image.
    if (!m_lastGood) {
        m_lastGood.reset(new (std::nothrow) std::uint8_t[SMD_FRAME_SIZE]);
    }
    m_hasLastGood = false;

    LOG_EVENT(LogLevel::Info, L"shared memory opened (%ls), writer pid %u, protocol %u.%u",
              canWrite ? L"read-write" : L"read-only",
              static_cast<unsigned>(header.writerProcessId),
              static_cast<unsigned>(header.protocolMajor), static_cast<unsigned>(header.protocolMinor));
    if (!canWrite) {
        LOG_EVENT(LogLevel::Warning, L"read-only access: no reader slot is reserved");
    }

    // L'état est fixé avant la réservation : la case reçoit le bon statut.
    m_state = (check == HeaderCheck::Incompatible) ? State::Incompatible : State::Ready;
    if (canWrite) {
        TryReserveReader(nowQpc);
    }
    return true;
}

void FrameRingReader::SetProtocolState(State state) noexcept {
    m_state = state;
    WriteReaderStatus(state == State::Incompatible ? kStatusIncompatible : kStatusOk);
}

bool FrameRingReader::TryReserveReader(std::int64_t nowQpc) noexcept {
    if (m_view == nullptr || !m_canWrite) {
        return false;
    }
    std::uint8_t* readers = m_view + SMD_OFFSET_READERS;
    const std::uint32_t myPid = static_cast<std::uint32_t>(GetCurrentProcessId());
    const std::uint32_t instance = NextInstanceId();
    const std::int64_t expiry = m_localFrequency * SMD_READER_EXPIRY_MS / 1000;

    for (std::uint32_t r = 0; r < SMD_READER_COUNT; ++r) {
        std::uint8_t* slot = readers + static_cast<std::size_t>(r) * 64u;
        auto processId = AtomicAt<std::uint32_t>(slot, 0);
        std::uint32_t observed = processId.load(std::memory_order_acquire);
        if (observed != 0) {
            // Case occupée et active : on passe. Expirée (processus planté) : on la reprend.
            const std::int64_t last = AtomicAt<std::int64_t>(slot, 8).load(std::memory_order_acquire);
            if (nowQpc - last <= expiry) {
                continue;
            }
        }
        // Une seule comparaison atomique attribue la case ; les autres échouent.
        std::uint32_t expected = observed;
        if (!processId.compare_exchange_strong(expected, myPid, std::memory_order_acq_rel,
                                               std::memory_order_acquire)) {
            continue;
        }
        AtomicAt<std::uint32_t>(slot, 4).store(instance, std::memory_order_relaxed);
        AtomicAt<std::uint16_t>(slot, 16).store(static_cast<std::uint16_t>(SMD_PROTOCOL_MAJOR), std::memory_order_relaxed);
        AtomicAt<std::uint16_t>(slot, 18).store(static_cast<std::uint16_t>(SMD_PROTOCOL_MINOR), std::memory_order_relaxed);
        AtomicAt<std::uint32_t>(slot, 24).store(kFilterVersion, std::memory_order_relaxed);
        AtomicAt<std::int64_t>(slot, 8).store(nowQpc, std::memory_order_release);
        AtomicAt<std::uint32_t>(slot, 20).store(
            m_state == State::Incompatible ? kStatusIncompatible : kStatusOk,
            std::memory_order_release);

        m_readerIndex = static_cast<std::int32_t>(r);
        m_instanceId = instance;
        m_overflowLogged = false;
        LOG_EVENT(LogLevel::Info, L"reader slot %u reserved", static_cast<unsigned>(r));
        return true;
    }

    // Table pleine : on lit sans case et on le signale dans l'en-tête.
    AtomicAt<std::uint32_t>(m_view, 80).store(1u, std::memory_order_release);
    if (!m_overflowLogged) {
        m_overflowLogged = true;
        LOG_EVENT(LogLevel::Warning, L"reader table is full; reading without a slot");
    }
    return false;
}

void FrameRingReader::ReleaseReader() noexcept {
    if (m_readerIndex < 0 || m_view == nullptr) {
        m_readerIndex = -1;
        return;
    }
    std::uint8_t* slot = m_view + SMD_OFFSET_READERS + static_cast<std::size_t>(m_readerIndex) * 64u;
    // Libération seulement si la case est toujours la nôtre (instanceId).
    if (AtomicAt<std::uint32_t>(slot, 4).load(std::memory_order_acquire) == m_instanceId) {
        std::uint32_t expected = static_cast<std::uint32_t>(GetCurrentProcessId());
        AtomicAt<std::uint32_t>(slot, 0).compare_exchange_strong(expected, 0u,
                                                                 std::memory_order_acq_rel,
                                                                 std::memory_order_acquire);
    }
    m_readerIndex = -1;
    m_instanceId = 0;
}

void FrameRingReader::WriteReaderStatus(std::uint32_t status) noexcept {
    if (m_readerIndex < 0 || m_view == nullptr) {
        return;
    }
    std::uint8_t* slot = m_view + SMD_OFFSET_READERS + static_cast<std::size_t>(m_readerIndex) * 64u;
    AtomicAt<std::uint32_t>(slot, 20).store(status, std::memory_order_release);
}

void FrameRingReader::CloseView() noexcept {
    ReleaseReader();
    if (m_view != nullptr) {
        UnmapViewOfFile(m_view);
        m_view = nullptr;
    }
    if (m_mapping != nullptr) {
        CloseHandle(m_mapping);
        m_mapping = nullptr;
    }
    m_canWrite = false;
    m_state = State::Closed;
    m_hasGeneration = false;
    m_hasLastGood = false;
}

void FrameRingReader::Release() noexcept {
    CloseView();
    m_nextOpenQpc = 0;
    m_nextReserveQpc = 0;
}

} // namespace smdcam
