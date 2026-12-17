// Image neutre NV12 1280x720 servie par le filtre quand aucune image n'est récente.
#include "NeutralFrame.h"

#include "CameraLog.h"
#include "resource.h"
#include "smd_protocol.h"

#include <atomic>
#include <cstring>
#include <new>

namespace smdcam {

namespace {

// Module de la DLL, pour FindResource. Écrit une fois dans DllMain.
std::atomic<HMODULE> g_resourceModule{nullptr};

} // namespace

void NeutralFrame::SetResourceModule(HMODULE module) noexcept {
    g_resourceModule.store(module, std::memory_order_release);
}

const NeutralFrame& NeutralFrame::Get() noexcept {
    // Initialisation thread-safe du static local (une seule fois).
    static const NeutralFrame instance;
    return instance;
}

NeutralFrame::NeutralFrame() noexcept {
    const std::size_t expected = SMD_FRAME_SIZE;

    // Chargement de la ressource RCDATA, sans copie : le pointeur reste valide
    // tant que la DLL est chargée.
    HMODULE module = g_resourceModule.load(std::memory_order_acquire);
    HRSRC resource = FindResourceW(module, MAKEINTRESOURCEW(IDR_NEUTRAL_NV12), RT_RCDATA);
    if (resource != nullptr) {
        const DWORD size = SizeofResource(module, resource);
        HGLOBAL handle = LoadResource(module, resource);
        const void* data = handle ? LockResource(handle) : nullptr;
        if (data != nullptr && size == expected) {
            m_data = static_cast<const std::uint8_t*>(data);
            m_size = expected;
            return;
        }
        LOG_EVENT(LogLevel::Error, L"neutral frame resource has size %lu (expected %lu); using generated frame",
                  static_cast<unsigned long>(size), static_cast<unsigned long>(expected));
    } else {
        LOG_EVENT(LogLevel::Error, L"neutral frame resource not found (error %lu); using generated frame",
                  static_cast<unsigned long>(GetLastError()));
    }

    // Secours : gris foncé uni (Y = 16, UV = 128). Jamais de sortie vide.
    m_generated.reset(new (std::nothrow) std::uint8_t[expected]);
    if (m_generated) {
        constexpr std::size_t lumaBytes = static_cast<std::size_t>(SMD_WIDTH) * SMD_HEIGHT;
        std::memset(m_generated.get(), 16, lumaBytes);
        std::memset(m_generated.get() + lumaBytes, 128, expected - lumaBytes);
        m_data = m_generated.get();
        m_size = expected;
    }
}

} // namespace smdcam
