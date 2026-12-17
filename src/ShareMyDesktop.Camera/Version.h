// Version du filtre caméra. Les numéros viennent de Directory.Build.props (SmdVersion*),
// passés par le projet en macros SMD_VERSION_* : ne pas les écrire ici.
#pragma once

#if !defined(SMD_VERSION_MAJOR) || !defined(SMD_VERSION_MINOR) || !defined(SMD_VERSION_PATCH)
#error "SMD_VERSION_MAJOR/MINOR/PATCH must come from Directory.Build.props (build through the solution)."
#endif

#define SMD_VERSION_STR2(x) #x
#define SMD_VERSION_STR(x) SMD_VERSION_STR2(x)

// « 1.0.0 », pour le journal.
#define SMD_VERSION_TEXT SMD_VERSION_STR(SMD_VERSION_MAJOR) "." SMD_VERSION_STR(SMD_VERSION_MINOR) "." SMD_VERSION_STR(SMD_VERSION_PATCH)

// « 1.0.0.0 », pour la ressource de version.
#define SMD_VERSION_TEXT4 SMD_VERSION_TEXT ".0"

// Version écrite dans la case de lecteur (filterVersion) : 0x00MMmmpp.
#define SMD_VERSION_PACKED ((SMD_VERSION_MAJOR << 16) | (SMD_VERSION_MINOR << 8) | SMD_VERSION_PATCH)
