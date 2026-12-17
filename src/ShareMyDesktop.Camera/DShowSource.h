// Dérivé de tshino/softcam (MIT), modifié pour ShareMyDesktop.
// Voir LICENSE-softcam.txt. Le protocole d'émission de Softcam est remplacé
// par la lecture de l'anneau de mémoire partagée (FrameRingReader).
#pragma once

#include <streams.h>

#include <cstdint>
#include <memory>

#include "FrameRingReader.h"

namespace smdcam {

// Nombre de formats proposés (NV12, YUY2, I420), tous en 1280x720 à 24 i/s.
inline constexpr int kFormatCount = 3;

// Filtre source DirectShow « ShareMyDesktop ». Une seule broche de sortie ;
// NV12 (format de l anneau), YUY2 ou I420, en 1280x720 à 24 images par seconde.
class SmdSource : public CSource, public IAMStreamConfig {
public:
    static CUnknown* CreateInstance(LPUNKNOWN lpunk, const GUID& clsid, HRESULT* phr);

    // IUnknown
    DECLARE_IUNKNOWN
    STDMETHODIMP NonDelegatingQueryInterface(REFIID riid, __deref_out void** ppv) override;

    // IAMStreamConfig (même format unique que la broche)
    HRESULT STDMETHODCALLTYPE SetFormat(AM_MEDIA_TYPE* mt) override;
    HRESULT STDMETHODCALLTYPE GetFormat(AM_MEDIA_TYPE** outMt) override;
    HRESULT STDMETHODCALLTYPE GetNumberOfCapabilities(int* outCount, int* outSize) override;
    HRESULT STDMETHODCALLTYPE GetStreamCaps(int index, AM_MEDIA_TYPE** outMt, BYTE* outScc) override;

    // Indice du format choisi par l hôte (SetFormat), proposé en premier.
    int PreferredFormat() const noexcept;

private:
    SmdSource(LPUNKNOWN lpunk, const GUID& clsid, HRESULT* phr);

    int m_preferredFormat = 0;
};

// Broche de sortie : produit les images à la cadence fixe de 24 i/s.
class SmdSourceStream : public CSourceStream, public IKsPropertySet, public IAMStreamConfig {
public:
    SmdSourceStream(HRESULT* phr, SmdSource* parent, LPCWSTR pinName);
    ~SmdSourceStream();

    // IUnknown
    DECLARE_IUNKNOWN
    STDMETHODIMP NonDelegatingQueryInterface(REFIID riid, __deref_out void** ppv) override;

    // IQualityControl : le rythme est fixé par le filtre, on ignore les messages.
    STDMETHODIMP Notify(IBaseFilter* sender, Quality q) override;

    // CBaseOutputPin
    HRESULT CheckMediaType(const CMediaType* pMediaType) override;
    HRESULT DecideBufferSize(IMemAllocator* pAlloc, ALLOCATOR_PROPERTIES* pProperties) override;

    // CSourceStream
    HRESULT GetMediaType(int iPosition, CMediaType* pMediaType) override;
    HRESULT GetMediaType(CMediaType* pMediaType) override;
    HRESULT SetMediaType(const CMediaType* pMediaType) override;
    HRESULT FillBuffer(IMediaSample* pSample) override;
    HRESULT OnThreadCreate() override;
    HRESULT OnThreadDestroy() override;

    // IKsPropertySet
    HRESULT STDMETHODCALLTYPE Set(REFGUID guidPropSet, DWORD dwPropID,
                                  LPVOID pInstanceData, DWORD cbInstanceData,
                                  LPVOID pPropData, DWORD cbPropData) override;
    HRESULT STDMETHODCALLTYPE Get(REFGUID guidPropSet, DWORD dwPropID,
                                  LPVOID pInstanceData, DWORD cbInstanceData,
                                  LPVOID pPropData, DWORD cbPropData, DWORD* pcbReturned) override;
    HRESULT STDMETHODCALLTYPE QuerySupported(REFGUID guidPropSet, DWORD dwPropID,
                                             DWORD* pTypeSupport) override;

    // IAMStreamConfig
    HRESULT STDMETHODCALLTYPE SetFormat(AM_MEDIA_TYPE* mt) override;
    HRESULT STDMETHODCALLTYPE GetFormat(AM_MEDIA_TYPE** outMt) override;
    HRESULT STDMETHODCALLTYPE GetNumberOfCapabilities(int* outCount, int* outSize) override;
    HRESULT STDMETHODCALLTYPE GetStreamCaps(int index, AM_MEDIA_TYPE** outMt, BYTE* outScc) override;

private:
    SmdSource* getParent() const { return static_cast<SmdSource*>(m_pFilter); }

    FrameRingReader m_reader;          // lecture de l'anneau (utilisée seulement par le fil de la broche)
    std::uint64_t m_frameIndex = 0;    // numéro de la prochaine image depuis le démarrage du flux
    std::int64_t m_startQpc = 0;       // QPC au démarrage du flux
    std::int64_t m_qpcFrequency = 10000000;
    int m_lastReportedState = -1;      // dernier état journalisé (-1 = aucun)
    HANDLE m_timer = nullptr;          // minuterie haute résolution du fil de flux
    int m_activeFormat = 0;            // format négocié (indice dans la table des formats)
    std::unique_ptr<std::uint8_t[]> m_scratch; // image NV12 avant conversion (YUY2, I420)
};

} // namespace smdcam
