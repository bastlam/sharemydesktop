// Journal du filtre caméra ShareMyDesktop.
#pragma once

namespace smdcam {

enum class LogLevel { Info, Warning, Error };

// Écrit une ligne dans le journal du processus hôte.
// Ne lève jamais d'exception. Le format est un format wprintf.
// Fichier : %LOCALAPPDATA%\ShareMyDesktop\logs\camera-<exe>-<pid>.log
// Ne pas appeler à chaque image : seulement sur les changements d'état.
void WriteLog(LogLevel level, const wchar_t* format, ...) noexcept;

// Comme WriteLog, mais jamais dédupliqué : pour les changements d'état (image réelle ↔
// image neutre), qui servent à mesurer les délais du plan de vérification.
void WriteLogTransition(LogLevel level, const wchar_t* format, ...) noexcept;

} // namespace smdcam

// Macro d'usage courant, par exemple : LOG_EVENT(LogLevel::Info, L"ouvert : %u", n);
#define LOG_EVENT(level, ...) ::smdcam::WriteLog((level), __VA_ARGS__)
#define LOG_TRANSITION(level, ...) ::smdcam::WriteLogTransition((level), __VA_ARGS__)
