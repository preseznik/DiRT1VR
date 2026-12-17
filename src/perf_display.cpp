#include "perf_display.h"
#include <cwchar>
#include <objidl.h>
#include <algorithm>
namespace Gdiplus { using std::min; using std::max; }
#include <gdiplus.h>

namespace dirt1vr::perf {
namespace {
ULONG_PTR gdiplusToken{};
bool gdiplusReady{};
}

bool Paint(BYTE* pixels, const Stats& stats) noexcept {
    using namespace Gdiplus;
    if(!gdiplusReady) {
        GdiplusStartupInput startup;
        if(GdiplusStartup(&gdiplusToken, &startup, nullptr) != Ok) return false;
        gdiplusReady = true;
    }
    Bitmap bitmap(INT(kWidth), INT(kHeight), INT(kWidth * 4), PixelFormat32bppPARGB, pixels);
    if(bitmap.GetLastStatus() != Ok) return false;
    Graphics g(&bitmap);
    g.SetSmoothingMode(SmoothingModeAntiAlias);
    g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
    g.Clear(Color(200, 16, 18, 22));
    SolidBrush white(Color(255, 236, 240, 246)), grey(Color(255, 160, 166, 176)), accent(Color(255, 240, 150, 40));
    Font big(L"Segoe UI", 56, FontStyleBold, UnitPixel), fine(L"Segoe UI", 28, FontStyleRegular, UnitPixel);
    wchar_t line[96];
    const double fps = stats.frameMs > 0 ? 1000.0 / stats.frameMs : 0;
    swprintf_s(line, L"%.0f fps", fps);
    g.DrawString(line, -1, &big, PointF(20, 8), &accent);
    swprintf_s(line, L"%.1f ms a frame, worst %.1f ms", stats.frameMs, stats.worstMs);
    g.DrawString(line, -1, &fine, PointF(22, 80), &white);
    if(stats.cockpit)
        swprintf_s(line, L"game + mod %.1f ms, both eyes %.1f ms", stats.workMs, stats.eyePassMs);
    else
        swprintf_s(line, L"game + mod %.1f ms (flat screen)", stats.workMs);
    g.DrawString(line, -1, &fine, PointF(22, 120), &grey);
    return g.GetLastStatus() == Ok;
}

} // namespace dirt1vr::perf
