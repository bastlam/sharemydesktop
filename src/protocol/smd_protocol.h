/*
 * ShareMyDesktop - contrat en mémoire partagée, version 1.
 *
 * Ce fichier reproduit la section « Contrat en mémoire partagée (protocole v1) »
 * du document de conception (docs/designs/sharemydesktop.md), qui fait foi.
 * La copie C# (FrameRingLayout.cs) doit rester identique : les tests vérifient
 * les tailles et les positions des deux côtés.
 *
 * Règle : les 16 premiers octets (magic à totalSize) ne changent jamais.
 * Ne jamais modifier une position existante ; ajouter seulement dans les
 * zones réservées, et incrémenter protocolMinor.
 */
#ifndef SMD_PROTOCOL_H
#define SMD_PROTOCOL_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/* Nom de l'objet de mémoire partagée (préfixe Local\ : session de l'utilisateur). */
#define SMD_SHARED_NAME L"Local\\ShareMyDesktop.Frames.v1"

/* « SMD1 » en little-endian. */
#define SMD_MAGIC 0x31444D53u
#define SMD_PROTOCOL_MAJOR 1
#define SMD_PROTOCOL_MINOR 0

#define SMD_WIDTH 1280
#define SMD_HEIGHT 720
#define SMD_FRAME_RATE_NUM 24
#define SMD_FRAME_RATE_DEN 1
/* FourCC « NV12 ». */
#define SMD_FOURCC_NV12 0x3231564Eu

#define SMD_HEADER_SIZE 4096u
#define SMD_SLOT_COUNT 3u
#define SMD_READER_COUNT 16u
#define SMD_FRAME_SIZE 1382400u /* 1280 * 720 * 3 / 2 */
#define SMD_TOTAL_SIZE (SMD_HEADER_SIZE + SMD_SLOT_COUNT * SMD_FRAME_SIZE)

/* Seuils de l'algorithme (en millisecondes). */
#define SMD_STALE_MS 500
#define SMD_READER_EXPIRY_MS 2000
#define SMD_READERS_LOST_MS 5000

/* Pas entre deux images à 24 i/s, en unités de 100 ns. */
#define SMD_FRAME_DURATION_100NS 416667

/* Source de l'image (contentKind). */
typedef enum SmdContentKind {
    SMD_CONTENT_NEUTRAL = 0,
    SMD_CONTENT_SCREEN = 1,
    SMD_CONTENT_CAMERA = 2,
    SMD_CONTENT_IMAGE = 3,
    SMD_CONTENT_UNAVAILABLE = 4
} SmdContentKind;

/* État d'une case de lecteur (reader[r].status). */
typedef enum SmdReaderStatus {
    SMD_READER_OK = 0,
    SMD_READER_INCOMPATIBLE_VERSION = 1,
    SMD_READER_INVALID_HEADER = 2
} SmdReaderStatus;

/* En-tête : 128 octets, positions 0..127. */
typedef struct SmdHeader {
    uint32_t magic;                 /* 0  */
    uint16_t protocolMajor;         /* 4  */
    uint16_t protocolMinor;         /* 6  */
    uint32_t headerSize;            /* 8  */
    uint32_t totalSize;             /* 12 */
    uint32_t width;                 /* 16 */
    uint32_t height;                /* 20 */
    uint32_t pixelFormat;           /* 24 */
    uint32_t stride;                /* 28 */
    uint32_t frameSize;             /* 32 */
    uint32_t frameRateNumerator;    /* 36 */
    uint32_t frameRateDenominator;  /* 40 */
    uint32_t writerProcessId;       /* 44 */
    uint32_t writerGeneration;      /* 48 */
    uint32_t reserved0;             /* 52 */
    int64_t  writerHeartbeatQpc;    /* 56 : 0 = aucun battement */
    int64_t  qpcFrequency;          /* 64 */
    uint64_t latestSequence;        /* 72 : 0 = aucune image */
    uint32_t readerOverflow;        /* 80 */
    uint8_t  reserved1[44];         /* 84 .. 127 */
} SmdHeader;

/* Case d'image k (k = 0..2) : position 128 + 64·k. */
typedef struct SmdSlot {
    uint64_t seqlock;               /* +0  : impair pendant l'écriture */
    uint64_t sequence;              /* +8  */
    int64_t  timestampQpc;          /* +16 */
    uint32_t contentKind;           /* +24 : SmdContentKind */
    uint8_t  reserved[36];          /* +28 .. +63 */
} SmdSlot;

/* Case de lecteur r (r = 0..15) : position 512 + 64·r. */
typedef struct SmdReaderSlot {
    uint32_t processId;             /* +0  : 0 = libre */
    uint32_t instanceId;            /* +4  */
    int64_t  lastReadQpc;           /* +8  */
    uint16_t filterProtocolMajor;   /* +16 */
    uint16_t filterProtocolMinor;   /* +18 */
    uint32_t status;                /* +20 : SmdReaderStatus */
    uint32_t filterVersion;         /* +24 */
    uint8_t  reserved[36];          /* +28 .. +63 */
} SmdReaderSlot;

/* Positions absolues dans l'objet partagé. */
#define SMD_OFFSET_HEADER 0u
#define SMD_OFFSET_SLOTS 128u
#define SMD_OFFSET_READERS 512u
#define SMD_OFFSET_FRAMES SMD_HEADER_SIZE

#ifdef __cplusplus
} /* extern "C" */

static_assert(sizeof(SmdHeader) == 128, "SmdHeader doit faire 128 octets");
static_assert(offsetof(SmdHeader, magic) == 0, "magic");
static_assert(offsetof(SmdHeader, protocolMajor) == 4, "protocolMajor");
static_assert(offsetof(SmdHeader, totalSize) == 12, "totalSize");
static_assert(offsetof(SmdHeader, writerProcessId) == 44, "writerProcessId");
static_assert(offsetof(SmdHeader, writerGeneration) == 48, "writerGeneration");
static_assert(offsetof(SmdHeader, writerHeartbeatQpc) == 56, "writerHeartbeatQpc");
static_assert(offsetof(SmdHeader, qpcFrequency) == 64, "qpcFrequency");
static_assert(offsetof(SmdHeader, latestSequence) == 72, "latestSequence");
static_assert(offsetof(SmdHeader, readerOverflow) == 80, "readerOverflow");
static_assert(sizeof(SmdSlot) == 64, "SmdSlot doit faire 64 octets");
static_assert(offsetof(SmdSlot, sequence) == 8, "slot.sequence");
static_assert(offsetof(SmdSlot, timestampQpc) == 16, "slot.timestampQpc");
static_assert(offsetof(SmdSlot, contentKind) == 24, "slot.contentKind");
static_assert(sizeof(SmdReaderSlot) == 64, "SmdReaderSlot doit faire 64 octets");
static_assert(offsetof(SmdReaderSlot, lastReadQpc) == 8, "reader.lastReadQpc");
static_assert(offsetof(SmdReaderSlot, filterProtocolMajor) == 16, "reader.major");
static_assert(offsetof(SmdReaderSlot, status) == 20, "reader.status");
static_assert(offsetof(SmdReaderSlot, filterVersion) == 24, "reader.filterVersion");
/* Positions 320..511 : zone réservée entre les cases d'image et les lecteurs. */
static_assert(SMD_OFFSET_SLOTS + SMD_SLOT_COUNT * 64 <= SMD_OFFSET_READERS, "zone des cases d'image");
static_assert(SMD_OFFSET_READERS + SMD_READER_COUNT * 64 == 1536, "zone des lecteurs");
static_assert(SMD_TOTAL_SIZE == 4151296, "taille totale du contrat v1");
#endif

#endif /* SMD_PROTOCOL_H */
