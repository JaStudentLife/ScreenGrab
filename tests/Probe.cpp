// Decode the test MP4 with the Windows source reader, independently of the sink writer.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>
#include <cstdio>
using Microsoft::WRL::ComPtr;
#define REQUIRE(call) do { HRESULT hr_ = (call); if (FAILED(hr_)) { std::fprintf(stderr, "%s: 0x%08lx\n", #call, hr_); return 1; } } while (false)

int wmain(int argc, wchar_t** argv) {
    if (argc != 2) return 1;
    REQUIRE(CoInitializeEx(nullptr, COINIT_MULTITHREADED));
    REQUIRE(MFStartup(MF_VERSION));
    ComPtr<IMFSourceReader> reader;
    REQUIRE(MFCreateSourceReaderFromURL(argv[1], nullptr, &reader));
    ComPtr<IMFMediaType> native;
    const DWORD video = static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM);
    REQUIRE(reader->GetNativeMediaType(video, 0, &native));
    GUID subtype;
    UINT32 w, h;
    REQUIRE(native->GetGUID(MF_MT_SUBTYPE, &subtype));
    REQUIRE(MFGetAttributeSize(native.Get(), MF_MT_FRAME_SIZE, &w, &h));
    if (subtype != MFVideoFormat_H264 || w != 320 || h != 180) return 2;
    ComPtr<IMFMediaType> format;
    REQUIRE(MFCreateMediaType(&format));
    REQUIRE(format->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    REQUIRE(format->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12));
    REQUIRE(reader->SetCurrentMediaType(video, nullptr, format.Get()));
    long long last = -1; int count = 0;
    for (;;) {
        DWORD flags = 0; LONGLONG stamp = 0;
        ComPtr<IMFSample> sample;
        REQUIRE(reader->ReadSample(video,0,nullptr,&flags,&stamp,&sample));
        if (flags & MF_SOURCE_READERF_ENDOFSTREAM) break;
        if (!sample) continue;
        if (stamp <= last) return 3;
        last = stamp;
        ComPtr<IMFMediaBuffer> buffer;
        REQUIRE(sample->ConvertToContiguousBuffer(&buffer));
        BYTE* pixels = nullptr; DWORD length;
        REQUIRE(buffer->Lock(&pixels,nullptr,&length));
        // Each fixture frame is light gray at top and dark at bottom.
        // The top changes from gray to bright white halfway through the clip.
        bool valid = length >= w*h*3/2 && pixels[20*w + 10] > (count >= 12 ? 210 : 130)
            && (count >= 12 || pixels[20*w + 10] < 200) && pixels[(h-20)*w+10] < 55;
        REQUIRE(buffer->Unlock());
        if (!valid) { std::fprintf(stderr,"Unexpected decoded pixels on frame %d\n",count); return 4; }
        ++count;
    }
    if (count != 24 || last < 9500000 || last > 9700000) return 5;
    std::printf("Verified H.264, 320x180, 24 decoded frames, orientation, and timestamps.\n");
    return 0;
}
