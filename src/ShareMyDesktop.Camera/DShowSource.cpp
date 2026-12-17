// Dérivé de tshino/softcam (MIT), modifié pour ShareMyDesktop.
// Voir LICENSE-softcam.txt. Le protocole d'émission de Softcam est remplacé
// par la lecture de l'anneau de mémoire partagée (FrameRingReader).
#include "DShowSource.h"

#include "CameraIds.h"
#include "CameraLog.h"
#include "NeutralFrame.h"
#include "smd_protocol.h"

#include <algorithm>
#include <cstring>
#include <new>

namespace smdcam {

namespace {

// Une unité de temps DirectShow (100 ns) par seconde.
constexpr std::int64_t kHnsPerSecond = 10000000;
// Pas entre deux images en unités de 100 ns : 416 667 (24 i/s).
constexpr std::int64_t kFrameDurationHns = SMD_FRAME_DURATION_100NS;

// Convertit une durée en unités de 100 ns en ticks QPC, sans dépassement.
std::int64_t HnsToTicks(std::int64_t hns, std::int64_t freq) noexcept {
    return hns / kHnsPerSecond * freq + (hns % kHnsPerSecond) * freq / kHnsPerSecond;
}

// Convertit des ticks QPC en unités de 100 ns, sans dépassement.
std::int64_t TicksToHns(std::int64_t ticks, std::int64_t freq) noexcept {
    return ticks / freq * kHnsPerSecond + (ticks % freq) * kHnsPerSecond / freq;
}

std::int64_t QpcNow() noexcept {
    LARGE_INTEGER value{};
    QueryPerformanceCounter(&value);
    return value.QuadPart;
}

std::int64_t QpcFrequency() noexcept {
    LARGE_INTEGER value{};
    if (QueryPerformanceFrequency(&value) && value.QuadPart > 0) {
        return value.QuadPart;
    }
    return kHnsPerSecond;
}

// Attend jusqu'à targetQpc. Avec la minuterie haute résolution (précision ~0,5 ms, sans
// modifier la résolution globale de Windows) ; sans elle, Sleep (précision ~15,6 ms).
// La cadence suit l'horloge QPC et non l'horloge de référence du graphe : certains hôtes
// (navigateurs) n'en fournissent pas, et les horodatages restent en temps de flux.
void WaitUntil(std::int64_t targetQpc, std::int64_t freq, HANDLE timer) noexcept {
    for (;;) {
        const std::int64_t now = QpcNow();
        if (now >= targetQpc) {
            return;
        }
        const std::int64_t remainingTicks = targetQpc - now;
        if (timer != nullptr) {
            LARGE_INTEGER due{};
            due.QuadPart = -std::max<std::int64_t>(TicksToHns(remainingTicks, freq), 1);   // relatif, en 100 ns
            if (SetWaitableTimer(timer, &due, 0, nullptr, nullptr, FALSE) &&
                WaitForSingleObject(timer, INFINITE) == WAIT_OBJECT_0) {
                continue;
            }
        }
        const std::int64_t remainingMs = remainingTicks * 1000 / freq;
        const DWORD sleepMs = remainingMs > 2 ? static_cast<DWORD>(remainingMs - 1) : 1u;
        Sleep(sleepMs);
    }
}

// Sous-type I420 (FourCC « I420 ») : absent de uuids.h.
const GUID kSubtypeI420 = {0x30323449, 0x0000, 0x0010, {0x80, 0x00, 0x00, 0xAA, 0x00, 0x38, 0x9B, 0x71}};

// Formats proposés, tous en 1280x720 à 24 i/s. NV12 est le format de l'anneau ; YUY2 et
// I420 sont convertis dans le filtre pour les hôtes qui ne connaissent pas NV12
// (plan B du jalon 1 : la pile DirectShow de Chrome n'accepte qu'une liste fixe de formats).
struct OutputFormat {
    const GUID* subtype;
    DWORD fourcc;
    WORD bitCount;
    DWORD frameSize;
    const wchar_t* name;
};

constexpr DWORD kYuy2Size = static_cast<DWORD>(SMD_WIDTH) * SMD_HEIGHT * 2u;

const OutputFormat kFormats[kFormatCount] = {
    {&MEDIASUBTYPE_NV12, MAKEFOURCC('N', 'V', '1', '2'), 12, SMD_FRAME_SIZE, L"NV12"},
    {&MEDIASUBTYPE_YUY2, MAKEFOURCC('Y', 'U', 'Y', '2'), 16, kYuy2Size, L"YUY2"},
    {&kSubtypeI420, MAKEFOURCC('I', '4', '2', '0'), 12, SMD_FRAME_SIZE, L"I420"},
};

// Indice du format proposé qui correspond au type média, ou -1. La cadence demandée
// n'est pas vérifiée (les hôtes arrondissent 1/24 s à 416 666) : le filtre garde 24 i/s.
int FindFormat(const AM_MEDIA_TYPE& mt) noexcept {
    if (mt.majortype != MEDIATYPE_Video || mt.formattype != FORMAT_VideoInfo ||
        mt.pbFormat == nullptr || mt.cbFormat < sizeof(VIDEOINFOHEADER)) {
        return -1;
    }
    const auto* vih = reinterpret_cast<const VIDEOINFOHEADER*>(mt.pbFormat);
    const BITMAPINFOHEADER& bmi = vih->bmiHeader;
    if (bmi.biWidth != SMD_WIDTH || (bmi.biHeight != SMD_HEIGHT && bmi.biHeight != -SMD_HEIGHT)) {
        return -1;
    }
    for (int i = 0; i < kFormatCount; ++i) {
        if (mt.subtype == *kFormats[i].subtype) {
            return i;
        }
    }
    return -1;
}

// Remplit pmt avec le format d'indice index (1280x720, 24 i/s).
HRESULT BuildMediaType(int index, CMediaType* pmt) {
    const OutputFormat& f = kFormats[index];
    auto* vih = reinterpret_cast<VIDEOINFOHEADER*>(pmt->AllocFormatBuffer(sizeof(VIDEOINFOHEADER)));
    if (vih == nullptr) {
        return E_OUTOFMEMORY;
    }
    std::memset(vih, 0, sizeof(*vih));
    vih->dwBitRate = f.frameSize * 8u * SMD_FRAME_RATE_NUM;
    vih->AvgTimePerFrame = kFrameDurationHns;
    vih->bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    vih->bmiHeader.biWidth = SMD_WIDTH;
    vih->bmiHeader.biHeight = SMD_HEIGHT;
    vih->bmiHeader.biPlanes = 1;
    vih->bmiHeader.biBitCount = f.bitCount;
    vih->bmiHeader.biCompression = f.fourcc;
    vih->bmiHeader.biSizeImage = f.frameSize;

    pmt->SetType(&MEDIATYPE_Video);
    pmt->SetSubtype(f.subtype);
    pmt->SetFormatType(&FORMAT_VideoInfo);
    pmt->SetTemporalCompression(FALSE);
    pmt->SetSampleSize(f.frameSize);
    pmt->bFixedSizeSamples = TRUE;
    return S_OK;
}

// NV12 → YUY2 : chroma de la paire de lignes répétée sur chaque ligne.
void Nv12ToYuy2(const std::uint8_t* src, std::uint8_t* dst) noexcept {
    const std::uint8_t* uvPlane = src + static_cast<std::size_t>(SMD_WIDTH) * SMD_HEIGHT;
    for (int y = 0; y < SMD_HEIGHT; ++y) {
        const std::uint8_t* luma = src + static_cast<std::size_t>(y) * SMD_WIDTH;
        const std::uint8_t* uv = uvPlane + static_cast<std::size_t>(y / 2) * SMD_WIDTH;
        std::uint8_t* out = dst + static_cast<std::size_t>(y) * SMD_WIDTH * 2u;
        for (int x = 0; x < SMD_WIDTH; x += 2) {
            out[0] = luma[x];
            out[1] = uv[x];
            out[2] = luma[x + 1];
            out[3] = uv[x + 1];
            out += 4;
        }
    }
}

// NV12 → I420 : plan Y copié, plan UV entrelacé séparé en plans U puis V.
void Nv12ToI420(const std::uint8_t* src, std::uint8_t* dst) noexcept {
    constexpr std::size_t lumaBytes = static_cast<std::size_t>(SMD_WIDTH) * SMD_HEIGHT;
    constexpr std::size_t chromaBytes = lumaBytes / 4u;
    std::memcpy(dst, src, lumaBytes);
    const std::uint8_t* uv = src + lumaBytes;
    std::uint8_t* u = dst + lumaBytes;
    std::uint8_t* v = u + chromaBytes;
    for (std::size_t i = 0; i < chromaBytes; ++i) {
        u[i] = uv[2 * i];
        v[i] = uv[2 * i + 1];
    }
}

// Remplit les capacités de flux (VIDEO_STREAM_CONFIG_CAPS), identiques pour tous les formats.
void FillStreamCaps(VIDEO_STREAM_CONFIG_CAPS* scc, DWORD bitRate) noexcept {
    std::memset(scc, 0, sizeof(*scc));
    scc->guid = FORMAT_VideoInfo;
    scc->InputSize = SIZE{SMD_WIDTH, SMD_HEIGHT};
    scc->MinCroppingSize = SIZE{SMD_WIDTH, SMD_HEIGHT};
    scc->MaxCroppingSize = SIZE{SMD_WIDTH, SMD_HEIGHT};
    scc->CropGranularityX = 1;
    scc->CropGranularityY = 1;
    scc->CropAlignX = 1;
    scc->CropAlignY = 1;
    scc->MinOutputSize = SIZE{SMD_WIDTH, SMD_HEIGHT};
    scc->MaxOutputSize = SIZE{SMD_WIDTH, SMD_HEIGHT};
    scc->OutputGranularityX = 1;
    scc->OutputGranularityY = 1;
    scc->MinFrameInterval = kFrameDurationHns;
    scc->MaxFrameInterval = kFrameDurationHns;
    scc->MinBitsPerSecond = static_cast<LONG>(bitRate);
    scc->MaxBitsPerSecond = static_cast<LONG>(bitRate);
}

// Libellé d'état pour le journal (en anglais).
const wchar_t* StateName(int state) noexcept {
    switch (state) {
    case static_cast<int>(FrameStatus::Fresh):               return L"live frame";
    case static_cast<int>(FrameStatus::Stale):               return L"neutral frame (no recent heartbeat)";
    case static_cast<int>(FrameStatus::NotConnected):        return L"neutral frame (no shared memory, or no frame published yet)";
    case static_cast<int>(FrameStatus::IncompatibleVersion): return L"neutral frame (incompatible protocol version)";
    case static_cast<int>(FrameStatus::InvalidHeader):       return L"neutral frame (invalid shared memory header)";
    default:                                                 return L"unknown state";
    }
}

// Remplit une image NV12 grise uniforme (secours extrême si NeutralFrame est vide).
void FillGreyFrame(std::uint8_t* data, std::size_t size) noexcept {
    constexpr std::size_t lumaBytes = static_cast<std::size_t>(SMD_WIDTH) * SMD_HEIGHT;
    std::memset(data, 16, lumaBytes < size ? lumaBytes : size);
    if (size > lumaBytes) {
        std::memset(data + lumaBytes, 128, size - lumaBytes);
    }
}

} // namespace

// ---------------------------------------------------------------------------
// SmdSource (filtre)
// ---------------------------------------------------------------------------

// Point d'entrée de la fabrique COM : aucune exception ne doit remonter vers l'hôte.
CUnknown* SmdSource::CreateInstance(LPUNKNOWN lpunk, const GUID& clsid, HRESULT* phr) {
    try {
        LOG_EVENT(LogLevel::Info, L"filter instance created");
        auto* filter = new (std::nothrow) SmdSource(lpunk, clsid, phr);
        if (filter == nullptr && phr != nullptr) {
            *phr = E_OUTOFMEMORY;
        }
        return filter;
    } catch (...) {
        if (phr != nullptr) {
            *phr = E_OUTOFMEMORY;
        }
        return nullptr;
    }
}

SmdSource::SmdSource(LPUNKNOWN lpunk, const GUID& clsid, HRESULT* phr)
    : CSource(NAME("ShareMyDesktop"), lpunk, clsid, phr) {
    // Le constructeur de la broche l'enregistre auprès du filtre (CSource::AddPin).
    if (new (std::nothrow) SmdSourceStream(phr, this, L"Output") == nullptr && phr != nullptr) {
        *phr = E_OUTOFMEMORY;
    }
}

STDMETHODIMP SmdSource::NonDelegatingQueryInterface(REFIID riid, __deref_out void** ppv) {
    if (riid == IID_IAMStreamConfig) {
        return GetInterface(static_cast<IAMStreamConfig*>(this), ppv);
    }
    return CSource::NonDelegatingQueryInterface(riid, ppv);
}

// IAMStreamConfig::SetFormat : l'hôte choisit un des formats proposés avant la connexion ;
// il est ensuite proposé en premier par la broche.
HRESULT SmdSource::SetFormat(AM_MEDIA_TYPE* mt) {
    try {
        CheckPointer(mt, E_POINTER);
        const int index = FindFormat(*mt);
        if (index < 0) {
            LOG_EVENT(LogLevel::Warning, L"SetFormat refused an unsupported media type");
            return VFW_E_INVALIDMEDIATYPE;
        }
        m_preferredFormat = index;
        LOG_EVENT(LogLevel::Info, L"SetFormat: host selected %ls", kFormats[index].name);
        return S_OK;
    } catch (...) {
        return E_FAIL;   // aucune exception vers l'hôte
    }
}

HRESULT SmdSource::GetFormat(AM_MEDIA_TYPE** outMt) {
    try {
        CheckPointer(outMt, E_POINTER);
        CMediaType mt;
        HRESULT hr = BuildMediaType(m_preferredFormat, &mt);
        if (FAILED(hr)) {
            return hr;
        }
        *outMt = CreateMediaType(&mt);
        return *outMt ? S_OK : E_OUTOFMEMORY;
    } catch (...) {
        return E_FAIL;   // aucune exception vers l'hôte
    }
}

HRESULT SmdSource::GetNumberOfCapabilities(int* outCount, int* outSize) {
    CheckPointer(outCount, E_POINTER);
    CheckPointer(outSize, E_POINTER);
    *outCount = kFormatCount;
    *outSize = sizeof(VIDEO_STREAM_CONFIG_CAPS);
    LOG_EVENT(LogLevel::Info, L"host queried stream capabilities (%d formats)", kFormatCount);
    return S_OK;
}

HRESULT SmdSource::GetStreamCaps(int index, AM_MEDIA_TYPE** outMt, BYTE* outScc) {
    try {
        CheckPointer(outMt, E_POINTER);
        CheckPointer(outScc, E_POINTER);
        if (index < 0 || index >= kFormatCount) {
            return S_FALSE;
        }
        CMediaType mt;
        HRESULT hr = BuildMediaType(index, &mt);
        if (FAILED(hr)) {
            return hr;
        }
        *outMt = CreateMediaType(&mt);
        if (*outMt == nullptr) {
            return E_OUTOFMEMORY;
        }
        FillStreamCaps(reinterpret_cast<VIDEO_STREAM_CONFIG_CAPS*>(outScc), kFormats[index].frameSize * 8u * SMD_FRAME_RATE_NUM);
        return S_OK;
    } catch (...) {
        return E_FAIL;   // aucune exception vers l'hôte
    }
}

int SmdSource::PreferredFormat() const noexcept {
    return m_preferredFormat;
}

// ---------------------------------------------------------------------------
// SmdSourceStream (broche de sortie)
// ---------------------------------------------------------------------------

SmdSourceStream::SmdSourceStream(HRESULT* phr, SmdSource* parent, LPCWSTR pinName)
    : CSourceStream(NAME("ShareMyDesktop Stream"), phr, parent, pinName) {
}

SmdSourceStream::~SmdSourceStream() {
    m_reader.Release();
    if (m_timer != nullptr) {
        CloseHandle(m_timer);
    }
}

STDMETHODIMP SmdSourceStream::NonDelegatingQueryInterface(REFIID riid, __deref_out void** ppv) {
    if (riid == IID_IKsPropertySet) {
        return GetInterface(static_cast<IKsPropertySet*>(this), ppv);
    }
    if (riid == IID_IAMStreamConfig) {
        return GetInterface(static_cast<IAMStreamConfig*>(this), ppv);
    }
    return CSourceStream::NonDelegatingQueryInterface(riid, ppv);
}

STDMETHODIMP SmdSourceStream::Notify(IBaseFilter*, Quality) {
    // Pas de rattrapage ni de changement de rythme : la cadence est fixe.
    return S_OK;
}

HRESULT SmdSourceStream::CheckMediaType(const CMediaType* pMediaType) {
    CheckPointer(pMediaType, E_POINTER);
    return FindFormat(*pMediaType) >= 0 ? S_OK : E_FAIL;
}

// Liste des types : le format choisi par SetFormat d'abord, puis les autres dans l'ordre.
HRESULT SmdSourceStream::GetMediaType(int iPosition, CMediaType* pMediaType) {
    try {
        CheckPointer(pMediaType, E_POINTER);
        if (iPosition < 0) {
            return E_INVALIDARG;
        }
        if (iPosition >= kFormatCount) {
            return VFW_S_NO_MORE_ITEMS;
        }
        const int preferred = getParent()->PreferredFormat();
        int index = iPosition == 0 ? preferred : iPosition - (iPosition <= preferred ? 1 : 0);
        return BuildMediaType(index, pMediaType);
    } catch (...) {
        return E_FAIL;   // aucune exception vers l'hôte
    }
}

HRESULT SmdSourceStream::GetMediaType(CMediaType* pMediaType) {
    return GetMediaType(0, pMediaType);
}

// Type retenu à la connexion : détermine la conversion faite dans FillBuffer.
HRESULT SmdSourceStream::SetMediaType(const CMediaType* pMediaType) {
    try {
        CheckPointer(pMediaType, E_POINTER);
        const int index = FindFormat(*pMediaType);
        if (index < 0) {
            return VFW_E_INVALIDMEDIATYPE;
        }
        HRESULT hr = CSourceStream::SetMediaType(pMediaType);
        if (SUCCEEDED(hr)) {
            m_activeFormat = index;
            LOG_EVENT(LogLevel::Info, L"connected with media type %ls", kFormats[index].name);
        }
        return hr;
    } catch (...) {
        return E_FAIL;   // aucune exception vers l'hôte
    }
}

HRESULT SmdSourceStream::DecideBufferSize(IMemAllocator* pAlloc, ALLOCATOR_PROPERTIES* pProperties) {
    try {
        CheckPointer(pAlloc, E_POINTER);
        CheckPointer(pProperties, E_POINTER);

        CAutoLock lock(m_pFilter->pStateLock());
        pProperties->cBuffers = 1;
        pProperties->cbBuffer = static_cast<long>(kFormats[m_activeFormat].frameSize);
        pProperties->cbAlign = 1;
        pProperties->cbPrefix = 0;

        ALLOCATOR_PROPERTIES actual{};
        HRESULT hr = pAlloc->SetProperties(pProperties, &actual);
        if (FAILED(hr)) {
            LOG_EVENT(LogLevel::Error, L"SetProperties failed (0x%08X)", static_cast<unsigned>(hr));
            return hr;
        }
        if (actual.cBuffers < 1 || actual.cbBuffer < pProperties->cbBuffer) {
            LOG_EVENT(LogLevel::Error, L"allocator gave a buffer too small");
            return E_FAIL;
        }
        return S_OK;
    } catch (...) {
        return E_FAIL;   // aucune exception vers l'hôte
    }
}

HRESULT SmdSourceStream::OnThreadCreate() {
    try {
        // Nouveau flux : l'horloge repart de zéro.
        m_frameIndex = 0;
        m_startQpc = QpcNow();
        m_qpcFrequency = QpcFrequency();
        m_lastReportedState = -1;
        // Minuterie haute résolution du fil de flux (Windows 10 1803 et plus) ; sans elle, Sleep.
        if (m_timer == nullptr) {
            m_timer = CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
            if (m_timer == nullptr) {
                LOG_EVENT(LogLevel::Warning, L"high-resolution timer unavailable (error %lu); using Sleep", GetLastError());
            }
        }
        // Tampon NV12 intermédiaire pour les formats convertis : réservé au démarrage du flux,
        // jamais à chaque image.
        if (m_activeFormat != 0 && !m_scratch) {
            m_scratch.reset(new (std::nothrow) std::uint8_t[SMD_FRAME_SIZE]);
        }
        LOG_EVENT(LogLevel::Info, L"stream started at 24 fps, %ls %dx%d", kFormats[m_activeFormat].name, SMD_WIDTH, SMD_HEIGHT);
        return S_OK;
    } catch (...) {
        return E_FAIL;
    }
}

HRESULT SmdSourceStream::OnThreadDestroy() {
    try {
        // Libère la case de lecteur : l'application voit que ce filtre ne lit plus.
        m_reader.Release();
        if (m_timer != nullptr) {
            CloseHandle(m_timer);
            m_timer = nullptr;
        }
        LOG_EVENT(LogLevel::Info, L"stream stopped");
        return S_OK;
    } catch (...) {
        return E_FAIL;
    }
}

// Le tampon rendu par GetPointer n'a pas de taille connue de l'analyseur ; sa taille
// est vérifiée (GetSize) avant toute écriture. Avertissement 6386 désactivé ici seulement.
#pragma warning(push)
#pragma warning(disable: 6386)
HRESULT SmdSourceStream::FillBuffer(IMediaSample* pSample) {
    try {
        CheckPointer(pSample, E_POINTER);

        BYTE* data = nullptr;
        HRESULT hr = pSample->GetPointer(&data);
        if (FAILED(hr) || data == nullptr) {
            return FAILED(hr) ? hr : E_POINTER;
        }
        const OutputFormat& format = kFormats[m_activeFormat];
        if (pSample->GetSize() < static_cast<long>(format.frameSize)) {
            LOG_EVENT(LogLevel::Error, L"sample buffer too small");
            return E_FAIL;
        }
        // NV12 : lecture directe dans l'échantillon ; sinon dans le tampon intermédiaire.
        BYTE* const output = data;
        if (m_activeFormat != 0) {
            if (!m_scratch) {
                return E_FAIL;
            }
            data = m_scratch.get();
        }

        // 1. Attendre l'échéance de l'image m_frameIndex (depuis le démarrage).
        const std::int64_t deadline = m_startQpc + HnsToTicks(static_cast<std::int64_t>(m_frameIndex) * kFrameDurationHns, m_qpcFrequency);
        WaitUntil(deadline, m_qpcFrequency, m_timer);

        // 2. Échéance manquée : on passe à l'image en cours, sans rafale de rattrapage.
        const std::int64_t elapsedHns = TicksToHns(QpcNow() - m_startQpc, m_qpcFrequency);
        const std::int64_t currentSlot = elapsedHns / kFrameDurationHns;
        if (currentSlot > static_cast<std::int64_t>(m_frameIndex)) {
            m_frameIndex = static_cast<std::uint64_t>(currentSlot);
        }

        // 3. Image récente de l'application, sinon image neutre.
        const FrameStatus status = m_reader.ReadFrame(data);
        const int stateValue = static_cast<int>(status);
        if (status != FrameStatus::Fresh) {
            const NeutralFrame& neutral = NeutralFrame::Get();
            const std::size_t bytes = SMD_FRAME_SIZE;
            if (neutral.Data() != nullptr && neutral.Size() >= bytes) {
                std::memcpy(data, neutral.Data(), bytes);
            } else {
                FillGreyFrame(data, bytes);
            }
        }
        if (stateValue != m_lastReportedState) {
            // Journal seulement au changement d'état, jamais à chaque image.
            m_lastReportedState = stateValue;
            LOG_TRANSITION(LogLevel::Info, L"%ls", StateName(stateValue));
        }

        // Conversion vers le format négocié avec l'hôte.
        if (m_activeFormat == 1) {
            Nv12ToYuy2(data, output);
        } else if (m_activeFormat == 2) {
            Nv12ToI420(data, output);
        }
        pSample->SetActualDataLength(static_cast<long>(format.frameSize));

        // 4. Horodatage : image n = [n x 416 667, (n+1) x 416 667[ en 100 ns.
        REFERENCE_TIME start = static_cast<REFERENCE_TIME>(m_frameIndex) * kFrameDurationHns;
        REFERENCE_TIME end = start + kFrameDurationHns;
        pSample->SetTime(&start, &end);
        pSample->SetSyncPoint(TRUE);
        ++m_frameIndex;
        return S_OK;
    } catch (...) {
        LOG_EVENT(LogLevel::Error, L"exception in FillBuffer; stream reports E_FAIL");
        return E_FAIL;
    }
}

#pragma warning(pop)

HRESULT STDMETHODCALLTYPE SmdSourceStream::Set(REFGUID, DWORD,
                                               LPVOID, DWORD,
                                               LPVOID, DWORD) {
    return E_NOTIMPL;
}

HRESULT STDMETHODCALLTYPE SmdSourceStream::Get(REFGUID guidPropSet, DWORD dwPropID,
                                               LPVOID, DWORD,
                                               LPVOID pPropData, DWORD cbPropData, DWORD* pcbReturned) {
    if (guidPropSet != AMPROPSETID_Pin) {
        return E_PROP_SET_UNSUPPORTED;
    }
    if (dwPropID != AMPROPERTY_PIN_CATEGORY) {
        return E_PROP_ID_UNSUPPORTED;
    }
    if (pPropData == nullptr && pcbReturned == nullptr) {
        return E_POINTER;
    }
    if (pcbReturned) {
        *pcbReturned = sizeof(GUID);
    }
    if (pPropData) {
        if (cbPropData < sizeof(GUID)) {
            return E_UNEXPECTED;
        }
        *static_cast<GUID*>(pPropData) = PIN_CATEGORY_CAPTURE;
    }
    return S_OK;
}

HRESULT STDMETHODCALLTYPE SmdSourceStream::QuerySupported(REFGUID guidPropSet, DWORD dwPropID,
                                                          DWORD* pTypeSupport) {
    if (guidPropSet != AMPROPSETID_Pin) {
        return E_PROP_SET_UNSUPPORTED;
    }
    if (dwPropID != AMPROPERTY_PIN_CATEGORY) {
        return E_PROP_ID_UNSUPPORTED;
    }
    if (pTypeSupport) {
        *pTypeSupport = KSPROPERTY_SUPPORT_GET;
    }
    return S_OK;
}

HRESULT STDMETHODCALLTYPE SmdSourceStream::SetFormat(AM_MEDIA_TYPE* mt) {
    return getParent()->SetFormat(mt);
}

HRESULT STDMETHODCALLTYPE SmdSourceStream::GetFormat(AM_MEDIA_TYPE** outMt) {
    return getParent()->GetFormat(outMt);
}

HRESULT STDMETHODCALLTYPE SmdSourceStream::GetNumberOfCapabilities(int* outCount, int* outSize) {
    return getParent()->GetNumberOfCapabilities(outCount, outSize);
}

HRESULT STDMETHODCALLTYPE SmdSourceStream::GetStreamCaps(int index, AM_MEDIA_TYPE** outMt, BYTE* outScc) {
    return getParent()->GetStreamCaps(index, outMt, outScc);
}

} // namespace smdcam
