using System.Globalization;

namespace DiRT1VR;

// DLSS 5 Neural Rendering on the monitor (Photo Mode, optionally while driving), ported from DiRT2VR.
// The player supplies NVIDIA's runtime; DiRT 1 VR only ships the x64 helper that loads it
// (renderer\dirt1vr-neural-helper.exe with its caller shim, tools/neural-helper).
internal static class NeuralRendering
{
    public const string RuntimeFile = "nvngx_dlssnr.dll";
    public const string HelperFile = "dirt1vr-neural-helper.exe";
    public const string ShimFile = "nvngx.dll_dirt1vr.dll";

    public static bool Valid(string? folder) =>
        !string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder.Trim()) && File.Exists(Path.Combine(folder.Trim(), RuntimeFile));

    public static string Describe(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "Off. DLSS 5 needs your own copy of NVIDIA's runtime (" + RuntimeFile + "); DiRT 1 VR does not include or download it.";
        if (!Path.IsPathFullyQualified(folder.Trim())) return "Use a full folder path.";
        if (!Valid(folder)) return RuntimeFile + " was not found in this folder.";
        return "Found " + RuntimeFile + ". On the monitor (Launch): N in Photo Mode, F8 while driving.";
    }

    // The renderer's DLSS 5 settings, for monitor sessions only (VR never gets them).
    public static void Add(Dictionary<string, string> environment, LauncherSettings s)
    {
        if (!Valid(s.NeuralRuntimeFolder)) return;
        static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
        environment["DIRT1VR_NEURAL_RUNTIME"] = s.NeuralRuntimeFolder!.Trim();
        if (s.NeuralWhileDriving) environment["DIRT1VR_NEURAL_LIVE"] = "1";
        environment["DIRT1VR_NEURAL_STYLE"] = Number(Math.Clamp(s.NeuralStyle, 0, 2));
        environment["DIRT1VR_NEURAL_STRENGTH"] = Number(Math.Clamp(s.NeuralStrength, 0, 200));
        environment["DIRT1VR_NEURAL_TONE"] = Number(Math.Clamp(s.NeuralTone, 0, 200));
        environment["DIRT1VR_NEURAL_DETAIL"] = Number(Math.Clamp(s.NeuralDetail, 0, 200));
        environment["DIRT1VR_NEURAL_PASSES"] = Number(Math.Clamp(s.NeuralPasses, 1, 3));
        environment["DIRT1VR_NEURAL_MIX"] = Number(Math.Clamp(s.NeuralMix, 0, 100));
        environment["DIRT1VR_NEURAL_RESOLUTION"] = Number(Math.Clamp(s.NeuralResolution, 50, 100));
        environment["DIRT1VR_NEURAL_FOVEATION"] = Number(s.NeuralFoveation <= 0 ? 0 : Math.Clamp(s.NeuralFoveation, 30, 80));
    }

    // Style list order in the launcher: Natural (1), Standard (0), Cinematic (2).
    public static readonly string[] Styles = ["Natural", "Standard", "Cinematic"];
    public static int StyleIndex(int style) => style == 0 ? 1 : style == 2 ? 2 : 0;
    public static int StyleValue(int index) => index == 1 ? 0 : index == 2 ? 2 : 1;
}
