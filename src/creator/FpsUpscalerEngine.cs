using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace CreatorToolkit;

// Native Unity 6 HDRP Upscaling (NVIDIA DLSS SR / DLAA, AMD FSR 2, Unity 6 STP, TAAU),
// Low-Latency Frame Pacing (for NVIDIA Smooth Motion / AMD AFMF 2 / Lossless Scaling FG),
// and per-camera HDRP RenderGraph FrameSettings pass culling.
//
// Crash-safety contract:
// - NEVER invokes Il2CppInterop's broken `RenderPipelineSettings.dynamicResolutionSettings` setter
//   (which emits Unsafe.CopyBlock with `ref *(uint*)null` and caused 0xc0000005 in v0.6.0).
// - Resolves exact IL2CPP field offsets dynamically, self-verifies 7 baseline fields bit-for-bit
//   against the managed getter before writing a single byte (fail-closed on any mismatch), and
//   writes ONLY verified primitive scalar fields (bool / byte / uint / float) in-place.
// - Mutates `advancedUpscalersByPriority` via managed List<AdvancedUpscalers> methods only.
// - Touches ONLY `Camera.main` (never UI cameras), keeping all HUD/UI 100% sharp at native res.
// - Uses pure unmanaged blittable FrameSettings / FrameSettingsOverrideMask structs for pass culling.
internal sealed class FpsUpscalerEngine
{
    private readonly struct DrsFieldOffsets
    {
        internal readonly bool Valid;
        internal readonly int BoxHeader;
        internal readonly int RpsOffset, DrsOffset;
        internal readonly int Enabled, UseMipBias, DlssQuality, DlssOptimal, DlssSharpness;
        internal readonly int Fsr2EnableSharp, Fsr2Sharpness, Fsr2Optimal, Fsr2Quality;
        internal readonly int FsrOverrideSharp, FsrSharpness;
        internal readonly int MaxPct, MinPct, DynResType, UpsampleFilter, ForceRes, ForcedPct, EnableDlss;

        private DrsFieldOffsets(
            bool valid, int boxHeader, int rpsOffset, int drsOffset,
            int enabled, int useMipBias, int dlssQuality, int dlssOptimal, int dlssSharpness,
            int fsr2EnableSharp, int fsr2Sharpness, int fsr2Optimal, int fsr2Quality,
            int fsrOverrideSharp, int fsrSharpness,
            int maxPct, int minPct, int dynResType, int upsampleFilter, int forceRes, int forcedPct, int enableDlss)
        {
            Valid = valid; BoxHeader = boxHeader; RpsOffset = rpsOffset; DrsOffset = drsOffset;
            Enabled = enabled; UseMipBias = useMipBias; DlssQuality = dlssQuality; DlssOptimal = dlssOptimal; DlssSharpness = dlssSharpness;
            Fsr2EnableSharp = fsr2EnableSharp; Fsr2Sharpness = fsr2Sharpness; Fsr2Optimal = fsr2Optimal; Fsr2Quality = fsr2Quality;
            FsrOverrideSharp = fsrOverrideSharp; FsrSharpness = fsrSharpness;
            MaxPct = maxPct; MinPct = minPct; DynResType = dynResType; UpsampleFilter = upsampleFilter; ForceRes = forceRes; ForcedPct = forcedPct; EnableDlss = enableDlss;
        }

        internal static DrsFieldOffsets Resolve(HDRenderPipelineAsset asset)
        {
            try
            {
                IntPtr assetCls = Il2CppClassPointerStore<HDRenderPipelineAsset>.NativeClassPtr;
                IntPtr rpsCls = Il2CppClassPointerStore<RenderPipelineSettings>.NativeClassPtr;
                IntPtr drsCls = Il2CppClassPointerStore<GlobalDynamicResolutionSettings>.NativeClassPtr;
                if (assetCls == IntPtr.Zero || rpsCls == IntPtr.Zero || drsCls == IntPtr.Zero) return default;

                var boxedRps = asset.currentPlatformRenderPipelineSettings;
                if (boxedRps == null || boxedRps.Pointer == IntPtr.Zero) return default;
                int boxHeader = (int)((long)IL2CPP.il2cpp_object_unbox(boxedRps.Pointer) - (long)boxedRps.Pointer);
                if (boxHeader < 8 || boxHeader > 32) return default;

                int FieldOff(IntPtr cls, string name, bool unbox)
                {
                    IntPtr f = IL2CPP.GetIl2CppField(cls, name);
                    if (f == IntPtr.Zero) return -1;
                    int raw = (int)IL2CPP.il2cpp_field_get_offset(f);
                    return unbox ? raw - boxHeader : raw;
                }

                int rpsOff = FieldOff(assetCls, "m_RenderPipelineSettings", false);
                int drsOff = FieldOff(rpsCls, "dynamicResolutionSettings", true);
                int enabled = FieldOff(drsCls, "enabled", true);
                int useMipBias = FieldOff(drsCls, "useMipBias", true);
                int dlssQuality = FieldOff(drsCls, "DLSSPerfQualitySetting", true);
                int dlssOptimal = FieldOff(drsCls, "DLSSUseOptimalSettings", true);
                int dlssSharp = FieldOff(drsCls, "DLSSSharpness", true);
                int fsr2EnSharp = FieldOff(drsCls, "FSR2EnableSharpness", true);
                int fsr2Sharp = FieldOff(drsCls, "FSR2Sharpness", true);
                int fsr2Opt = FieldOff(drsCls, "FSR2UseOptimalSettings", true);
                int fsr2Qual = FieldOff(drsCls, "FSR2QualitySetting", true);
                int fsrOvSharp = FieldOff(drsCls, "fsrOverrideSharpness", true);
                int fsrSharp = FieldOff(drsCls, "fsrSharpness", true);
                int maxPct = FieldOff(drsCls, "maxPercentage", true);
                int minPct = FieldOff(drsCls, "minPercentage", true);
                int dynResType = FieldOff(drsCls, "dynResType", true);
                int filter = FieldOff(drsCls, "upsampleFilter", true);
                int forceRes = FieldOff(drsCls, "forceResolution", true);
                int forcedPct = FieldOff(drsCls, "forcedPercentage", true);
                int enableDlss = FieldOff(drsCls, "enableDLSS", true);

                if (rpsOff < 0 || drsOff < 0 || enabled < 0 || useMipBias < 0 || dlssQuality < 0 ||
                    dlssOptimal < 0 || dlssSharp < 0 || fsr2EnSharp < 0 || fsr2Sharp < 0 || fsr2Opt < 0 ||
                    fsr2Qual < 0 || fsrOvSharp < 0 || fsrSharp < 0 || maxPct < 0 || minPct < 0 ||
                    dynResType < 0 || filter < 0 || forceRes < 0 || forcedPct < 0 || enableDlss < 0)
                    return default;

                return new DrsFieldOffsets(
                    true, boxHeader, rpsOff, drsOff,
                    enabled, useMipBias, dlssQuality, dlssOptimal, dlssSharp,
                    fsr2EnSharp, fsr2Sharp, fsr2Opt, fsr2Qual,
                    fsrOvSharp, fsrSharp,
                    maxPct, minPct, dynResType, filter, forceRes, forcedPct, enableDlss);
            }
            catch { return default; }
        }
    }

    private sealed class DrsSnapshot
    {
        internal HDRenderPipelineAsset Asset;
        internal IntPtr DrsAddr;
        internal bool Enabled, UseMipBias, DlssOptimal, Fsr2EnableSharp, Fsr2Optimal, FsrOverrideSharp, ForceRes, EnableDlss;
        internal uint DlssQuality, Fsr2Quality;
        internal float DlssSharpness, Fsr2Sharpness, FsrSharpness, MaxPct, MinPct, ForcedPct;
        internal byte DynResType, UpsampleFilter;
        internal AdvancedUpscalers[] OrigPriority;
    }

    private sealed class CameraDrsSnapshot
    {
        internal Camera Cam;
        internal HDAdditionalCameraData Hd;
        internal bool CamAllowDrs, HdAllowDrs;
        internal bool AllowDlss, DlssCustomQual, DlssCustomAttr, DlssOptimal;
        internal uint DlssQuality;
        internal float DlssSharpness;
        internal bool AllowFsr2, Fsr2CustomQual, Fsr2CustomAttr, Fsr2Optimal, Fsr2EnableSharp;
        internal uint Fsr2Quality;
        internal float Fsr2Sharpness;
        internal bool FsrOverrideSharp;
        internal float FsrSharpness;
        internal bool OrigRunOnFullRes;
        internal DynamicResUpscaleFilter OrigFilter;
    }

    private sealed class FrameSettingsSnapshot
    {
        internal HDAdditionalCameraData Hd;
        internal bool OrigCustom;
        internal FrameSettings OrigSettings;
        internal FrameSettingsOverrideMask OrigMask;
    }

    private readonly ToolkitMod _app;
    private DrsFieldOffsets _offsets;
    private bool _probed;
    private DrsSnapshot _drsLease;
    private CameraDrsSnapshot _camDrsLease;
    private FrameSettingsSnapshot _frameLease;
    private FpsUpscalerRequest _request = FpsUpscalerRequest.Off;
    private int _activeRenderPercent = 100;
    private float _nextReadback;
    private bool _suspendedForNativeUi;

    // Hardware & pipeline capability probe results (read-only)
    internal bool DlssDetected { get; private set; }
    internal bool Fsr2Detected { get; private set; }
    internal bool StpSupported { get; private set; }
    internal string StpReason { get; private set; } = "pending";
    internal bool NativeFgDetected { get; private set; }
    internal bool DrsWriteVerified { get; private set; }
    internal string DrsWriteReason { get; private set; } = "pending";

    // Live runtime readback
    internal FpsUpscalerRequest Request => _request;
    internal FpsUpscaleBackend ActiveBackend { get; private set; } = FpsUpscaleBackend.Off;
    internal int ActiveRenderPercent => _activeRenderPercent;
    internal float ResolvedScale { get; private set; } = 1f;
    internal Vector2Int ScaledSize { get; private set; }
    internal bool AnyAdvancedActive { get; private set; }
    internal bool LiveDlssActive { get; private set; }
    internal bool LiveFsr2Active { get; private set; }
    internal bool LiveStpActive { get; private set; }
    internal int DisabledPassCount => FpsUpscalerPolicy.CountDisabledPasses(EffectivePasses);
    internal bool FgCleanFramesActive => _request.FgCleanFrames && _frameLease != null;
    internal bool SuspendedForNativeUi => _suspendedForNativeUi;
    internal bool Active => _request.Any || _drsLease != null || _camDrsLease != null || _frameLease != null;
    internal int Conflicts { get; private set; }
    internal string Status { get; private set; } = "";

    private FpsFramePassMask EffectivePasses =>
        _request.DisabledPasses | (_request.FgCleanFrames ? FpsFramePassMask.PostFxLite : FpsFramePassMask.None);

    internal FpsUpscalerEngine(ToolkitMod app) => _app = app;

    private static bool Live(UnityEngine.Object o) => o != null && !o.WasCollected;

    internal void EnsureProbed()
    {
        if (_probed) return;
        _probed = true;
        try
        {
            try { HDDynamicResolutionPlatformCapabilities.SetupFeatures(); } catch { }
            bool nvLoaded = false;
            try { nvLoaded = UnityEngine.NVIDIA.NVUnityPlugin.IsLoaded(); } catch { }
            bool amdLoaded = false;
            try { amdLoaded = UnityEngine.AMD.AMDUnityPlugin.IsLoaded(); } catch { }

            bool dlssCap = false;
            try { dlssCap = HDDynamicResolutionPlatformCapabilities.DLSSDetected; } catch { }
            bool fsr2Cap = false;
            try { fsr2Cap = HDDynamicResolutionPlatformCapabilities.FSR2Detected; } catch { }

            DlssDetected = dlssCap && nvLoaded;
            Fsr2Detected = fsr2Cap && amdLoaded;
            // STP.IsSupported() checks GPU feature level only; SR2 strips STP compute shaders so verify
            // STP.RuntimeResources shaders are actually present before ever offering STP.
            bool stpReady = false;
            string stpReason = "unsupported";
            try
            {
                if (!STP.IsSupported())
                {
                    stpReason = "gpu-unsupported";
                }
                else if (!GraphicsSettings.TryGetRenderPipelineSettings<STP.RuntimeResources>(out var stpRes) ||
                         stpRes == null || stpRes.WasCollected)
                {
                    stpReason = "no-runtime-resources";
                }
                else if (!Live(stpRes.setupCS) || !Live(stpRes.preTaaCS) || !Live(stpRes.taaCS))
                {
                    stpReason = "stripped-compute-shaders";
                }
                else
                {
                    stpReady = true;
                    stpReason = "ready";
                }
            }
            catch (Exception ex) { stpReady = false; stpReason = "probe-error:" + ex.GetType().Name; }
            StpSupported = stpReady;
            StpReason = stpReason;

            // Honest check for native DLSS Frame Generation / Streamline binaries in game root or Plugins.
            string gameDir = Path.GetDirectoryName(Application.dataPath) ?? "";
            string pluginsDir = Path.Combine(Application.dataPath ?? "", "Plugins", "x86_64");
            NativeFgDetected =
                ExistsAny(gameDir, "nvngx_dlssg.dll", "sl.dlss_g.dll", "ffx_fsr3upscaler_x64.dll") ||
                ExistsAny(pluginsDir, "nvngx_dlssg.dll", "sl.dlss_g.dll", "ffx_fsr3upscaler_x64.dll");

            // Self-verify safe in-place DRS field offsets without mutating a single byte.
            var asset = GraphicsSettings.currentRenderPipeline?.TryCast<HDRenderPipelineAsset>();
            if (Live(asset))
            {
                _offsets = DrsFieldOffsets.Resolve(asset);
                if (_offsets.Valid && TryLocateVerifiedDrs(asset, out _))
                {
                    DrsWriteVerified = true;
                    DrsWriteReason = "verified";
                }
                else
                {
                    DrsWriteVerified = false;
                    DrsWriteReason = "offset-mismatch";
                }
            }
            else
            {
                DrsWriteVerified = false;
                DrsWriteReason = "no-hdrp-asset";
            }
        }
        catch (Exception e)
        {
            DrsWriteVerified = false;
            DrsWriteReason = "probe-error:" + e.GetType().Name;
        }
    }

    private static bool ExistsAny(string dir, params string[] files)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
        foreach (string f in files) if (File.Exists(Path.Combine(dir, f))) return true;
        return false;
    }

    private unsafe bool TryLocateVerifiedDrs(HDRenderPipelineAsset asset, out IntPtr drsAddr)
    {
        drsAddr = IntPtr.Zero;
        if (!_offsets.Valid || !Live(asset) || asset.Pointer == IntPtr.Zero) return false;
        try
        {
            var managed = asset.currentPlatformRenderPipelineSettings.dynamicResolutionSettings;
            IntPtr cand = IntPtr.Add(IntPtr.Add(asset.Pointer, _offsets.RpsOffset), _offsets.DrsOffset);
            if (cand == IntPtr.Zero) return false;

            // Strict 7-field bit-for-bit verification before ANY write is ever permitted.
            bool ok =
                *(bool*)IntPtr.Add(cand, _offsets.Enabled) == managed.enabled &&
                *(bool*)IntPtr.Add(cand, _offsets.UseMipBias) == managed.useMipBias &&
                *(float*)IntPtr.Add(cand, _offsets.MinPct) == managed.minPercentage &&
                *(float*)IntPtr.Add(cand, _offsets.MaxPct) == managed.maxPercentage &&
                *(float*)IntPtr.Add(cand, _offsets.ForcedPct) == managed.forcedPercentage &&
                *(byte*)IntPtr.Add(cand, _offsets.DynResType) == (byte)managed.dynResType &&
                *(byte*)IntPtr.Add(cand, _offsets.UpsampleFilter) == (byte)managed.upsampleFilter &&
                *(bool*)IntPtr.Add(cand, _offsets.EnableDlss) == managed.enableDLSS;

            if (!ok) return false;
            drsAddr = cand;
            return true;
        }
        catch { return false; }
    }

    internal void Apply(FpsUpscalerRequest request, int adaptiveTier = 0)
    {
        EnsureProbed();
        request = request.Clamped();
        _request = request;

        if (!request.Any)
        {
            Restore();
            return;
        }

        // 1. Per-Camera HDRP RenderGraph FrameSettings Pass Culling + FG Clean Frames
        //    (NOTE: Never write QualitySettings.maxQueuedFrames=1 in SR2 DX11+HDRP — stalls GPU pipeline -49% FPS!)
        ApplyFrameSettings(request.DisabledPasses, request.FgCleanFrames);

        // 2. Upscaling (DLSS / DLAA / FSR 2 / STP if shaders present / TAAU)
        if (request.Backend != FpsUpscaleBackend.Off)
        {
            if (NativeScreenSpaceUiOpen(_app))
            {
                _suspendedForNativeUi = true;
                RestoreUpscaler();
            }
            else
            {
                _suspendedForNativeUi = false;
                var resolved = FpsUpscalerPolicy.BestAvailable(request.Backend, DlssDetected, Fsr2Detected, StpSupported);
                int basePct = FpsUpscalerPolicy.ResolveRenderPercent(resolved, request.Preset, request.CustomScalePercent);
                int targetPct = FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(basePct, adaptiveTier, request.AdaptiveDrs);
                ApplyUpscaler(resolved, request.Preset, targetPct, request.SharpnessPercent);
            }
        }
        else
        {
            _suspendedForNativeUi = false;
            RestoreUpscaler();
        }

        RefreshReadback();
        UpdateStatus();
    }

    internal void UpdateAdaptiveTier(int adaptiveTier)
    {
        if (!_request.AdaptiveDrs || _request.Backend == FpsUpscaleBackend.Off || _drsLease == null) return;
        int basePct = FpsUpscalerPolicy.ResolveRenderPercent(ActiveBackend, _request.Preset, _request.CustomScalePercent);
        int nextPct = FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(basePct, adaptiveTier, true);
        if (nextPct == _activeRenderPercent) return;
        WriteLiveRenderPercent(nextPct);
    }

    private static bool NativeScreenSpaceUiOpen(ToolkitMod app)
    {
        try
        {
            if (NativeUiPriority.HasNativeFocus) return true;
            if (app?.Map != null && app.Map.NativeMapOpen) return true;
            if (Time.timeScale == 0f) return true;
            int count = SceneManager.sceneCount;
            for (int i = 0; i < count; i++)
            {
                var sc = SceneManager.GetSceneAt(i);
                if (!sc.IsValid()) continue;
                string name = sc.name;
                if (!string.IsNullOrEmpty(name) && name.StartsWith("MenuLayer_", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch { return true; }
        return false;
    }

    // Runs every frame (including during additive MenuLayer_* scene load when Ready is briefly false):
    // SR2's Options/Pedia/Pause menus render on a ScreenSpace-Camera Canvas using SDFUI/SDFRoundedRectangle
    // and RectMask2D, which break if HDRP dynamic resolution (<100%) scales Camera.main's _ScreenParams.
    // Automatically suspend dynamic resolution while any native modal/menu UI is open, and seamlessly
    // resume the requested upscaler once 3D gameplay resumes.
    internal void TickNativeUiGuard()
    {
        if (ModInterop.SlimeFpsPresent) return;
        if (_request.Backend == FpsUpscaleBackend.Off)
        {
            _suspendedForNativeUi = false;
            return;
        }

        if (NativeScreenSpaceUiOpen(_app))
        {
            if (!_suspendedForNativeUi)
            {
                _suspendedForNativeUi = true;
                if (_drsLease != null || _camDrsLease != null)
                    RestoreUpscaler();
                UpdateStatus();
            }
            return;
        }

        if (_suspendedForNativeUi && (_app == null || _app.Ready))
        {
            _suspendedForNativeUi = false;
            var resolved = FpsUpscalerPolicy.BestAvailable(_request.Backend, DlssDetected, Fsr2Detected, StpSupported);
            int basePct = FpsUpscalerPolicy.ResolveRenderPercent(resolved, _request.Preset, _request.CustomScalePercent);
            int tier = _app?.Optimization?.Deep?.AdaptiveTier ?? 0;
            int targetPct = FpsUpscalerPolicy.ResolveAdaptiveRenderPercent(basePct, tier, _request.AdaptiveDrs);
            ApplyUpscaler(resolved, _request.Preset, targetPct, _request.SharpnessPercent);
            RefreshReadback();
            UpdateStatus();
        }
    }

    internal void RefreshLocalizedStatus() => UpdateStatus();

    internal void Tick()
    {
        if (!Active) return;
        TickNativeUiGuard();
        if (!_app.Ready) return;
        // Re-apply camera-specific FrameSettings / Upscaler if Camera.main changed after scene load
        var cam = Camera.main;
        if (Live(cam))
        {
            var hd = cam.GetComponent<HDAdditionalCameraData>();
            if (Live(hd))
            {
                if ((_request.DisabledPasses != FpsFramePassMask.None || _request.FgCleanFrames) &&
                    (_frameLease == null || !Live(_frameLease.Hd) || _frameLease.Hd.Pointer != hd.Pointer))
                    ApplyFrameSettings(_request.DisabledPasses, _request.FgCleanFrames);

                if (!_suspendedForNativeUi && _request.Backend != FpsUpscaleBackend.Off &&
                    (_camDrsLease == null || !Live(_camDrsLease.Cam) || _camDrsLease.Cam.Pointer != cam.Pointer))
                {
                    var resolved = FpsUpscalerPolicy.BestAvailable(_request.Backend, DlssDetected, Fsr2Detected, StpSupported);
                    ApplyUpscaler(resolved, _request.Preset, _activeRenderPercent, _request.SharpnessPercent);
                }
            }
        }

        float now = Time.unscaledTime;
        if (now >= _nextReadback)
        {
            _nextReadback = now + 0.5f;
            RefreshReadback();
        }
    }

    // ── HDRP RenderGraph FrameSettings Pass Culling + FG Clean Frames ────────────────────
    private void ApplyFrameSettings(FpsFramePassMask passes, bool fgCleanFrames)
    {
        bool any = passes != FpsFramePassMask.None || fgCleanFrames;
        if (!any) { RestoreFrameSettings(); return; }

        var cam = Camera.main;
        if (!Live(cam)) return;
        var hd = cam.GetComponent<HDAdditionalCameraData>();
        if (!Live(hd)) return;

        if (_frameLease != null && (!Live(_frameLease.Hd) || _frameLease.Hd.Pointer != hd.Pointer))
            RestoreFrameSettings();

        if (_frameLease == null)
        {
            _frameLease = new FrameSettingsSnapshot
            {
                Hd = hd,
                OrigCustom = hd.customRenderingSettings,
                OrigSettings = hd.m_RenderingPathCustomFrameSettings,
                OrigMask = hd.renderingPathCustomFrameSettingsOverrideMask
            };
        }

        try
        {
            FrameSettings fs = _frameLease.OrigSettings;
            FrameSettingsOverrideMask mask = _frameLease.OrigMask;

            void DisableField(FrameSettingsField field)
            {
                mask.mask[(uint)field] = true;
                fs.SetEnabled(field, false);
            }

            if ((passes & FpsFramePassMask.SSR) != 0)
            {
                DisableField(FrameSettingsField.SSR);
                DisableField(FrameSettingsField.TransparentSSR);
            }
            if ((passes & FpsFramePassMask.SSAO) != 0)
                DisableField(FrameSettingsField.SSAO);
            if ((passes & FpsFramePassMask.SSGI) != 0)
                DisableField(FrameSettingsField.SSGI);
            if ((passes & FpsFramePassMask.ContactShadows) != 0)
                DisableField(FrameSettingsField.ContactShadows);
            if ((passes & FpsFramePassMask.SubsurfaceScattering) != 0)
            {
                // Disable light transmission only — disabling FrameSettingsField.SubsurfaceScattering under SR2's
                // MSAA HDRP pipeline skips sssBuffer allocation and throws ArgumentException in ResolveMSAAColor.
                DisableField(FrameSettingsField.Transmission);
            }
            if ((passes & FpsFramePassMask.Volumetrics) != 0)
            {
                DisableField(FrameSettingsField.Volumetrics);
                DisableField(FrameSettingsField.ReprojectionForVolumetrics);
            }
            if ((passes & FpsFramePassMask.VolumetricClouds) != 0)
            {
                DisableField(FrameSettingsField.VolumetricClouds);
                DisableField(FrameSettingsField.FullResolutionCloudsForSky);
            }
            if ((passes & FpsFramePassMask.Decals) != 0)
                DisableField(FrameSettingsField.Decals);
            if ((passes & FpsFramePassMask.Distortion) != 0)
            {
                DisableField(FrameSettingsField.Distortion);
                DisableField(FrameSettingsField.RoughDistortion);
                DisableField(FrameSettingsField.Refraction);
            }
            if ((passes & FpsFramePassMask.PostFxLite) != 0 || fgCleanFrames)
            {
                DisableField(FrameSettingsField.MotionBlur);
                DisableField(FrameSettingsField.DepthOfField);
                DisableField(FrameSettingsField.FilmGrain);
                DisableField(FrameSettingsField.ChromaticAberration);
                DisableField(FrameSettingsField.LensDistortion);
                DisableField(FrameSettingsField.LensFlareScreenSpace);
                DisableField(FrameSettingsField.LensFlareDataDriven);
                if ((passes & FpsFramePassMask.PostFxLite) != 0)
                    DisableField(FrameSettingsField.Vignette);
            }
            if ((passes & FpsFramePassMask.Bloom) != 0)
                DisableField(FrameSettingsField.Bloom);
            if ((passes & FpsFramePassMask.PlanarReflections) != 0)
            {
                DisableField(FrameSettingsField.PlanarProbe);
                DisableField(FrameSettingsField.ReflectionProbe);
            }

            hd.customRenderingSettings = true;
            hd.m_RenderingPathCustomFrameSettings = fs;
            hd.renderingPathCustomFrameSettingsOverrideMask = mask;
        }
        catch (Exception e)
        {
            _app.Fail("fps frame settings", e);
            RestoreFrameSettings();
        }
    }

    private void RestoreFrameSettings()
    {
        var snap = _frameLease;
        _frameLease = null;
        if (snap == null || !Live(snap.Hd)) return;
        try
        {
            snap.Hd.m_RenderingPathCustomFrameSettings = snap.OrigSettings;
            snap.Hd.renderingPathCustomFrameSettingsOverrideMask = snap.OrigMask;
            snap.Hd.customRenderingSettings = snap.OrigCustom;
        }
        catch (Exception e) { _app.Fail("fps frame settings restore", e); }
    }

    // ── Native HDRP Upscaling (DLSS / DLAA / FSR 2 / STP / TAAU) ─────────────────────────
    private unsafe void ApplyUpscaler(FpsUpscaleBackend backend, FpsUpscalePreset preset, int renderPercent, int sharpnessPercent)
    {
        if (backend == FpsUpscaleBackend.STP && !StpSupported)
            backend = FpsUpscaleBackend.TAAU;

        if (!DrsWriteVerified)
        {
            ActiveBackend = FpsUpscaleBackend.Off;
            _activeRenderPercent = 100;
            return;
        }

        var asset = GraphicsSettings.currentRenderPipeline?.TryCast<HDRenderPipelineAsset>();
        var cam = Camera.main;
        if (!Live(asset) || !Live(cam)) return;
        var hd = cam.GetComponent<HDAdditionalCameraData>();
        if (!Live(hd)) return;

        // Snapshot HDRP asset DRS settings once before any edit
        if (_drsLease == null)
        {
            if (!TryLocateVerifiedDrs(asset, out IntPtr drsAddr))
            {
                DrsWriteVerified = false;
                DrsWriteReason = "verify-failed-on-apply";
                return;
            }
            var managed = asset.currentPlatformRenderPipelineSettings.dynamicResolutionSettings;
            AdvancedUpscalers[] origPrio = null;
            var prioList = managed.advancedUpscalersByPriority;
            if (prioList != null)
            {
                origPrio = new AdvancedUpscalers[prioList.Count];
                for (int i = 0; i < prioList.Count; i++) origPrio[i] = prioList[i];
            }
            _drsLease = new DrsSnapshot
            {
                Asset = asset,
                DrsAddr = drsAddr,
                Enabled = managed.enabled,
                UseMipBias = managed.useMipBias,
                DlssOptimal = managed.DLSSUseOptimalSettings,
                Fsr2EnableSharp = managed.FSR2EnableSharpness,
                Fsr2Optimal = managed.FSR2UseOptimalSettings,
                FsrOverrideSharp = managed.fsrOverrideSharpness,
                ForceRes = managed.forceResolution,
                EnableDlss = managed.enableDLSS,
                DlssQuality = managed.DLSSPerfQualitySetting,
                Fsr2Quality = managed.FSR2QualitySetting,
                DlssSharpness = managed.DLSSSharpness,
                Fsr2Sharpness = managed.FSR2Sharpness,
                FsrSharpness = managed.fsrSharpness,
                MaxPct = managed.maxPercentage,
                MinPct = managed.minPercentage,
                ForcedPct = managed.forcedPercentage,
                DynResType = (byte)managed.dynResType,
                UpsampleFilter = (byte)managed.upsampleFilter,
                OrigPriority = origPrio
            };
        }

        // Snapshot Camera.main + HDAdditionalCameraData once
        if (_camDrsLease != null && (!Live(_camDrsLease.Cam) || _camDrsLease.Cam.Pointer != cam.Pointer))
            RestoreCameraDrsOnly();

        if (_camDrsLease == null)
        {
            var handler = DynamicResolutionHandler.GetOrCreateDrsInstanceHandler(cam);
            _camDrsLease = new CameraDrsSnapshot
            {
                Cam = cam,
                Hd = hd,
                CamAllowDrs = cam.allowDynamicResolution,
                HdAllowDrs = hd.allowDynamicResolution,
                AllowDlss = hd.allowDeepLearningSuperSampling,
                DlssCustomQual = hd.deepLearningSuperSamplingUseCustomQualitySettings,
                DlssCustomAttr = hd.deepLearningSuperSamplingUseCustomAttributes,
                DlssOptimal = hd.deepLearningSuperSamplingUseOptimalSettings,
                DlssQuality = hd.deepLearningSuperSamplingQuality,
                DlssSharpness = hd.deepLearningSuperSamplingSharpening,
                AllowFsr2 = hd.allowFidelityFX2SuperResolution,
                Fsr2CustomQual = hd.fidelityFX2SuperResolutionUseCustomQualitySettings,
                Fsr2CustomAttr = hd.fidelityFX2SuperResolutionUseCustomAttributes,
                Fsr2Optimal = hd.fidelityFX2SuperResolutionUseOptimalSettings,
                Fsr2EnableSharp = hd.fidelityFX2SuperResolutionEnableSharpening,
                Fsr2Quality = hd.fidelityFX2SuperResolutionQuality,
                Fsr2Sharpness = hd.fidelityFX2SuperResolutionSharpening,
                FsrOverrideSharp = hd.fsrOverrideSharpness,
                FsrSharpness = hd.fsrSharpness,
                OrigRunOnFullRes = handler != null && handler.runUpscalerFilterOnFullResolution,
                OrigFilter = handler != null ? handler.filter : DynamicResUpscaleFilter.CatmullRom
            };
        }

        try
        {
            // Ensure partner upscaler pass object exists on the active HDRenderPipeline
            EnsurePartnerPass(backend);

            int pct = FpsUpscalerPolicy.ClampScale(renderPercent);
            float sharp01 = FpsUpscalerPolicy.ClampSharpness(sharpnessPercent) / 100f;
            uint dlssQ = FpsUpscalerPolicy.DlssQualityValue(preset);
            uint fsr2Q = FpsUpscalerPolicy.Fsr2QualityValue(preset);
            bool fullResFilter = FpsUpscalerPolicy.UseFullResUpscaler(backend, pct);

            // In-place primitive scalar writes into asset's embedded GlobalDynamicResolutionSettings
            // (zero Unsafe.CopyBlock, zero ref *(uint*)null, zero reference-field writes).
            IntPtr a = _drsLease.DrsAddr;
            *(bool*)IntPtr.Add(a, _offsets.Enabled) = true;
            *(bool*)IntPtr.Add(a, _offsets.UseMipBias) = true;
            *(byte*)IntPtr.Add(a, _offsets.DynResType) = (byte)DynamicResolutionType.Software;
            *(float*)IntPtr.Add(a, _offsets.MinPct) = Math.Min(50f, pct);
            *(float*)IntPtr.Add(a, _offsets.MaxPct) = 100f;
            *(bool*)IntPtr.Add(a, _offsets.ForceRes) = true;
            *(float*)IntPtr.Add(a, _offsets.ForcedPct) = pct;
            *(bool*)IntPtr.Add(a, _offsets.EnableDlss) = backend == FpsUpscaleBackend.DLSS;
            *(uint*)IntPtr.Add(a, _offsets.DlssQuality) = dlssQ;
            *(bool*)IntPtr.Add(a, _offsets.DlssOptimal) = false; // explicit ForcedPct gives exact scale & Adaptive DRS control
            *(float*)IntPtr.Add(a, _offsets.DlssSharpness) = sharp01;
            *(uint*)IntPtr.Add(a, _offsets.Fsr2Quality) = fsr2Q;
            *(bool*)IntPtr.Add(a, _offsets.Fsr2Optimal) = false;
            *(bool*)IntPtr.Add(a, _offsets.Fsr2EnableSharp) = sharp01 > 0.01f;
            *(float*)IntPtr.Add(a, _offsets.Fsr2Sharpness) = sharp01;
            *(bool*)IntPtr.Add(a, _offsets.FsrOverrideSharp) = sharp01 > 0.01f;
            *(float*)IntPtr.Add(a, _offsets.FsrSharpness) = sharp01;
            *(byte*)IntPtr.Add(a, _offsets.UpsampleFilter) = (byte)DynamicResUpscaleFilter.TAAU;

            // Update live advancedUpscalersByPriority List<AdvancedUpscalers> via safe managed methods
            var prio = asset.currentPlatformRenderPipelineSettings.dynamicResolutionSettings.advancedUpscalersByPriority;
            if (prio != null)
            {
                prio.Clear();
                if (backend == FpsUpscaleBackend.DLSS) prio.Add(AdvancedUpscalers.DLSS);
                else if (backend == FpsUpscaleBackend.FSR2) prio.Add(AdvancedUpscalers.FSR2);
                else if (backend == FpsUpscaleBackend.STP) prio.Add(AdvancedUpscalers.STP);
            }

            // Configure Camera.main + HDAdditionalCameraData ONLY (never UI cameras!)
            cam.allowDynamicResolution = true;
            hd.allowDynamicResolution = true;
            hd.allowDeepLearningSuperSampling = backend == FpsUpscaleBackend.DLSS;
            hd.deepLearningSuperSamplingUseCustomQualitySettings = backend == FpsUpscaleBackend.DLSS;
            hd.deepLearningSuperSamplingQuality = dlssQ;
            hd.deepLearningSuperSamplingUseCustomAttributes = backend == FpsUpscaleBackend.DLSS;
            hd.deepLearningSuperSamplingUseOptimalSettings = false;
            hd.deepLearningSuperSamplingSharpening = sharp01;

            hd.allowFidelityFX2SuperResolution = backend == FpsUpscaleBackend.FSR2;
            hd.fidelityFX2SuperResolutionUseCustomQualitySettings = backend == FpsUpscaleBackend.FSR2;
            hd.fidelityFX2SuperResolutionQuality = fsr2Q;
            hd.fidelityFX2SuperResolutionUseCustomAttributes = backend == FpsUpscaleBackend.FSR2;
            hd.fidelityFX2SuperResolutionUseOptimalSettings = false;
            hd.fidelityFX2SuperResolutionEnableSharpening = backend == FpsUpscaleBackend.FSR2 && sharp01 > 0.01f;
            hd.fidelityFX2SuperResolutionSharpening = sharp01;

            hd.fsrOverrideSharpness = sharp01 > 0.01f;
            hd.fsrSharpness = sharp01;

            DynamicResolutionHandler.SetUpscaleFilter(cam, DynamicResUpscaleFilter.TAAU);
            var h = DynamicResolutionHandler.GetOrCreateDrsInstanceHandler(cam);
            if (h != null) h.runUpscalerFilterOnFullResolution = fullResFilter;

            // Verify managed readback matches what we wrote
            var check = asset.currentPlatformRenderPipelineSettings.dynamicResolutionSettings;
            if (!check.enabled || Math.Abs(check.forcedPercentage - pct) > 0.5f)
                throw new InvalidOperationException("HDRP dynamic resolution readback mismatch");

            ActiveBackend = backend;
            _activeRenderPercent = pct;
        }
        catch (Exception e)
        {
            _app.Fail("fps upscaler apply", e);
            RestoreUpscaler();
        }
    }

    private void EnsurePartnerPass(FpsUpscaleBackend backend)
    {
        try
        {
            var rp = RenderPipelineManager.currentPipeline?.TryCast<HDRenderPipeline>();
            if (rp == null || rp.WasCollected) return;
            if (backend == FpsUpscaleBackend.DLSS && DlssDetected && rp.m_DLSSPass == null)
            {
                if (DLSSPass.SetupFeature()) rp.m_DLSSPass = DLSSPass.Create();
            }
            else if (backend == FpsUpscaleBackend.FSR2 && Fsr2Detected && rp.m_FSR2Pass == null)
            {
                if (FSR2Pass.SetupFeature()) rp.m_FSR2Pass = FSR2Pass.Create();
            }
        }
        catch (Exception e) { _app.Fail("fps partner upscaler init", e); }
    }

    private unsafe void WriteLiveRenderPercent(int percent)
    {
        if (_drsLease == null || !Live(_drsLease.Asset)) return;
        int pct = FpsUpscalerPolicy.ClampScale(percent);
        try
        {
            IntPtr a = _drsLease.DrsAddr;
            *(float*)IntPtr.Add(a, _offsets.MinPct) = Math.Min(50f, pct);
            *(float*)IntPtr.Add(a, _offsets.ForcedPct) = pct;
            var cam = _camDrsLease?.Cam;
            if (Live(cam))
            {
                var h = DynamicResolutionHandler.GetOrCreateDrsInstanceHandler(cam);
                if (h != null) h.runUpscalerFilterOnFullResolution = FpsUpscalerPolicy.UseFullResUpscaler(ActiveBackend, pct);
            }
            _activeRenderPercent = pct;
            UpdateStatus();
        }
        catch { }
    }

    private void RestoreCameraDrsOnly()
    {
        var c = _camDrsLease;
        _camDrsLease = null;
        if (c == null) return;
        try
        {
            if (Live(c.Cam))
            {
                c.Cam.allowDynamicResolution = c.CamAllowDrs;
                DynamicResolutionHandler.SetUpscaleFilter(c.Cam, c.OrigFilter);
                var h = DynamicResolutionHandler.GetOrCreateDrsInstanceHandler(c.Cam);
                if (h != null) h.runUpscalerFilterOnFullResolution = c.OrigRunOnFullRes;
            }
            if (Live(c.Hd))
            {
                c.Hd.allowDynamicResolution = c.HdAllowDrs;
                c.Hd.allowDeepLearningSuperSampling = c.AllowDlss;
                c.Hd.deepLearningSuperSamplingUseCustomQualitySettings = c.DlssCustomQual;
                c.Hd.deepLearningSuperSamplingUseCustomAttributes = c.DlssCustomAttr;
                c.Hd.deepLearningSuperSamplingUseOptimalSettings = c.DlssOptimal;
                c.Hd.deepLearningSuperSamplingQuality = c.DlssQuality;
                c.Hd.deepLearningSuperSamplingSharpening = c.DlssSharpness;
                c.Hd.allowFidelityFX2SuperResolution = c.AllowFsr2;
                c.Hd.fidelityFX2SuperResolutionUseCustomQualitySettings = c.Fsr2CustomQual;
                c.Hd.fidelityFX2SuperResolutionUseCustomAttributes = c.Fsr2CustomAttr;
                c.Hd.fidelityFX2SuperResolutionUseOptimalSettings = c.Fsr2Optimal;
                c.Hd.fidelityFX2SuperResolutionEnableSharpening = c.Fsr2EnableSharp;
                c.Hd.fidelityFX2SuperResolutionQuality = c.Fsr2Quality;
                c.Hd.fidelityFX2SuperResolutionSharpening = c.Fsr2Sharpness;
                c.Hd.fsrOverrideSharpness = c.FsrOverrideSharp;
                c.Hd.fsrSharpness = c.FsrSharpness;
            }
        }
        catch (Exception e) { _app.Fail("fps upscaler camera restore", e); }
    }

    private unsafe void RestoreUpscaler()
    {
        RestoreCameraDrsOnly();
        var d = _drsLease;
        _drsLease = null;
        if (d != null && Live(d.Asset))
        {
            try
            {
                IntPtr a = d.DrsAddr;
                *(bool*)IntPtr.Add(a, _offsets.Enabled) = d.Enabled;
                *(bool*)IntPtr.Add(a, _offsets.UseMipBias) = d.UseMipBias;
                *(uint*)IntPtr.Add(a, _offsets.DlssQuality) = d.DlssQuality;
                *(bool*)IntPtr.Add(a, _offsets.DlssOptimal) = d.DlssOptimal;
                *(float*)IntPtr.Add(a, _offsets.DlssSharpness) = d.DlssSharpness;
                *(bool*)IntPtr.Add(a, _offsets.Fsr2EnableSharp) = d.Fsr2EnableSharp;
                *(float*)IntPtr.Add(a, _offsets.Fsr2Sharpness) = d.Fsr2Sharpness;
                *(bool*)IntPtr.Add(a, _offsets.Fsr2Optimal) = d.Fsr2Optimal;
                *(uint*)IntPtr.Add(a, _offsets.Fsr2Quality) = d.Fsr2Quality;
                *(bool*)IntPtr.Add(a, _offsets.FsrOverrideSharp) = d.FsrOverrideSharp;
                *(float*)IntPtr.Add(a, _offsets.FsrSharpness) = d.FsrSharpness;
                *(float*)IntPtr.Add(a, _offsets.MaxPct) = d.MaxPct;
                *(float*)IntPtr.Add(a, _offsets.MinPct) = d.MinPct;
                *(byte*)IntPtr.Add(a, _offsets.DynResType) = d.DynResType;
                *(byte*)IntPtr.Add(a, _offsets.UpsampleFilter) = d.UpsampleFilter;
                *(bool*)IntPtr.Add(a, _offsets.ForceRes) = d.ForceRes;
                *(float*)IntPtr.Add(a, _offsets.ForcedPct) = d.ForcedPct;
                *(bool*)IntPtr.Add(a, _offsets.EnableDlss) = d.EnableDlss;

                var prio = d.Asset.currentPlatformRenderPipelineSettings.dynamicResolutionSettings.advancedUpscalersByPriority;
                if (prio != null && d.OrigPriority != null)
                {
                    prio.Clear();
                    for (int i = 0; i < d.OrigPriority.Length; i++) prio.Add(d.OrigPriority[i]);
                }
            }
            catch (Exception e) { _app.Fail("fps upscaler asset restore", e); }
        }
        ActiveBackend = FpsUpscaleBackend.Off;
        _activeRenderPercent = 100;
        ResolvedScale = 1f;
        ScaledSize = Vector2Int.zero;
        AnyAdvancedActive = false;
        LiveDlssActive = LiveFsr2Active = LiveStpActive = false;
    }

    private void RefreshReadback()
    {
        if (ActiveBackend == FpsUpscaleBackend.Off)
        {
            ResolvedScale = 1f;
            ScaledSize = Vector2Int.zero;
            AnyAdvancedActive = false;
            LiveDlssActive = LiveFsr2Active = LiveStpActive = false;
            return;
        }
        try
        {
            var cam = Camera.main;
            if (!Live(cam)) return;
            var h = DynamicResolutionHandler.GetOrCreateDrsInstanceHandler(cam);
            if (h != null)
            {
                float s = h.GetCurrentScale();
                ResolvedScale = float.IsFinite(s) && s > 0f ? s : (_activeRenderPercent / 100f);
                int pw = cam.pixelWidth > 0 ? cam.pixelWidth : Screen.width;
                int ph = cam.pixelHeight > 0 ? cam.pixelHeight : Screen.height;
                ScaledSize = h.GetScaledSize(new Vector2Int(pw, ph));
            }
            var rp = RenderPipelineManager.currentPipeline?.TryCast<HDRenderPipeline>();
            AnyAdvancedActive = rp != null && !rp.WasCollected && rp.isAnyAdvancedUpscalerActive;
            var hdCam = HDCamera.GetOrCreate(cam);
            if (hdCam != null && !hdCam.WasCollected)
            {
                LiveDlssActive = hdCam.IsDLSSEnabled();
                LiveFsr2Active = hdCam.IsFSR2Enabled();
                LiveStpActive = hdCam.IsSTPEnabled();
            }
        }
        catch { }
    }

    private void UpdateStatus()
    {
        if (!Active)
        {
            Status = FpsLocCatalog.T("status.upscale.off");
            return;
        }
        var shownBackend = _suspendedForNativeUi && _request.Backend != FpsUpscaleBackend.Off
            ? FpsUpscalerPolicy.BestAvailable(_request.Backend, DlssDetected, Fsr2Detected, StpSupported)
            : ActiveBackend;
        int shownPct = _suspendedForNativeUi && _request.Backend != FpsUpscaleBackend.Off
            ? FpsUpscalerPolicy.ResolveRenderPercent(shownBackend, _request.Preset, _request.CustomScalePercent)
            : _activeRenderPercent;
        string name = shownBackend switch
        {
            FpsUpscaleBackend.DLSS => shownPct >= 100 ? "DLAA" : "DLSS",
            FpsUpscaleBackend.FSR2 => shownPct >= 100 ? "FSR 2 Native" : "FSR 2",
            FpsUpscaleBackend.STP => "STP",
            FpsUpscaleBackend.TAAU => "TAAU",
            _ => FpsLocCatalog.T("state.off")
        };
        Status = FpsLocCatalog.Format("status.upscale.active", name, shownPct, DisabledPassCount);
    }

    internal void Restore()
    {
        _suspendedForNativeUi = false;
        RestoreUpscaler();
        RestoreFrameSettings();
        _request = FpsUpscalerRequest.Off;
        Status = FpsLocCatalog.T("status.upscale.off");
    }

    internal string Diagnostics() => "UpscalerHDRP: " + JsonSerializer.Serialize(new
    {
        Active,
        SuspendedForNativeUi = _suspendedForNativeUi,
        DlssDetected,
        Fsr2Detected,
        StpSupported,
        StpReason,
        NativeFgDetected,
        DrsWriteVerified,
        DrsWriteReason,
        Backend = ActiveBackend.ToString(),
        Preset = _request.Preset.ToString(),
        ActiveRenderPercent,
        ResolvedScale = Math.Round(ResolvedScale, 3),
        ScaledWidth = ScaledSize.x,
        ScaledHeight = ScaledSize.y,
        ScreenWidth = Screen.width,
        ScreenHeight = Screen.height,
        AnyAdvancedActive,
        LiveDlssActive,
        LiveFsr2Active,
        LiveStpActive,
        FgCleanFramesActive,
        MaxQueuedFrames = QualitySettings.maxQueuedFrames,
        AdaptiveDrs = _request.AdaptiveDrs,
        DisabledPasses = EffectivePasses.ToString(),
        DisabledPassCount,
        Conflicts
    }) + "\n";
}
