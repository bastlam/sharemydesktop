# ShareMyDesktop shared-memory protocol v1

English copy of the section "Contrat en mémoire partagée (protocole v1)" of the design document
([designs/sharemydesktop.md](designs/sharemydesktop.md)), which is authoritative. The C header
[`src/protocol/smd_protocol.h`](../src/protocol/smd_protocol.h) and the C# copy
`src/ShareMyDesktop.Core/Protocol/FrameRingLayout.cs` reproduce it; `ProtocolLayoutTests` checks that both agree.
This document is the reference for a future Media Foundation virtual camera reading the same ring.

## Object

* **Name**: `Local\ShareMyDesktop.Frames.v1` (session-local).
* **Security**: created by the application with SDDL `D:P(A;;GA;;;<user SID>)(A;;GA;;;SY)`, default medium
  integrity. Other users cannot open it.
* **Lifetime**: the application opens the object if it exists, otherwise creates it (fixed size
  `SMD_TOTAL_SIZE`). When it already exists (a filter keeps it open), the application checks `magic`,
  `protocolMajor` and the size, then resets in this order: `writerHeartbeatQpc = 0`, every slot seqlock = 0,
  `latestSequence = 0`, `writerGeneration += 1`, new `writerProcessId`. The first heartbeat is written only
  after the first published frame. Single instance is enforced by the mutex `Local\ShareMyDesktop.App`.
* **Readers never create the object.** When it is missing they serve their built-in neutral frame and retry
  at most once per second. When `writerGeneration` changes they drop the copy in progress and re-read
  `latestSequence`. On an inconsistent header they close and reopen at most once per second.

## Layout

Little-endian, naturally aligned, 4096-byte header. Total size = 4096 + 3 × 1 382 400 = **4 151 296** bytes.

| Offset | Size | Field | Value / role |
| --- | --- | --- | --- |
| 0 | 4 | `magic` | 0x31444D53 ("SMD1") |
| 4 | 2 | `protocolMajor` | 1 |
| 6 | 2 | `protocolMinor` | 0 |
| 8 | 4 | `headerSize` | 4096 |
| 12 | 4 | `totalSize` | 4 151 296 |
| 16 | 4 | `width` | 1280 |
| 20 | 4 | `height` | 720 |
| 24 | 4 | `pixelFormat` | 0x3231564E (FourCC "NV12") |
| 28 | 4 | `stride` | 1280 (Y and UV planes) |
| 32 | 4 | `frameSize` | 1 382 400 |
| 36 | 4 | `frameRateNumerator` | 24 |
| 40 | 4 | `frameRateDenominator` | 1 |
| 44 | 4 | `writerProcessId` | application PID |
| 48 | 4 | `writerGeneration` | +1 at each application start |
| 52 | 4 | reserved | 0 |
| 56 | 8 | `writerHeartbeatQpc` | QPC of the last loop turn; 0 = none |
| 64 | 8 | `qpcFrequency` | `QueryPerformanceFrequency` |
| 72 | 8 | `latestSequence` | 0 = no frame; n ≥ 1 otherwise |
| 80 | 4 | `readerOverflow` | 1 if a reader found no free slot |
| 84 | 44 | reserved | 0 |
| 128 + 64·k | 64 | `slot[k]`, k = 0..2 | +0 `seqlock` u64, +8 `sequence` u64, +16 `timestampQpc` i64, +24 `contentKind` u32 |
| 320 | 192 | reserved | 0 |
| 512 + 64·r | 64 | `reader[r]`, r = 0..15 | +0 `processId` u32, +4 `instanceId` u32, +8 `lastReadQpc` i64, +16 `filterProtocolMajor` u16, +18 `filterProtocolMinor` u16, +20 `status` u32 (0 OK, 1 incompatible version, 2 invalid header), +24 `filterVersion` u32 |
| 1536 | 2560 | reserved | 0 |
| 4096 + 1 382 400·k | 1 382 400 | `frame[k]` | Y plane 1280×720, then interleaved UV plane 1280×360 |

`contentKind`: 0 Neutral, 1 Screen, 2 Camera, 3 Image, 4 Unavailable. Colour: BT.709, limited range.

## Algorithms

* **Write** (single writer thread): n = `latestSequence` + 1, slot k = n mod 3 (never the last published one).
  `seqlock[k] += 1` (odd, interlocked); write pixels; write `sequence`, `timestampQpc`, `contentKind`;
  `seqlock[k] += 1` (even, interlocked, full fence); `latestSequence = n` (interlocked exchange).
  `writerHeartbeatQpc` is written at every loop turn. No lock is shared between processes.
* **Read**: n = acquire-load `latestSequence`; n = 0 → neutral frame. k = n mod 3; s1 = acquire-load
  `seqlock[k]`; odd → retry; copy; read fence; s2 = `seqlock[k]`. Valid when s1 = s2 and `sequence[k]` = n.
  At most 2 attempts, otherwise the last valid copy if still fresh, else the neutral frame.
* **Fresh frame**: `writerHeartbeatQpc` ≠ 0 and younger than **500 ms**. Otherwise, or when the header is
  missing, invalid or of an unknown major version, the reader serves its built-in neutral frame.
  The reader reads its own QPC clock *after* loading `writerHeartbeatQpc`, so the age is never negative.
  Writer and reader both run at 24 fps on the same clock: with a clock read taken before the load, the
  heartbeat is regularly a few microseconds "in the future", and treating that as stale makes the camera
  flicker to the neutral frame for one frame. A heartbeat less than 1 s in the future counts as fresh.
* **Opening**: try `FILE_MAP_READ | FILE_MAP_WRITE`, then `FILE_MAP_READ` (read-only readers take no
  reader slot). `VirtualQuery` must report at least `SMD_TOTAL_SIZE` and the header must be valid.
* **Readers**: each reader instance reserves a slot by compare-exchange on `processId` (0 = free) and writes
  an `instanceId`. It updates `lastReadQpc` at every frame. A reader is active when `lastReadQpc` is younger
  than **2 s**; abandoned slots expire by themselves. Full table: read without a slot and set
  `readerOverflow = 1` (the application then shows "unknown number of readers"). A reader without a slot
  retries once per second and sets the flag again at each failure; the writer reads and clears it once per
  second and treats it as active for 3 s after seeing it. A reader releases its slot when its stream stops.
  A reader with an incompatible major version still reserves and refreshes its slot (`status = 1`).
* **Writer shutdown**: before closing, the writer publishes the neutral frame, then sets
  `writerHeartbeatQpc = 0` so that readers switch to their built-in neutral frame at once.
* **Versions**: the first 16 bytes never change. A new `protocolMajor` breaks compatibility: the reader
  serves its neutral frame and writes `status = 1`. A new `protocolMinor` only adds fields in reserved
  areas; both sides ignore what they do not know.

## Thresholds

| Constant | Value |
| --- | --- |
| `SMD_STALE_MS` | 500 |
| `SMD_READER_EXPIRY_MS` | 2000 |
| `SMD_READERS_LOST_MS` | 5000 (application rule: screen → neutral after 5 s without any reader) |
