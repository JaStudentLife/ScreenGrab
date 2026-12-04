#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>
#include <memory>
#include <new>

using Microsoft::WRL::ComPtr;
#define CHECK(call) do { const HRESULT checkedHr = (call); if (FAILED(checkedHr)) return checkedHr; } while (false)

struct Encoder {
    ComPtr<IMFSinkWriter> writer;
    DWORD stream = 0;
    int width, height;
    bool com = false, mf = false;
    ~Encoder() {
        writer.Reset();
        if (mf) MFShutdown();
        if (com) CoUninitialize();
    }
};

static HRESULT MakeType(REFGUID subtype, int width, int height, int fps, IMFMediaType** result) {
    ComPtr<IMFMediaType> type;
    CHECK(MFCreateMediaType(&type));
    CHECK(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    CHECK(type->SetGUID(MF_MT_SUBTYPE, subtype));
    CHECK(MFSetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, width, height));
    CHECK(MFSetAttributeRatio(type.Get(), MF_MT_FRAME_RATE, fps, 1));
    CHECK(MFSetAttributeRatio(type.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
    CHECK(type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive));
    CHECK(type->SetUINT32(MF_MT_YUV_MATRIX, MFVideoTransferMatrix_BT601));
    CHECK(type->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235));
    *result = type.Detach();
    return S_OK;
}

extern "C" __declspec(dllexport) HRESULT VideoOpen(const wchar_t* filename, int width, int height, int fps, Encoder** result) {
    if (!filename || !result || width < 2 || height < 2 || width > 4096 || height > 4096 ||
        width % 2 || height % 2 || fps <= 0) return E_INVALIDARG;
    *result = nullptr;
    std::unique_ptr<Encoder> e(new (std::nothrow) Encoder());
    if (!e) return E_OUTOFMEMORY;
    const HRESULT co = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(co) && co != RPC_E_CHANGED_MODE) return co;
    e->com = SUCCEEDED(co);
    CHECK(MFStartup(MF_VERSION));
    e->mf = true;
    e->width = width;
    e->height = height;
    CHECK(MFCreateSinkWriterFromURL(filename, nullptr, nullptr, &e->writer));
    ComPtr<IMFMediaType> output, input;
    CHECK(MakeType(MFVideoFormat_H264, width, height, fps, &output));
    CHECK(output->SetUINT32(MF_MT_AVG_BITRATE, max(400000, width * height * 4)));
    CHECK(e->writer->AddStream(output.Get(), &e->stream));
    CHECK(MakeType(MFVideoFormat_NV12, width, height, fps, &input));
    CHECK(e->writer->SetInputMediaType(e->stream, input.Get(), nullptr));
    CHECK(e->writer->BeginWriting());
    *result = e.release();
    return S_OK;
}

// Convert a top-down GDI frame to the planar input accepted by the Windows H.264 encoder.
extern "C" __declspec(dllexport) HRESULT VideoWrite(Encoder* e, const BYTE* pixels, int stride, LONGLONG time, LONGLONG duration) {
    if (!e || !pixels || stride < e->width * 4 || time < 0 || duration <= 0) return E_INVALIDARG;
    const int w = e->width, h = e->height;
    const DWORD length = w * h * 3 / 2;
    ComPtr<IMFMediaBuffer> buffer;
    CHECK(MFCreateMemoryBuffer(length, &buffer));
    BYTE* dest = nullptr;
    CHECK(buffer->Lock(&dest, nullptr, nullptr));
    BYTE* uv = dest + w * h;
    for (int y = 0; y < h; y += 2) {
        for (int x = 0; x < w; x += 2) {
            int rs = 0, gs = 0, bs = 0;
            for (int dy = 0; dy < 2; ++dy) {
                const BYTE* p = pixels + (y + dy) * stride + x * 4;
                for (int dx = 0; dx < 2; ++dx, p += 4) {
                    const int b = p[0], g = p[1], r = p[2];
                    dest[(y + dy) * w + x + dx] = static_cast<BYTE>(((66*r + 129*g + 25*b + 128) >> 8) + 16);
                    rs += r; gs += g; bs += b;
                }
            }
            uv[(y/2)*w + x] = static_cast<BYTE>(((-38*rs - 74*gs + 112*bs + 512) >> 10) + 128);
            uv[(y/2)*w + x + 1] = static_cast<BYTE>(((112*rs - 94*gs - 18*bs + 512) >> 10) + 128);
        }
    }
    CHECK(buffer->Unlock());
    CHECK(buffer->SetCurrentLength(length));
    ComPtr<IMFSample> sample;
    CHECK(MFCreateSample(&sample));
    CHECK(sample->AddBuffer(buffer.Get()));
    CHECK(sample->SetSampleTime(time));
    CHECK(sample->SetSampleDuration(duration));
    return e->writer->WriteSample(e->stream, sample.Get());
}

extern "C" __declspec(dllexport) HRESULT VideoClose(Encoder* encoder) {
    std::unique_ptr<Encoder> e(encoder);
    return e ? e->writer->Finalize() : E_POINTER;
}
