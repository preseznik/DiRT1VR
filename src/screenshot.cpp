#include "common.h"
#include <d3d11.h>
#include <wrl/client.h>
#include <algorithm>
#include <cstring>
#include <thread>
#include <vector>
#include <shlobj.h>
namespace Gdiplus { using std::min; using std::max; }
#include <gdiplus.h>

// 3D screenshots: both eye images side by side (left eye on the left), as a PNG in
// Pictures\DiRT 1 VR\DiRT1VR-<date>-<time>.png. Taken from the eye images of a cockpit frame
// (the HUD is a layer of its own and is not in them). The copy is made on the render thread; the
// PNG is written on a thread of its own, so the frame does not wait for the file.
namespace dirt1vr::screenshot {
namespace {

using Microsoft::WRL::ComPtr;
volatile LONG writing = 0;

bool EncoderClsid(CLSID& clsid) {
    UINT count = 0, size = 0;
    if(Gdiplus::GetImageEncodersSize(&count, &size) != Gdiplus::Ok || !size) return false;
    std::vector<BYTE> buffer(size);
    auto* codecs = reinterpret_cast<Gdiplus::ImageCodecInfo*>(buffer.data());
    if(Gdiplus::GetImageEncoders(count, size, codecs) != Gdiplus::Ok) return false;
    for(UINT i = 0; i < count; ++i)
        if(wcscmp(codecs[i].MimeType, L"image/png") == 0) {
            clsid = codecs[i].Clsid;
            return true;
        }
    return false;
}

void Write(std::vector<BYTE> pixels, UINT width, UINT height) {
    ULONG_PTR token{};
    Gdiplus::GdiplusStartupInput startup;
    bool ok = false;
    wchar_t path[MAX_PATH]{};
    if(Gdiplus::GdiplusStartup(&token, &startup, nullptr) == Gdiplus::Ok) {
        PWSTR pictures{};
        if(SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Pictures, 0, nullptr, &pictures))) {
            wchar_t folder[MAX_PATH]{};
            swprintf_s(folder, L"%s\\DiRT 1 VR", pictures);
            CoTaskMemFree(pictures);
            CreateDirectoryW(folder, nullptr);
            SYSTEMTIME t{};
            GetLocalTime(&t);
            swprintf_s(path, L"%s\\DiRT1VR-%04u%02u%02u-%02u%02u%02u-%03u.png", folder, t.wYear, t.wMonth, t.wDay, t.wHour, t.wMinute,
                       t.wSecond, t.wMilliseconds);
            CLSID png{};
            {
                Gdiplus::Bitmap bitmap(INT(width), INT(height), INT(width * 4), PixelFormat32bppRGB, pixels.data());
                ok = EncoderClsid(png) && bitmap.GetLastStatus() == Gdiplus::Ok && bitmap.Save(path, &png, nullptr) == Gdiplus::Ok;
            }
        }
        Gdiplus::GdiplusShutdown(token);
    }
    if(ok) Log("screenshot: %ls (%ux%u, both eyes)", path, width, height);
    else Log("screenshot: could not write the PNG%s%ls", path[0] ? " " : "", path);
    InterlockedExchange(&writing, 0);
}

} // namespace

bool Take(ID3D11Device* device, ID3D11DeviceContext* context, ID3D11Texture2D* left, ID3D11Texture2D* right) noexcept {
    if(!device || !context || !left || !right) return false;
    if(InterlockedCompareExchange(&writing, 1, 0) != 0) {
        Log("screenshot: the last one is still being written");
        return false;
    }
    D3D11_TEXTURE2D_DESC desc{}, other{};
    left->GetDesc(&desc);
    right->GetDesc(&other);
    const DXGI_FORMAT f = desc.Format;
    const bool bgra = f == DXGI_FORMAT_B8G8R8A8_UNORM || f == DXGI_FORMAT_B8G8R8A8_UNORM_SRGB || f == DXGI_FORMAT_B8G8R8A8_TYPELESS ||
                      f == DXGI_FORMAT_B8G8R8X8_UNORM || f == DXGI_FORMAT_B8G8R8X8_UNORM_SRGB || f == DXGI_FORMAT_B8G8R8X8_TYPELESS;
    const bool rgba = f == DXGI_FORMAT_R8G8B8A8_UNORM || f == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB || f == DXGI_FORMAT_R8G8B8A8_TYPELESS;
    if((!bgra && !rgba) || other.Format != f || other.Width != desc.Width || other.Height != desc.Height || desc.SampleDesc.Count != 1) {
        Log("screenshot: eye images of format %d (%ux%u, %u samples) not supported", int(f), desc.Width, desc.Height, desc.SampleDesc.Count);
        InterlockedExchange(&writing, 0);
        return false;
    }
    D3D11_TEXTURE2D_DESC staging = desc;
    staging.Width = desc.Width * 2;
    staging.MipLevels = staging.ArraySize = 1;
    staging.Usage = D3D11_USAGE_STAGING;
    staging.BindFlags = 0;
    staging.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    staging.MiscFlags = 0;
    ComPtr<ID3D11Texture2D> copy;
    if(FAILED(device->CreateTexture2D(&staging, nullptr, &copy))) {
        Log("screenshot: no staging texture");
        InterlockedExchange(&writing, 0);
        return false;
    }
    context->CopySubresourceRegion(copy.Get(), 0, 0, 0, 0, left, 0, nullptr);
    context->CopySubresourceRegion(copy.Get(), 0, desc.Width, 0, 0, right, 0, nullptr);
    D3D11_MAPPED_SUBRESOURCE mapped{};
    if(FAILED(context->Map(copy.Get(), 0, D3D11_MAP_READ, 0, &mapped))) {
        Log("screenshot: could not read the eye images");
        InterlockedExchange(&writing, 0);
        return false;
    }
    const UINT width = staging.Width, height = staging.Height;
    std::vector<BYTE> pixels(size_t(width) * height * 4);
    for(UINT y = 0; y < height; ++y) memcpy(&pixels[size_t(y) * width * 4], static_cast<const BYTE*>(mapped.pData) + size_t(y) * mapped.RowPitch, width * 4);
    context->Unmap(copy.Get(), 0);
    if(rgba)
        for(size_t i = 0; i < pixels.size(); i += 4) std::swap(pixels[i], pixels[i + 2]);
    std::thread(Write, std::move(pixels), width, height).detach();
    return true;
}

} // namespace dirt1vr::screenshot
