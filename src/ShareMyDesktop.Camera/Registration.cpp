// Dérivé de tshino/softcam (MIT), modifié pour ShareMyDesktop.
// Voir LICENSE-softcam.txt. Enregistrement COM et DirectShow du filtre.
#include <streams.h>

#include "CameraIds.h"
#include "CameraLog.h"
#include "DShowSource.h"

namespace {

// Types média déclarés dans le registre (un seul : vidéo).
const AMOVIESETUP_MEDIATYPE s_pinTypes[] =
{
    {
        &MEDIATYPE_Video,       // type majeur
        &MEDIASUBTYPE_NULL      // sous-type quelconque
    }
};

// Une broche de sortie, non rendue.
const AMOVIESETUP_PIN s_pins[] =
{
    {
        const_cast<LPWSTR>(L"Output"),  // nom de la broche
        FALSE,                          // non rendue
        TRUE,                           // sortie
        FALSE,                          // ne peut pas être absente
        FALSE,                          // une seule instance
        &CLSID_NULL,                    // ne se connecte pas à un filtre donné
        NULL,                           // ... ni à une broche donnée
        1,                              // nombre de types
        s_pinTypes
    }
};

const REGFILTER2 s_regFilter2 =
{
    1,                      // version
    MERIT_DO_NOT_USE,       // pas de sélection automatique par le graphe
    1,                      // nombre de broches
    s_pins
};

// Fabrique appelée par COM pour créer une instance du filtre.
CUnknown* WINAPI CreateShareMyDesktopCameraInstance(LPUNKNOWN lpunk, HRESULT* phr) {
    return smdcam::SmdSource::CreateInstance(lpunk, CLSID_ShareMyDesktopCamera, phr);
}

} // namespace

// Table des objets COM de cette DLL (lue par DllGetClassObject des BaseClasses).
CFactoryTemplate g_Templates[] =
{
    {
        kCameraFilterName,                      // nom affiché
        &CLSID_ShareMyDesktopCamera,            // CLSID fixe
        &CreateShareMyDesktopCameraInstance,
        nullptr,
        nullptr
    }
};
int g_cTemplates = sizeof(g_Templates) / sizeof(g_Templates[0]);

STDAPI DllRegisterServer() {
    HRESULT hr = AMovieDllRegisterServer2(TRUE);
    if (FAILED(hr)) {
        LOG_EVENT(smdcam::LogLevel::Error, L"AMovieDllRegisterServer2 failed (0x%08X)", static_cast<unsigned>(hr));
        return hr;
    }
    hr = CoInitialize(nullptr);
    if (FAILED(hr)) {
        return hr;
    }
    do {
        IFilterMapper2* pFM2 = nullptr;
        hr = CoCreateInstance(CLSID_FilterMapper2, nullptr, CLSCTX_INPROC_SERVER,
                              IID_IFilterMapper2, reinterpret_cast<void**>(&pFM2));
        if (FAILED(hr)) {
            break;
        }
        // Retire l'éventuelle inscription précédente, puis inscrit le filtre
        // dans la catégorie des caméras (périphériques d'entrée vidéo).
        pFM2->UnregisterFilter(&CLSID_VideoInputDeviceCategory, 0, CLSID_ShareMyDesktopCamera);
        hr = pFM2->RegisterFilter(CLSID_ShareMyDesktopCamera, kCameraFilterName, 0,
                                  &CLSID_VideoInputDeviceCategory, kCameraFilterName,
                                  &s_regFilter2);
        pFM2->Release();
    } while (0);
    CoFreeUnusedLibraries();
    CoUninitialize();
    LOG_EVENT(smdcam::LogLevel::Info, L"DllRegisterServer result 0x%08X", static_cast<unsigned>(hr));
    return hr;
}

STDAPI DllUnregisterServer() {
    HRESULT hr = AMovieDllRegisterServer2(FALSE);
    if (FAILED(hr)) {
        return hr;
    }
    hr = CoInitialize(nullptr);
    if (FAILED(hr)) {
        return hr;
    }
    do {
        IFilterMapper2* pFM2 = nullptr;
        hr = CoCreateInstance(CLSID_FilterMapper2, nullptr, CLSCTX_INPROC_SERVER,
                              IID_IFilterMapper2, reinterpret_cast<void**>(&pFM2));
        if (FAILED(hr)) {
            break;
        }
        hr = pFM2->UnregisterFilter(&CLSID_VideoInputDeviceCategory, kCameraFilterName,
                                    CLSID_ShareMyDesktopCamera);
        pFM2->Release();
    } while (0);
    CoFreeUnusedLibraries();
    CoUninitialize();
    LOG_EVENT(smdcam::LogLevel::Info, L"DllUnregisterServer result 0x%08X", static_cast<unsigned>(hr));
    return hr;
}
