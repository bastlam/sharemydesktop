// Image neutre NV12 1280x720 servie par le filtre quand aucune image n'est récente.
#pragma once

#include <windows.h>

#include <cstddef>
#include <cstdint>
#include <memory>

namespace smdcam {

class NeutralFrame {
public:
    // Module contenant la ressource IDR_NEUTRAL_NV12 (renseigné par DllMain).
    static void SetResourceModule(HMODULE module) noexcept;

    // Image neutre partagée, chargée une seule fois au premier appel.
    static const NeutralFrame& Get() noexcept;

    // Pointeur constant vers SizeBytes() octets NV12 (plan Y puis plan UV).
    const std::uint8_t* Data() const noexcept { return m_data; }
    std::size_t Size() const noexcept { return m_size; }

private:
    NeutralFrame() noexcept;

    const std::uint8_t* m_data = nullptr;
    std::size_t m_size = 0;
    std::unique_ptr<std::uint8_t[]> m_generated;   // secours : gris uni, si la ressource manque
};

} // namespace smdcam
