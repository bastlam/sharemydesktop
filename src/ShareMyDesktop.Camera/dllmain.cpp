// Dérivé de tshino/softcam (MIT), modifié pour ShareMyDesktop.
// Voir LICENSE-softcam.txt. Point d'entrée de la DLL.
#include <windows.h>

#include "NeutralFrame.h"

// Point d'entrée des DirectShow BaseClasses (dllentry.cpp).
extern "C" BOOL WINAPI DllEntryPoint(HINSTANCE, ULONG, LPVOID);

extern "C" BOOL APIENTRY DllMain(HINSTANCE hModule, DWORD dwReason, LPVOID lpReserved) {
    if (dwReason == DLL_PROCESS_ATTACH) {
        // La ressource de l'image neutre est lue dans cette DLL.
        smdcam::NeutralFrame::SetResourceModule(hModule);
    }
    return DllEntryPoint(hModule, dwReason, lpReserved);
}
