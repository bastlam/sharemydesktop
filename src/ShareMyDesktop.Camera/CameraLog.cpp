// Journal du filtre caméra ShareMyDesktop.
#include "CameraLog.h"
#include "Version.h"

#include <windows.h>

#include <cstdarg>
#include <cstdint>
#include <cstdio>
#include <mutex>
#include <string>

namespace smdcam {

namespace {

// Taille maximale d'un fichier avant rotation : 1 Mo.
constexpr LONGLONG kMaxFileBytes = 1024LL * 1024LL;
// Un même message n'est écrit qu'une fois par minute.
constexpr ULONGLONG kRepeatIntervalMs = 60ULL * 1000ULL;
// Nombre de messages distincts suivis pour la déduplication.
constexpr size_t kTrackedMessages = 16;
// Longueur maximale d'un message formaté.
constexpr size_t kMaxMessageChars = 512;

struct TrackedMessage {
    std::uint64_t hash = 0;
    ULONGLONG lastWriteMs = 0;
    unsigned suppressed = 0;
    bool used = false;
};

struct LogState {
    std::mutex mutex;            // section critique : plusieurs fils peuvent journaliser
    HANDLE file = INVALID_HANDLE_VALUE;
    std::wstring path;           // chemin du fichier courant
    bool disabled = false;       // vrai après un échec : plus aucune écriture
    bool initialized = false;
    TrackedMessage tracked[kTrackedMessages];
};

// État global du journal, créé au premier usage.
LogState& State() {
    static LogState state;
    return state;
}

// Hachage FNV-1a d'un texte large, pour la déduplication.
std::uint64_t HashText(const wchar_t* text) {
    std::uint64_t h = 1469598103934665603ULL;
    for (const wchar_t* p = text; *p != L'\0'; ++p) {
        h ^= static_cast<std::uint64_t>(*p);
        h *= 1099511628211ULL;
    }
    return h;
}

// Crée le dossier s'il n'existe pas. Les erreurs sont ignorées ici :
// l'ouverture du fichier dira si le dossier manque.
void EnsureDirectory(const std::wstring& dir) {
    CreateDirectoryW(dir.c_str(), nullptr);
}

// Calcule le chemin du fichier journal pour ce processus.
bool ComputeLogPath(std::wstring& outPath) {
    // %LOCALAPPDATA% : dossier de données de l'utilisateur courant.
    wchar_t localAppData[MAX_PATH];
    DWORD len = GetEnvironmentVariableW(L"LOCALAPPDATA", localAppData, MAX_PATH);
    if (len == 0 || len >= MAX_PATH) {
        return false;
    }

    // Nom de l'exécutable hôte (Teams.exe, msedge.exe, ...), sans extension.
    wchar_t exePath[MAX_PATH];
    DWORD exeLen = GetModuleFileNameW(nullptr, exePath, MAX_PATH);
    std::wstring exeName = (exeLen > 0 && exeLen < MAX_PATH) ? exePath : L"unknown";
    size_t slash = exeName.find_last_of(L"\\/");
    if (slash != std::wstring::npos) {
        exeName = exeName.substr(slash + 1);
    }
    size_t dot = exeName.find_last_of(L'.');
    if (dot != std::wstring::npos) {
        exeName = exeName.substr(0, dot);
    }

    std::wstring base = localAppData;
    std::wstring appDir = base + L"\\ShareMyDesktop";
    std::wstring logDir = appDir + L"\\logs";
    EnsureDirectory(appDir);
    EnsureDirectory(logDir);

    wchar_t fileName[300];
    _snwprintf_s(fileName, _TRUNCATE, L"\\camera-%ls-%lu.log", exeName.c_str(),
                 static_cast<unsigned long>(GetCurrentProcessId()));
    outPath = logDir + fileName;
    return true;
}

// Ouvre le fichier journal en ajout. Retourne faux en cas d'échec.
bool OpenFile(LogState& st) {
    st.file = CreateFileW(st.path.c_str(), FILE_APPEND_DATA,
                          FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                          nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    return st.file != INVALID_HANDLE_VALUE;
}

// Ferme le fichier courant si ouvert.
void CloseFile(LogState& st) {
    if (st.file != INVALID_HANDLE_VALUE) {
        CloseHandle(st.file);
        st.file = INVALID_HANDLE_VALUE;
    }
}

// Écrit une chaîne UTF-8 dans le fichier. Retourne faux en cas d'échec.
bool WriteBytes(LogState& st, const std::string& bytes) {
    if (st.file == INVALID_HANDLE_VALUE) {
        return false;
    }
    DWORD written = 0;
    if (!WriteFile(st.file, bytes.data(), static_cast<DWORD>(bytes.size()), &written, nullptr)) {
        return false;
    }
    return written == bytes.size();
}

// Passe au fichier « .1 » quand le fichier courant atteint la limite.
void RotateIfNeeded(LogState& st, size_t nextBytes) {
    LARGE_INTEGER size{};
    if (st.file == INVALID_HANDLE_VALUE || !GetFileSizeEx(st.file, &size)) {
        return;
    }
    if (size.QuadPart + static_cast<LONGLONG>(nextBytes) < kMaxFileBytes) {
        return;
    }
    CloseFile(st);
    std::wstring backup = st.path + L".1";
    MoveFileExW(st.path.c_str(), backup.c_str(), MOVEFILE_REPLACE_EXISTING);
    OpenFile(st);
}

// Horodatage local suivi de l'heure QPC en millisecondes, au format
// « 2026-12-17 12:34:56.789 | qpc 123456789.012 ms ». L'heure QPC est commune à tous les
// processus : elle permet de comparer ce journal à celui de l'application.
std::string Timestamp() {
    SYSTEMTIME t{};
    GetLocalTime(&t);
    LARGE_INTEGER qpc{};
    LARGE_INTEGER freq{};
    QueryPerformanceCounter(&qpc);
    QueryPerformanceFrequency(&freq);
    const double qpcMs = freq.QuadPart > 0
        ? static_cast<double>(qpc.QuadPart) * 1000.0 / static_cast<double>(freq.QuadPart)
        : 0.0;
    char buf[64];
    std::snprintf(buf, sizeof(buf), "%04u-%02u-%02u %02u:%02u:%02u.%03u | qpc %.3f ms",
                  t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute, t.wSecond, t.wMilliseconds, qpcMs);
    return buf;
}

// Convertit un texte large en UTF-8.
std::string ToUtf8(const wchar_t* text) {
    int needed = WideCharToMultiByte(CP_UTF8, 0, text, -1, nullptr, 0, nullptr, nullptr);
    if (needed <= 1) {
        return std::string();
    }
    std::string out(static_cast<size_t>(needed - 1), '\0');
    WideCharToMultiByte(CP_UTF8, 0, text, -1, out.data(), needed, nullptr, nullptr);
    return out;
}

// Nom court du niveau, pour la ligne du journal.
const char* LevelName(LogLevel level) {
    switch (level) {
    case LogLevel::Info:    return "INFO";
    case LogLevel::Warning: return "WARN";
    case LogLevel::Error:   return "ERROR";
    }
    return "?";
}

// Initialise le journal au premier usage : chemin et première ligne.
void Initialize(LogState& st) {
    st.initialized = true;
    if (!ComputeLogPath(st.path) || !OpenFile(st)) {
        st.disabled = true;
        return;
    }
    std::string header = "[" + Timestamp() + "] [INFO] ===== ShareMyDesktop.Camera " SMD_VERSION_TEXT " log (pid " +
                         std::to_string(GetCurrentProcessId()) + ") =====\r\n";
    if (!WriteBytes(st, header)) {
        CloseFile(st);
        st.disabled = true;
    }
}

} // namespace

namespace {

// Écrit la ligne ; dedup = faux pour les changements d'état (jamais écartés).
void WriteLogV(LogLevel level, bool dedup, const wchar_t* format, va_list args) noexcept {
    try {
        // Formatage du message (borné, sans allocation).
        wchar_t message[kMaxMessageChars];
        int n = _vsnwprintf_s(message, _countof(message), _TRUNCATE, format, args);
        if (n < 0) {
            message[0] = L'\0';
        }

        LogState& st = State();
        std::lock_guard<std::mutex> lock(st.mutex);
        if (st.disabled) {
            return;
        }
        if (!st.initialized) {
            Initialize(st);
            if (st.disabled) {
                return;
            }
        }

        // Déduplication : un même message n'est écrit qu'une fois par minute.
        const std::uint64_t hash = HashText(message);
        const ULONGLONG nowMs = GetTickCount64();
        TrackedMessage* slot = nullptr;
        for (auto& t : st.tracked) {
            if (t.used && t.hash == hash) {
                slot = &t;
                break;
            }
        }
        if (slot == nullptr) {
            // Première occurrence de ce message : on prend une case libre
            // ou la plus ancienne.
            for (auto& t : st.tracked) {
                if (!t.used) {
                    slot = &t;
                    break;
                }
            }
            if (slot == nullptr) {
                slot = &st.tracked[0];
                for (auto& t : st.tracked) {
                    if (t.lastWriteMs < slot->lastWriteMs) {
                        slot = &t;
                    }
                }
            }
            *slot = TrackedMessage{};
            slot->used = true;
            slot->hash = hash;
        } else if (dedup && nowMs - slot->lastWriteMs < kRepeatIntervalMs) {
            ++slot->suppressed;
            return;
        }

        std::string line = "[" + Timestamp() + "] [" + LevelName(level) + "] " + ToUtf8(message);
        if (slot->suppressed > 0) {
            line += " (+" + std::to_string(slot->suppressed) + " repeats)";
            slot->suppressed = 0;
        }
        line += "\r\n";

        RotateIfNeeded(st, line.size());
        slot->lastWriteMs = nowMs;
        if (!WriteBytes(st, line)) {
            // Échec d'écriture : le journal se désactive sans bruit.
            CloseFile(st);
            st.disabled = true;
        }
    } catch (...) {
        // Le journal ne doit jamais faire échouer le filtre.
    }
}

} // namespace

void WriteLog(LogLevel level, const wchar_t* format, ...) noexcept {
    va_list args;
    va_start(args, format);
    WriteLogV(level, true, format, args);
    va_end(args);
}

void WriteLogTransition(LogLevel level, const wchar_t* format, ...) noexcept {
    va_list args;
    va_start(args, format);
    WriteLogV(level, false, format, args);
    va_end(args);
}

} // namespace smdcam
