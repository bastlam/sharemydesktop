// Dérivé de tshino/softcam (MIT), modifié pour ShareMyDesktop.
// Voir LICENSE-softcam.txt.
#pragma once

#include <guiddef.h>

// Identité du filtre caméra.
//
// ATTENTION : ne jamais changer le CLSID ni le nom affiché ci-dessous.
// Teams (et les autres applications) mémorisent la caméra choisie par son nom
// et son identifiant : les modifier ferait disparaître le choix de
// l'utilisateur et créerait une caméra « fantôme » dans les listes.
//
// CLSID généré une fois pour toutes (ne pas réutiliser celui de Softcam).
inline constexpr GUID CLSID_ShareMyDesktopCamera =
    { 0x51d472d9, 0x7758, 0x4006, { 0xa8, 0x4b, 0x00, 0x9b, 0x93, 0xf9, 0x91, 0xcb } };

// Nom affiché dans la liste des caméras et nom de l'objet filtre.
inline constexpr wchar_t kCameraFilterName[] = L"ShareMyDesktop";
