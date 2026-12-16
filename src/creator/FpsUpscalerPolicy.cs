using System;

namespace CreatorToolkit;

internal enum FpsUpscaleBackend
{
    Off = 0,
    DLSS = 1,
    FSR2 = 2,
    STP = 3,
    TAAU = 4
}

internal enum FpsUpscalePreset
{
    NativeAA = 0,         // 100% (DLAA / FSR2 Native AA / 100% STP)
    Quality = 1,          // 67%
    Balanced = 2,         // 58%
    Performance = 3,      // 50%
    UltraPerformance = 4, // 50% safe min (or optimal DLSS/FSR2 ultra)
    Custom = 5            // User-specified CustomScalePercent (50..100%)
}

// Per-camera HDRP RenderGraph pass culling flags (via HDAdditionalCameraData.m_RenderingPathCustomFrameSettings).
[Flags]
internal enum FpsFramePassMask
{
    None = 0,
    SSR = 1 << 0,
    SSAO = 1 << 1,
    SSGI = 1 << 2,
    ContactShadows = 1 << 3,
    SubsurfaceScattering = 1 << 4,
    Volumetrics = 1 << 5,
    VolumetricClouds = 1 << 6,
    Decals = 1 << 7,
    Distortion = 1 << 8,
    PostFxLite = 1 << 9,
    Bloom = 1 << 10,
    PlanarReflections = 1 << 11,
    All = (1 << 12) - 1
}

// Pure policy request for Upscaling, FG-Ready Clean Frames, Adaptive DRS, and HDRP FrameSettings pass culling.
internal readonly record struct FpsUpscalerRequest(
    FpsUpscaleBackend Backend,
    FpsUpscalePreset Preset,
    int CustomScalePercent,
    int SharpnessPercent,
    bool FgCleanFrames,
    bool AdaptiveDrs,
    FpsFramePassMask DisabledPasses)
{
    internal static FpsUpscalerRequest Off => new(
        FpsUpscaleBackend.Off,
        FpsUpscalePreset.Quality,
        75,
        50,
        false,
        false,
        FpsFramePassMask.None);

    // Balanced preset keeps native-looking visuals while culling heavy indirect/volumetric passes
    // when explicitly chosen; upscaling stays user-driven unless enabled.
    internal static FpsUpscalerRequest BalancedPasses => new(
        FpsUpscaleBackend.Off,
        FpsUpscalePreset.Quality,
        75,
        50,
        false,
        false,
        FpsFramePassMask.SSGI | FpsFramePassMask.ContactShadows | FpsFramePassMask.Distortion);

    internal static FpsUpscalerRequest MaximumPasses => new(
        FpsUpscaleBackend.Off,
        FpsUpscalePreset.Performance,
        65,
        50,
        true,
        true,
        FpsFramePassMask.SSR | FpsFramePassMask.SSAO | FpsFramePassMask.SSGI |
        FpsFramePassMask.ContactShadows | FpsFramePassMask.SubsurfaceScattering |
        FpsFramePassMask.Volumetrics | FpsFramePassMask.VolumetricClouds |
        FpsFramePassMask.Decals | FpsFramePassMask.Distortion |
        FpsFramePassMask.PostFxLite | FpsFramePassMask.PlanarReflections);

    internal FpsUpscalerRequest Clamped() => new(
        Enum.IsDefined(typeof(FpsUpscaleBackend), Backend) ? Backend : FpsUpscaleBackend.Off,
        Enum.IsDefined(typeof(FpsUpscalePreset), Preset) ? Preset : FpsUpscalePreset.Quality,
        FpsUpscalerPolicy.ClampScale(CustomScalePercent),
        FpsUpscalerPolicy.ClampSharpness(SharpnessPercent),
        FgCleanFrames,
        AdaptiveDrs,
        DisabledPasses & FpsFramePassMask.All);

    internal bool Any => Backend != FpsUpscaleBackend.Off || FgCleanFrames || DisabledPasses != FpsFramePassMask.None;
}

internal static class FpsUpscalerPolicy
{
    internal const int MinScalePercent = 50;
    internal const int MaxScalePercent = 100;
    internal static readonly int[] ScalePresets = { 100, 85, 75, 67, 58, 50 };
    internal static readonly int[] SharpnessPresets = { 0, 25, 50, 75, 100 };

    internal static int ClampScale(int percent) => percent <= 0 ? 75 : Math.Clamp(percent, MinScalePercent, MaxScalePercent);
    internal static int ClampSharpness(int percent) => Math.Clamp(percent, 0, 100);

    internal static int ResolveRenderPercent(FpsUpscaleBackend backend, FpsUpscalePreset preset, int customPercent)
    {
        if (backend == FpsUpscaleBackend.Off) return 100;
        return preset switch
        {
            FpsUpscalePreset.NativeAA => 100,
            FpsUpscalePreset.Quality => 67,
            FpsUpscalePreset.Balanced => 58,
            FpsUpscalePreset.Performance => 50,
            FpsUpscalePreset.UltraPerformance => 50, // Safe readable floor for 3D + crisp native UI
            _ => ClampScale(customPercent)
        };
    }

    // Smooth monotone render-scale step-down driven by Adaptive FPS Target tiers (0..4).
    // Never raises render percentage above the user's configured baseline.
    internal static int ResolveAdaptiveRenderPercent(int baselinePercent, int adaptiveTier, bool adaptiveDrsEnabled)
    {
        int b = ClampScale(baselinePercent);
        if (!adaptiveDrsEnabled) return b;
        int tierCap = Math.Clamp(adaptiveTier, 0, 4) switch
        {
            0 => 100,
            1 => 85,
            2 => 75,
            3 => 65,
            _ => 55
        };
        return Math.Clamp(Math.Min(b, tierCap), MinScalePercent, b);
    }

    // Verified enum integer values from SR2 refs/UnityEngine.NVIDIAModule.dll (DLSSQuality):
    // MaximumPerformance = 0, Balanced = 1, MaximumQuality = 2, UltraPerformance = 3.
    internal static uint DlssQualityValue(FpsUpscalePreset preset) => preset switch
    {
        FpsUpscalePreset.NativeAA => 2u,         // MaximumQuality at 100% = DLAA
        FpsUpscalePreset.Quality => 2u,          // MaximumQuality
        FpsUpscalePreset.Balanced => 1u,         // Balanced
        FpsUpscalePreset.Performance => 0u,      // MaximumPerformance
        FpsUpscalePreset.UltraPerformance => 3u, // UltraPerformance
        _ => 2u
    };

    // Verified enum integer values from SR2 refs/UnityEngine.AMDModule.dll (FSR2Quality):
    // Quality = 0, Balanced = 1, Performance = 2, UltraPerformance = 3.
    internal static uint Fsr2QualityValue(FpsUpscalePreset preset) => preset switch
    {
        FpsUpscalePreset.NativeAA => 0u,         // Quality at 100% = FSR2 Native AA
        FpsUpscalePreset.Quality => 0u,          // Quality
        FpsUpscalePreset.Balanced => 1u,         // Balanced
        FpsUpscalePreset.Performance => 2u,      // Performance
        FpsUpscalePreset.UltraPerformance => 3u, // UltraPerformance
        _ => 0u
    };

    internal static bool IsBackendSupported(FpsUpscaleBackend backend, bool dlssDetected, bool fsr2Detected, bool stpSupported) => backend switch
    {
        FpsUpscaleBackend.Off => true,
        FpsUpscaleBackend.DLSS => dlssDetected,
        FpsUpscaleBackend.FSR2 => fsr2Detected,
        FpsUpscaleBackend.STP => stpSupported,
        FpsUpscaleBackend.TAAU => true,
        _ => false
    };

    internal static FpsUpscaleBackend BestAvailable(FpsUpscaleBackend requested, bool dlssDetected, bool fsr2Detected, bool stpSupported)
    {
        if (IsBackendSupported(requested, dlssDetected, fsr2Detected, stpSupported)) return requested;
        if (requested == FpsUpscaleBackend.DLSS && fsr2Detected) return FpsUpscaleBackend.FSR2;
        if (stpSupported) return FpsUpscaleBackend.STP;
        return FpsUpscaleBackend.TAAU;
    }

    internal static bool UseFullResUpscaler(FpsUpscaleBackend backend, int renderPercent) =>
        backend is FpsUpscaleBackend.DLSS or FpsUpscaleBackend.FSR2 && renderPercent >= 100;

    internal static int CountDisabledPasses(FpsFramePassMask mask)
    {
        uint v = (uint)(mask & FpsFramePassMask.All);
        int c = 0;
        while (v != 0) { v &= v - 1; c++; }
        return c;
    }
}
