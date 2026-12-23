// An audio processing object that adds a sound to a microphone. It runs inside Windows'
// sound engine, where a crash would silence the whole PC, so it checks everything it reads.
#include <windows.h>
#include <initguid.h>
#include <mmreg.h>
#include <ks.h>
#include <ksmedia.h>
#include <audioenginebaseapo.h>
#include <audiomediatype.h>
#include <stdio.h>
#include <new>
#include "shared.h"

// {5B0E6B0B-6F0B-4C52-9E61-7F6C1D2A9A11}
static const GUID CLSID_Effect = {0x5b0e6b0b, 0x6f0b, 0x4c52, {0x9e, 0x61, 0x7f, 0x6c, 0x1d, 0x2a, 0x9a, 0x11}};
static long g_objects = 0;

static void Trace(const char* text, double a = 0, double b = 0) {
    FILE* f = nullptr;
    if (_wfopen_s(&f, TRIAL_DIR L"\\trace.txt", L"a") == 0 && f) {
        fprintf(f, "%s %g %g\n", text, a, b);
        fclose(f);
    }
}

// Windows creates effects "aggregated": reference counting belongs to an outer object.
struct Inner {
    virtual HRESULT STDMETHODCALLTYPE InnerQuery(REFIID, void**) = 0;
    virtual ULONG STDMETHODCALLTYPE InnerAddRef() = 0;
    virtual ULONG STDMETHODCALLTYPE InnerRelease() = 0;
};

class Effect final : public Inner, public IAudioProcessingObject, public IAudioProcessingObjectRT,
                     public IAudioProcessingObjectConfiguration, public IAudioSystemEffects {
    long refs_ = 1;
    IUnknown* outer_;
    bool initialized_ = false, locked_ = false;
    UINT32 channels_ = 0, maxFrames_ = 0;
    double rate_ = 48000, position_ = 0;
    HANDLE file_ = INVALID_HANDLE_VALUE, mapping_ = nullptr;
    const Shared* shared_ = nullptr;
    long seen_ = 0;
    bool playing_ = false;

    static bool Read(IAudioMediaType* type, UNCOMPRESSEDAUDIOFORMAT& f) { return type && SUCCEEDED(type->GetUncompressedAudioFormat(&f)); }

    HRESULT Check(IAudioMediaType* opposite, IAudioMediaType* wanted, IAudioMediaType** supported) {
        if (!wanted || !supported) return E_POINTER;
        *supported = nullptr;
        UNCOMPRESSEDAUDIOFORMAT f, o;
        if (!Read(wanted, f) || f.guidFormatType != KSDATAFORMAT_SUBTYPE_IEEE_FLOAT || f.dwBytesPerSampleContainer != 4) return APOERR_FORMAT_NOT_SUPPORTED;
        if (Read(opposite, o) && (o.dwSamplesPerFrame != f.dwSamplesPerFrame || o.fFramesPerSecond != f.fFramesPerSecond)) return APOERR_FORMAT_NOT_SUPPORTED;
        wanted->AddRef();
        *supported = wanted;
        return S_OK;
    }

    void CloseShared() {
        if (shared_) UnmapViewOfFile(shared_);
        if (mapping_) CloseHandle(mapping_);
        if (file_ != INVALID_HANDLE_VALUE) CloseHandle(file_);
        shared_ = nullptr; mapping_ = nullptr; file_ = INVALID_HANDLE_VALUE;
    }

public:
    explicit Effect(IUnknown* outer) {
        outer_ = outer ? outer : reinterpret_cast<IUnknown*>(static_cast<Inner*>(this));
        InterlockedIncrement(&g_objects);
    }
    ~Effect() { CloseShared(); InterlockedDecrement(&g_objects); }

    HRESULT STDMETHODCALLTYPE InnerQuery(REFIID iid, void** out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (iid == __uuidof(IUnknown)) { *out = static_cast<Inner*>(this); InnerAddRef(); return S_OK; }
        if (iid == __uuidof(IAudioProcessingObject)) *out = static_cast<IAudioProcessingObject*>(this);
        else if (iid == __uuidof(IAudioProcessingObjectRT)) *out = static_cast<IAudioProcessingObjectRT*>(this);
        else if (iid == __uuidof(IAudioProcessingObjectConfiguration)) *out = static_cast<IAudioProcessingObjectConfiguration*>(this);
        else if (iid == __uuidof(IAudioSystemEffects)) *out = static_cast<IAudioSystemEffects*>(this);
        else return E_NOINTERFACE;
        outer_->AddRef();
        return S_OK;
    }
    ULONG STDMETHODCALLTYPE InnerAddRef() override { return InterlockedIncrement(&refs_); }
    ULONG STDMETHODCALLTYPE InnerRelease() override {
        long n = InterlockedDecrement(&refs_);
        if (n == 0) delete this;
        return n;
    }

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** out) override { return outer_->QueryInterface(iid, out); }
    ULONG STDMETHODCALLTYPE AddRef() override { return outer_->AddRef(); }
    ULONG STDMETHODCALLTYPE Release() override { return outer_->Release(); }

    HRESULT STDMETHODCALLTYPE Reset() override { return S_OK; }
    HRESULT STDMETHODCALLTYPE GetLatency(HNSTIME* t) override { if (!t) return E_POINTER; *t = 0; return S_OK; }
    HRESULT STDMETHODCALLTYPE GetRegistrationProperties(APO_REG_PROPERTIES** out) override {
        if (!out) return E_POINTER;
        auto p = static_cast<APO_REG_PROPERTIES*>(CoTaskMemAlloc(sizeof(APO_REG_PROPERTIES)));
        if (!p) return E_OUTOFMEMORY;
        ZeroMemory(p, sizeof *p);
        p->clsid = CLSID_Effect;
        p->Flags = static_cast<APO_FLAG>(APO_FLAG_DEFAULT | APO_FLAG_INPLACE);
        wcscpy_s(p->szFriendlyName, L"MemeBoard microphone trial");
        wcscpy_s(p->szCopyrightInfo, L"MemeBoard");
        p->u32MajorVersion = 1;
        p->u32MinInputConnections = p->u32MaxInputConnections = p->u32MinOutputConnections = p->u32MaxOutputConnections = 1;
        p->u32MaxInstances = 0xffffffff;
        p->u32NumAPOInterfaces = 1;
        p->iidAPOInterfaceList[0] = __uuidof(IAudioProcessingObject);
        *out = p;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE Initialize(UINT32 size, BYTE*) override {
        Trace("Initialize", size);
        if (initialized_) return APOERR_ALREADY_INITIALIZED;
        initialized_ = true;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE IsInputFormatSupported(IAudioMediaType* o, IAudioMediaType* w, IAudioMediaType** s) override { return Check(o, w, s); }
    HRESULT STDMETHODCALLTYPE IsOutputFormatSupported(IAudioMediaType* o, IAudioMediaType* w, IAudioMediaType** s) override { return Check(o, w, s); }
    HRESULT STDMETHODCALLTYPE GetInputChannelCount(UINT32* n) override { if (!n) return E_POINTER; *n = channels_; return S_OK; }

    HRESULT STDMETHODCALLTYPE LockForProcess(UINT32 ins, APO_CONNECTION_DESCRIPTOR** in, UINT32 outs, APO_CONNECTION_DESCRIPTOR** out) override {
        if (!initialized_) return APOERR_NOT_INITIALIZED;
        if (locked_) return APOERR_APO_LOCKED;
        if (ins != 1 || outs != 1 || !in || !out) return APOERR_NUM_CONNECTIONS_INVALID;
        UNCOMPRESSEDAUDIOFORMAT f;
        if (!Read(in[0]->pFormat, f)) return APOERR_INVALID_CONNECTION_FORMAT;
        if (f.guidFormatType != KSDATAFORMAT_SUBTYPE_IEEE_FLOAT || f.dwBytesPerSampleContainer != 4 || f.fFramesPerSecond < 1000) return APOERR_INVALID_CONNECTION_FORMAT;
        channels_ = f.dwSamplesPerFrame;
        maxFrames_ = min(in[0]->u32MaxFrameCount, out[0]->u32MaxFrameCount);
        rate_ = f.fFramesPerSecond;
        file_ = CreateFileW(TRIAL_FILE, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
        if (file_ != INVALID_HANDLE_VALUE) mapping_ = CreateFileMappingW(file_, nullptr, PAGE_READONLY, 0, 0, nullptr);
        if (mapping_) shared_ = static_cast<const Shared*>(MapViewOfFile(mapping_, FILE_MAP_READ, 0, 0, sizeof(Shared)));
        if (shared_) seen_ = shared_->generation;
        Trace(shared_ ? "Lock, shared sound open" : "Lock, NO shared sound", channels_, rate_);
        locked_ = true;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE UnlockForProcess() override {
        if (!locked_) return APOERR_ALREADY_UNLOCKED;
        locked_ = false;
        playing_ = false;
        CloseShared();
        return S_OK;
    }

    void STDMETHODCALLTYPE APOProcess(UINT32 ins, APO_CONNECTION_PROPERTY** in, UINT32 outs, APO_CONNECTION_PROPERTY** out) override {
        if (!locked_ || ins != 1 || outs != 1) return;
        const APO_CONNECTION_PROPERTY& from = *in[0];
        APO_CONNECTION_PROPERTY& to = *out[0];
        const UINT32 frames = min(from.u32ValidFrameCount, maxFrames_), n = frames * channels_;
        auto source = reinterpret_cast<const float*>(from.pBuffer);
        auto target = reinterpret_cast<float*>(to.pBuffer);
        bool sound = from.u32BufferFlags == BUFFER_VALID;
        if (!sound) ZeroMemory(target, n * sizeof(float));
        else if (source != target) memcpy(target, source, n * sizeof(float));

        if (shared_ && shared_->generation != seen_) { seen_ = shared_->generation; position_ = 0; playing_ = true; }
        if (playing_) {
            sound = true;
            const long length = min(shared_->frames, 96000L);
            for (UINT32 i = 0; i < frames; i++, position_ += 48000.0 / rate_) {
                if (position_ >= length) { playing_ = false; break; }
                float sample = shared_->samples[static_cast<long>(position_)];
                if (!(sample >= -1.0f && sample <= 1.0f)) sample = 0; // also rejects "not a number"
                for (UINT32 c = 0; c < channels_; c++) target[i * channels_ + c] += sample;
            }
        }
        to.u32ValidFrameCount = frames;
        to.u32BufferFlags = sound ? BUFFER_VALID : BUFFER_SILENT;
    }
    UINT32 STDMETHODCALLTYPE CalcInputFrames(UINT32 n) override { return n; }
    UINT32 STDMETHODCALLTYPE CalcOutputFrames(UINT32 n) override { return n; }
};

class Factory final : public IClassFactory {
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID iid, void** out) override {
        if (!out) return E_POINTER;
        if (iid == __uuidof(IUnknown) || iid == __uuidof(IClassFactory)) { *out = this; return S_OK; }
        *out = nullptr;
        return E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return 2; }
    ULONG STDMETHODCALLTYPE Release() override { return 1; }
    HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID iid, void** out) override {
        if (!out) return E_POINTER;
        *out = nullptr;
        if (outer && iid != __uuidof(IUnknown)) return E_NOINTERFACE;
        auto e = new (std::nothrow) Effect(outer);
        if (!e) return E_OUTOFMEMORY;
        HRESULT hr = e->InnerQuery(iid, out);
        e->InnerRelease();
        return hr;
    }
    HRESULT STDMETHODCALLTYPE LockServer(BOOL) override { return S_OK; }
};
static Factory g_factory;

STDAPI DllGetClassObject(REFCLSID clsid, REFIID iid, void** out) {
    if (clsid != CLSID_Effect) return CLASS_E_CLASSNOTAVAILABLE;
    return g_factory.QueryInterface(iid, out);
}
STDAPI DllCanUnloadNow() { return g_objects == 0 ? S_OK : S_FALSE; }
