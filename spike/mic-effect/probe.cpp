// THROWAWAY TEST. Plays a 440 Hz "voice" into the cable, triggers a 1000 Hz "meme"
// through the effect, and reports what an app recording the microphone hears.
// Usage: probe default|voicechat|raw
#include <windows.h>
#include <initguid.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <ksmedia.h>
#include <math.h>
#include <stdio.h>
#include <string>
#include <vector>
#include "shared.h"

static void Must(HRESULT hr, const char* what) {
    if (FAILED(hr)) { printf("ERROR %s 0x%08lx\n", what, hr); exit(2); }
}
static IMMDevice* Find(IMMDeviceEnumerator* e, EDataFlow flow) {
    IMMDeviceCollection* all; UINT n = 0;
    Must(e->EnumAudioEndpoints(flow, DEVICE_STATE_ACTIVE, &all), "list devices");
    all->GetCount(&n);
    for (UINT i = 0; i < n; i++) {
        IMMDevice* d; IPropertyStore* s; PROPVARIANT v; PropVariantInit(&v);
        all->Item(i, &d); d->OpenPropertyStore(STGM_READ, &s); s->GetValue(PKEY_Device_FriendlyName, &v);
        if (v.vt == VT_LPWSTR && wcsstr(v.pwszVal, L"VB-Audio")) return d;
    }
    printf("ERROR cable not found\n"); exit(2);
}
static const double PI2 = 6.283185307179586;
static double Level(const std::vector<float>& x, size_t from, size_t count, double hz) {
    if (from + count > x.size()) return -1;
    double re = 0, im = 0;
    for (size_t i = 0; i < count; i++) { re += x[from + i] * cos(PI2 * hz * i / 48000); im += x[from + i] * sin(PI2 * hz * i / 48000); }
    return 2 * sqrt(re * re + im * im) / count;
}
int main(int argc, char** argv) {
    std::string mode = argc > 1 ? argv[1] : "default";
    Must(CoInitializeEx(nullptr, COINIT_MULTITHREADED), "start COM");
    IMMDeviceEnumerator* e;
    Must(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&e)), "device list");
    WAVEFORMATEX f = {WAVE_FORMAT_IEEE_FLOAT, 2, 48000, 384000, 8, 32, 0};
    const DWORD convert = AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;

    IAudioClient2 *out, *in; IAudioRenderClient* render; IAudioCaptureClient* capture; UINT32 size;
    Must(Find(e, eRender)->Activate(__uuidof(IAudioClient2), CLSCTX_ALL, nullptr, (void**)&out), "open output");
    Must(out->Initialize(AUDCLNT_SHAREMODE_SHARED, convert, 1000000, 0, &f, nullptr), "start output");
    out->GetBufferSize(&size);
    Must(out->GetService(IID_PPV_ARGS(&render)), "output service");
    Must(Find(e, eCapture)->Activate(__uuidof(IAudioClient2), CLSCTX_ALL, nullptr, (void**)&in), "open microphone");
    AudioClientProperties p = {sizeof p, FALSE, mode == "voicechat" ? AudioCategory_Communications : AudioCategory_Other,
                               mode == "raw" ? AUDCLNT_STREAMOPTIONS_RAW : AUDCLNT_STREAMOPTIONS_NONE};
    if (HRESULT hr = in->SetClientProperties(&p); FAILED(hr)) { printf("RESULT %-10s not offered by this microphone (0x%08lx)\n", mode.c_str(), hr); return 0; }
    Must(in->Initialize(AUDCLNT_SHAREMODE_SHARED, convert, 1000000, 0, &f, nullptr), "start microphone");
    Must(in->GetService(IID_PPV_ARGS(&capture)), "microphone service");

    HANDLE file = CreateFileW(SPIKE_FILE, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
    Shared* shared = nullptr;
    if (file != INVALID_HANDLE_VALUE) {
        HANDLE m = CreateFileMappingW(file, nullptr, PAGE_READWRITE, 0, sizeof(Shared), nullptr);
        shared = (Shared*)MapViewOfFile(m, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(Shared));
    }
    std::vector<float> heard;
    double t = 0; size_t at = 0; bool fired = false;
    Must(out->Start(), "play"); Must(in->Start(), "record");
    for (DWORD begin = GetTickCount(); GetTickCount() - begin < 4500; Sleep(2)) {
        UINT32 used; out->GetCurrentPadding(&used);
        BYTE* b; UINT32 n = size - used;
        if (n && SUCCEEDED(render->GetBuffer(n, &b))) {
            for (UINT32 i = 0; i < n; i++, t++) ((float*)b)[2 * i] = ((float*)b)[2 * i + 1] = 0.2f * (float)sin(PI2 * 440 * t / 48000);
            render->ReleaseBuffer(n, 0);
        }
        UINT32 packet; DWORD flags;
        while (SUCCEEDED(capture->GetNextPacketSize(&packet)) && packet && SUCCEEDED(capture->GetBuffer(&b, &packet, &flags, nullptr, nullptr))) {
            for (UINT32 i = 0; i < packet; i++) heard.push_back(flags & AUDCLNT_BUFFERFLAGS_SILENT ? 0 : ((float*)b)[2 * i]);
            capture->ReleaseBuffer(packet);
        }
        if (!fired && heard.size() > 48000 * 3 / 2) {
            fired = true; at = heard.size();
            if (shared) {
                shared->frames = 72000;
                for (int i = 0; i < 72000; i++) shared->samples[i] = 0.3f * (float)sin(PI2 * 1000 * i / 48000);
                InterlockedIncrement(&shared->generation);
            }
        }
    }
    if (!fired) { printf("RESULT %s nothing was recorded (%zu samples)\n", mode.c_str(), heard.size()); return 3; }
    double delay = -1;
    for (size_t i = at; i + 480 < heard.size(); i += 48) if (Level(heard, i, 480, 1000) > 0.1) { delay = (i - at) / 48.0; break; }
    printf("RESULT %-10s before: voice %.3f meme %.3f | after: voice %.3f meme %.3f | delay %.0f ms\n", mode.c_str(),
        Level(heard, at - 24000, 24000, 440), Level(heard, at - 24000, 24000, 1000),
        Level(heard, at + 24000, 24000, 440), Level(heard, at + 24000, 24000, 1000), delay);
    return 0;
}
