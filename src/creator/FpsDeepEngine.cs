using System;
using System.Collections.Generic;
using System.Text.Json;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppMonomiPark.SlimeRancher;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace CreatorToolkit;

// Deep FPS & Ranch Optimization Engine for SlimeFPS v1.2.0 and Creator Toolkit v0.10.0.
// Uses only safe scalar/reference-type Unity & HDRP APIs (never mutates boxed HDRP pipeline
// structs, shared Volume profiles, Screen resolution, dynamic resolution, physics timeScale,
// collider enabled states, or WorldPopulator static fields).
// All actor/light/decor sweeps are bounded and time-sliced (zero per-frame FindObjectsOfType).
// Every change is tracked by exact original + expected value for 100% reversible restoration.
internal sealed class FpsDeepEngine
{
    private const int MaxTrackedActors = 2048;
    private const int ActorsPerSlice = 64;
    private const int MaxTrackedLights = 256;
    private const int LightsPerSlice = 32;
    private const int MaxTrackedDecor = 512;
    private const int MaxTrackedTerrains = 64;

    private sealed class ScalarEntry
    {
        internal Func<bool> Alive;
        internal Action Restore;
    }

    private sealed class ActorRecord
    {
        internal int RootId;
        internal GameObject Go;
        internal Transform Tr;
        internal Vacuumable Vac;
        internal Rigidbody Body;
        internal bool LooseItem;
        internal bool ComponentsCached;
        internal SkinnedMeshRenderer[] Skinned;
        internal Animator[] Animators;
        internal Renderer[] LooseRenderers;
        internal ParticleSystem[] Particles;
    }

    private sealed class SkinnedLease
    {
        internal SkinnedMeshRenderer Renderer;
        internal bool OrigOffscreen, ExpectedOffscreen;
        internal SkinQuality OrigQuality, ExpectedQuality;
        internal bool ModifiedOffscreen, ModifiedQuality, External;
    }

    private sealed class AnimatorLease
    {
        internal Animator Anim;
        internal AnimatorCullingMode OrigMode, ExpectedMode;
        internal int Tier;
        internal bool External;
    }

    private sealed class ShadowLease
    {
        internal Renderer Rend;
        internal ShadowCastingMode OrigMode, ExpectedMode;
        internal bool Culled, External;
    }

    private sealed class ParticleRateLease
    {
        internal ParticleSystem System;
        internal float OrigRate, ExpectedRate, CurrentScale;
        internal bool External;
    }

    private sealed class PointLightLease
    {
        internal HDAdditionalLightData Light;
        internal Transform Tr;
        internal bool OrigShadows, ExpectedShadows;
        internal bool OrigVolumetric, ExpectedVolumetric;
        internal bool Culled, External;
    }

    private sealed class DecorShadowLease
    {
        internal DecoInstanceManager Deco;
        internal ShadowCastingMode OrigMode;
    }

    private sealed class LayerCullLease
    {
        internal Camera Cam;
        internal float[] OrigDistances, ExpectedDistances;
        internal bool OrigSpherical, TouchedSpherical;
    }

    private readonly ToolkitMod _app;
    private readonly FpsAdaptiveController _adaptive = new();

    private readonly Dictionary<string, ScalarEntry> _qualityLeases = new();
    private readonly Dictionary<string, ScalarEntry> _volumeLeases = new();
    private readonly Dictionary<string, ScalarEntry> _terrainLeases = new();
    private readonly Dictionary<int, SkinnedLease> _skinnedLeases = new();
    private readonly Dictionary<int, AnimatorLease> _animatorLeases = new();
    private readonly Dictionary<int, ShadowLease> _looseShadowLeases = new();
    private readonly Dictionary<int, Rigidbody> _sleptLooseBodies = new();
    private readonly Dictionary<int, ParticleRateLease> _particleLeases = new();
    private readonly Dictionary<int, PointLightLease> _lightLeases = new();
    private readonly Dictionary<int, DecorShadowLease> _decorShadowLeases = new();
    private readonly List<ActorRecord> _actors = new(256);
    private readonly Dictionary<int, ActorRecord> _actorById = new(256);
    private readonly List<PointLightLease> _lightList = new(64);
    private readonly List<int> _deadIds = new(64);
    private readonly List<string> _retiredKeys = new(32);

    private LayerCullLease _layerCullLease;
    private ScalarEntry _aaLease, _ditherLease, _adaptiveLodLease, _adaptiveMaxLodLease;
    private FpsEngineRequest _userRequest = FpsEngineRequest.Off;
    private FpsAdaptiveTierEffect _applied = new(FpsEngineRequest.Off, 1f, 0, 0);

    private ulong _sceneStamp;
    private float _nextSceneCheck, _nextActorHarvest, _nextActorSlice, _nextLightSlice, _nextWorldRefresh, _nextAdaptiveStep;
    private float _sceneQuietUntil;
    private int _actorCursor, _lightCursor;

    internal FpsEngineRequest Request => _userRequest;
    internal FpsEngineRequest EffectiveRequest => _applied.EffectiveRequest;
    internal int AdaptiveTier => _adaptive.Tier;
    internal FpsAdaptivePhase AdaptivePhase => _adaptive.Phase;
    internal bool AdaptiveActive => _userRequest.AdaptiveTargetFps > 0;
    internal bool Active => _userRequest.Any || HasAnyLease();
    internal int Conflicts { get; private set; }
    internal int TrackedActors => _actors.Count;
    internal int CulledAnimators { get; private set; }
    internal int OffscreenSkinned { get; private set; }
    internal int CulledLooseShadows { get; private set; }
    internal int SleptLooseItems => _sleptLooseBodies.Count;
    internal int ThrottledParticles { get; private set; }
    internal int CulledPointLights { get; private set; }
    internal int DecorShadowsCulled => _decorShadowLeases.Count;
    internal int VolumetricFogLeases { get; private set; }
    internal int CascadeLeases { get; private set; }
    internal int TerrainCount { get; private set; }
    internal bool LayerCullActive => _layerCullLease != null;
    internal string Status { get; private set; } = "";

    internal FpsDeepEngine(ToolkitMod app) => _app = app;

    private static bool Live(UnityEngine.Object o) => o != null && !o.WasCollected;
    private static bool Loaded(Component c) => Live(c) && c.gameObject.scene.IsValid() && c.gameObject.scene.isLoaded;

    private bool HasAnyLease() =>
        _qualityLeases.Count > 0 || _volumeLeases.Count > 0 || _terrainLeases.Count > 0 ||
        _skinnedLeases.Count > 0 || _animatorLeases.Count > 0 || _looseShadowLeases.Count > 0 ||
        _sleptLooseBodies.Count > 0 || _particleLeases.Count > 0 || _lightLeases.Count > 0 ||
        _decorShadowLeases.Count > 0 || _layerCullLease != null || _aaLease != null ||
        _ditherLease != null || _adaptiveLodLease != null || _adaptiveMaxLodLease != null;

    internal void Apply(FpsEngineRequest request)
    {
        request = request.Clamped();
        if (request == _userRequest && (request.Any == HasAnyLease() || request.AdaptiveTargetFps > 0))
            return;

        bool targetChanged = request.AdaptiveTargetFps != _userRequest.AdaptiveTargetFps;
        _userRequest = request;
        if (targetChanged) _adaptive.SetTarget(request.AdaptiveTargetFps);

        if (!request.Any)
        {
            Restore();
            return;
        }

        _sceneStamp = SceneStamp();
        _nextSceneCheck = Time.unscaledTime + 1f;
        _nextAdaptiveStep = Time.unscaledTime + 0.5f;
        _sceneQuietUntil = Time.unscaledTime + 1.5f;

        ReconcileEffective(FpsDeepPolicy.ResolveAdaptiveTier(_userRequest, _adaptive.Tier), forceWorldScan: true);
        UpdateStatus();
    }

    internal void ReleaseAdaptiveLod()
    {
        RestoreSingle(ref _adaptiveLodLease);
    }

    private void ReconcileEffective(FpsAdaptiveTierEffect target, bool forceWorldScan)
    {
        var prev = _applied.EffectiveRequest;
        int prevAdaptiveShadowDist = _applied.AdaptiveShadowDistanceCap;
        var next = target.EffectiveRequest;
        _applied = target;

        // 1. Scalar QualitySettings leases
        ApplyQualityScalars(next, target.MaximumLodLevel);

        // 2. Adaptive LOD Bias (only if neither M18RenderTools nor GeometryLodPolicy owns lodBias)
        ApplyAdaptiveLod(target.LodBiasMultiplier);

        // 3. Camera Spherical Layer Culling
        if (next.SphericalLayerCull)
        {
            if (_layerCullLease == null || prev.LayerCullScalePercent != next.LayerCullScalePercent)
                ApplyLayerCulling(next.LayerCullScalePercent);
        }
        else RestoreLayerCulling();

        // 4. Camera HDRP Anti-Aliasing
        if (next.AntialiasingCap > 0)
        {
            if (_aaLease == null || prev.AntialiasingCap != next.AntialiasingCap)
                ApplyCameraAntialiasing(next.AntialiasingCap);
        }
        else RestoreCameraAntialiasing();

        // 5. HDRP Volumes (Volumetric Fog + Shadow Cascades + Adaptive Shadow Distance)
        bool needVolumes = next.DisableVolumetricFog || next.ShadowCascades > 0 || target.AdaptiveShadowDistanceCap > 0;
        if (!needVolumes)
        {
            RestoreMap(_volumeLeases);
            VolumetricFogLeases = 0;
            CascadeLeases = 0;
        }
        else if (forceWorldScan ||
                 prev.DisableVolumetricFog != next.DisableVolumetricFog ||
                 prev.ShadowCascades != next.ShadowCascades ||
                 prevAdaptiveShadowDist != target.AdaptiveShadowDistanceCap)
        {
            RestoreMap(_volumeLeases);
            VolumetricFogLeases = 0;
            CascadeLeases = 0;
            ScanVolumes(next, target.AdaptiveShadowDistanceCap);
        }

        // 6. Instanced Decor Shadow Casting
        if (next.DecorShadowsOff)
        {
            if (forceWorldScan || !prev.DecorShadowsOff) ScanDecorShadows();
        }
        else RestoreDecorShadows();

        // 7. Terrain Quality Relief
        if (next.TerrainReliefLevel > 0)
        {
            if (forceWorldScan || prev.TerrainReliefLevel != next.TerrainReliefLevel)
            {
                RestoreMap(_terrainLeases);
                ScanTerrains(next.TerrainReliefLevel);
            }
        }
        else
        {
            RestoreMap(_terrainLeases);
            TerrainCount = 0;
        }

        // 8. Distant Point/Spot Light Shadow Relief
        if (next.DistantLightShadowsOff)
        {
            if (forceWorldScan || !prev.DistantLightShadowsOff) ScanPointLights();
        }
        else RestorePointLights();

        // 9. Actor & Ranch Relief (Skinning/Animators, Loose Item Shadows & Sleep, Actor Particles)
        if (!next.ActorSkinAnimRelief) RestoreSkinAndAnimators();
        if (!next.LooseItemRelief) { RestoreLooseShadows(); WakeAllLooseItems(); }
        if (!next.ActorParticleThrottle) RestoreActorParticles();

        bool needActors = next.ActorSkinAnimRelief || next.LooseItemRelief || next.ActorParticleThrottle;
        if (needActors && (forceWorldScan || _actors.Count == 0))
        {
            HarvestActors();
            _nextActorHarvest = Time.unscaledTime + 4f;
            _nextActorSlice = Time.unscaledTime;
        }
        else if (!needActors)
        {
            _actors.Clear();
            _actorById.Clear();
            _actorCursor = 0;
        }

        _nextWorldRefresh = Time.unscaledTime + 25f;
        RecountStats();
        UpdateStatus();
    }

    internal void Tick()
    {
        if (!Active || !_app.Ready) return;
        float now = Time.unscaledTime;

        // Scene swap detection (allocation-free handle hash)
        if (now >= _nextSceneCheck)
        {
            _nextSceneCheck = now + 1f;
            ulong stamp = SceneStamp();
            if (stamp != _sceneStamp)
            {
                _sceneStamp = stamp;
                _sceneQuietUntil = now + 3f;
                _nextWorldRefresh = now + 1.2f;
                _nextActorHarvest = now + 1.0f;
            }
        }

        // Adaptive FPS Target controller (0.5s step with smooth hysteresis)
        if (_userRequest.AdaptiveTargetFps > 0 && now >= _nextAdaptiveStep)
        {
            float dt = Math.Max(0.1f, now - (_nextAdaptiveStep - 0.5f));
            _nextAdaptiveStep = now + 0.5f;
            bool eligible = IsAdaptiveEligible(now);
            var snap = FpsTelemetry.Current;
            float avg = FpsTelemetry.EmaFps > 0f ? FpsTelemetry.EmaFps : snap.AvgFps;
            float low = FpsTelemetry.EmaLowFps > 0f ? FpsTelemetry.EmaLowFps : snap.OnePercentLowFps;
            if (_adaptive.Step(avg, low, dt, eligible))
            {
                var nextEffect = FpsDeepPolicy.ResolveAdaptiveTier(_userRequest, _adaptive.Tier);
                ReconcileEffective(nextEffect, forceWorldScan: true);
            }
        }

        var eff = _applied.EffectiveRequest;

        // Periodic slow world rediscovery for newly streamed zones
        if (now >= _nextWorldRefresh)
        {
            _nextWorldRefresh = now + 25f;
            if (eff.SphericalLayerCull && (_layerCullLease == null || !Live(_layerCullLease.Cam)))
                ApplyLayerCulling(eff.LayerCullScalePercent);
            if (eff.AntialiasingCap > 0 && _aaLease == null)
                ApplyCameraAntialiasing(eff.AntialiasingCap);
            if (eff.DisableVolumetricFog || eff.ShadowCascades > 0 || _applied.AdaptiveShadowDistanceCap > 0)
                ScanVolumes(eff, _applied.AdaptiveShadowDistanceCap);
            if (eff.DecorShadowsOff) ScanDecorShadows();
            if (eff.TerrainReliefLevel > 0) ScanTerrains(eff.TerrainReliefLevel);
            if (eff.DistantLightShadowsOff) ScanPointLights();
        }

        // Time-sliced point light distance relief
        if (eff.DistantLightShadowsOff && now >= _nextLightSlice)
        {
            _nextLightSlice = now + 0.35f;
            TickPointLightSlice(eff.ActorReliefDistance);
        }

        // Time-sliced actor & ranch relief
        bool needActors = eff.ActorSkinAnimRelief || eff.LooseItemRelief || eff.ActorParticleThrottle;
        if (needActors)
        {
            if (now >= _nextActorHarvest)
            {
                _nextActorHarvest = now + 4.0f;
                HarvestActors();
            }
            if (now >= _nextActorSlice)
            {
                _nextActorSlice = now + 0.15f;
                TickActorSlice(eff);
            }
        }
    }

    private bool IsAdaptiveEligible(float now)
    {
        if (now < _sceneQuietUntil) return false;
        if (_app.MenuOpen || _app.Map.Busy || _app.Map.NativeMapOpen || NativeUiPriority.HasNativeFocus) return false;
        if (_app.Benchmark?.Active == true) return false;
        if (!Application.isFocused) return false;
        if (!float.IsFinite(Time.timeScale) || Time.timeScale < 0.99f) return false;
        return FpsTelemetry.Current.Valid;
    }

    // ── 1. QualitySettings Scalars ────────────────────────────────────────────────────────
    private void ApplyQualityScalars(FpsEngineRequest req, int adaptiveMaxLod)
    {
        RestoreMap(_qualityLeases);
        RestoreSingle(ref _adaptiveMaxLodLease);

        if (req.SkinWeightsCap > 0)
        {
            var desired = req.SkinWeightsCap == 1 ? SkinWeights.OneBone : SkinWeights.TwoBones;
            var current = QualitySettings.skinWeights;
            if ((int)current > (int)desired)
                SetLease(_qualityLeases, "q.skinWeights", () => (int)QualitySettings.skinWeights, v => QualitySettings.skinWeights = (SkinWeights)v, (int)desired);
        }
        if (req.FastQualityFlags)
        {
            if (QualitySettings.anisotropicFiltering != AnisotropicFiltering.Disable)
                SetLease(_qualityLeases, "q.aniso", () => (int)QualitySettings.anisotropicFiltering, v => QualitySettings.anisotropicFiltering = (AnisotropicFiltering)v, (int)AnisotropicFiltering.Disable);
            if (QualitySettings.enableLODCrossFade)
                SetLease(_qualityLeases, "q.lodCrossFade", () => QualitySettings.enableLODCrossFade, v => QualitySettings.enableLODCrossFade = v, false);
            if (QualitySettings.realtimeReflectionProbes)
                SetLease(_qualityLeases, "q.probes", () => QualitySettings.realtimeReflectionProbes, v => QualitySettings.realtimeReflectionProbes = v, false);
            if (QualitySettings.softParticles)
                SetLease(_qualityLeases, "q.softParticles", () => QualitySettings.softParticles, v => QualitySettings.softParticles = v, false);
        }
        if (adaptiveMaxLod > 0 && QualitySettings.maximumLODLevel < adaptiveMaxLod)
        {
            var lease = new M25ScalarLease<int>(() => QualitySettings.maximumLODLevel, v => QualitySettings.maximumLODLevel = v, adaptiveMaxLod);
            if (lease.Owned)
            {
                try
                {
                    lease.Apply();
                    _adaptiveMaxLodLease = new ScalarEntry { Alive = () => true, Restore = () => { lease.Restore(); if (lease.Conflict) Conflicts++; } };
                }
                catch { try { lease.Restore(); } catch { } }
            }
        }
    }

    private void ApplyAdaptiveLod(float multiplier)
    {
        RestoreSingle(ref _adaptiveLodLease);
        if (multiplier >= 0.999f) return;
        // Never fight M18RenderTools or GeometryLodPolicy if they already own lodBias.
        if (_app.Optimization.MaximumActive || _app.Optimization.GeometryActive) return;

        float before = QualitySettings.lodBias;
        if (!float.IsFinite(before) || before <= 0f) return;
        float target = Math.Min(before, Math.Max(0.25f, before * multiplier));
        if (Math.Abs(target - before) < 0.005f) return;

        var lease = new M25ScalarLease<float>(() => QualitySettings.lodBias, v => QualitySettings.lodBias = v, target);
        if (!lease.Owned) return;
        try
        {
            lease.Apply();
            _adaptiveLodLease = new ScalarEntry { Alive = () => true, Restore = () => { lease.Restore(); if (lease.Conflict) Conflicts++; } };
        }
        catch { try { lease.Restore(); } catch { } }
    }

    // ── 2. Camera Spherical Layer Culling ────────────────────────────────────────────────
    private void ApplyLayerCulling(int scalePercent)
    {
        RestoreLayerCulling();
        var cam = Camera.main;
        if (!Loaded(cam)) return;

        try
        {
            var raw = cam.layerCullDistances;
            float[] orig = new float[32];
            if (raw != null)
            {
                int n = Math.Min(32, raw.Length);
                for (int i = 0; i < n; i++) orig[i] = raw[i];
            }
            bool builtInPipeline = GraphicsSettings.currentRenderPipeline == null;
            bool origSpherical = builtInPipeline && cam.layerCullSpherical;
            float[] target = FpsDeepPolicy.BuildLayerCullDistances(
                orig, cam.farClipPlane, scalePercent,
                Layers.TransparentFX, Layers.Actor, Layers.ActorStatic,
                Layers.ActorIgnorePlayer, Layers.Interactable, Layers.Gadget);

            var nativeArr = new Il2CppStructArray<float>(32);
            for (int i = 0; i < 32; i++) nativeArr[i] = target[i];
            cam.layerCullDistances = nativeArr;
            if (builtInPipeline) cam.layerCullSpherical = true;
            _layerCullLease = new LayerCullLease
            {
                Cam = cam,
                OrigDistances = orig,
                ExpectedDistances = target,
                OrigSpherical = origSpherical,
                TouchedSpherical = builtInPipeline
            };
        }
        catch (Exception e) { _app.Fail("fps layer cull", e); }
    }

    private void RestoreLayerCulling()
    {
        var lease = _layerCullLease;
        _layerCullLease = null;
        if (lease == null || !Live(lease.Cam)) return;
        try
        {
            var cur = lease.Cam.layerCullDistances;
            bool match = cur != null && cur.Length >= 32;
            if (match)
            {
                for (int i = 0; i < 32; i++)
                {
                    if (Math.Abs(cur[i] - lease.ExpectedDistances[i]) > 0.25f) { match = false; break; }
                }
            }
            if (match)
            {
                var nativeArr = new Il2CppStructArray<float>(32);
                for (int i = 0; i < 32; i++) nativeArr[i] = lease.OrigDistances[i];
                lease.Cam.layerCullDistances = nativeArr;
            }
            else Conflicts++;

            if (lease.TouchedSpherical && GraphicsSettings.currentRenderPipeline == null && lease.Cam.layerCullSpherical)
                lease.Cam.layerCullSpherical = lease.OrigSpherical;
        }
        catch (Exception e) { _app.Fail("fps layer cull restore", e); }
    }

    // ── 3. Camera HDRP Anti-Aliasing ─────────────────────────────────────────────────────
    private void ApplyCameraAntialiasing(int mode)
    {
        RestoreCameraAntialiasing();
        var cam = Camera.main;
        if (!Loaded(cam)) return;
        var hd = cam.GetComponent<HDAdditionalCameraData>();
        if (!Live(hd)) return;

        var target = mode >= 2
            ? HDAdditionalCameraData.AntialiasingMode.None
            : HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing;

        // Only lower AA; never upgrade None -> FXAA.
        var cur = hd.antialiasing;
        if (cur == HDAdditionalCameraData.AntialiasingMode.None) return;
        if (cur == HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing && target == HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing)
            return;

        try
        {
            var lease = new M25ScalarLease<int>(() => (int)hd.antialiasing, v => hd.antialiasing = (HDAdditionalCameraData.AntialiasingMode)v, (int)target);
            if (lease.Owned)
            {
                lease.Apply();
                _aaLease = new ScalarEntry { Alive = () => Live(hd), Restore = () => { lease.Restore(); if (lease.Conflict) Conflicts++; } };
            }
            if (mode >= 2 && hd.dithering)
            {
                var dLease = new M25ScalarLease<bool>(() => hd.dithering, v => hd.dithering = v, false);
                if (dLease.Owned)
                {
                    dLease.Apply();
                    _ditherLease = new ScalarEntry { Alive = () => Live(hd), Restore = () => { dLease.Restore(); if (dLease.Conflict) Conflicts++; } };
                }
            }
        }
        catch (Exception e) { _app.Fail("fps antialiasing", e); }
    }

    private void RestoreCameraAntialiasing()
    {
        RestoreSingle(ref _ditherLease);
        RestoreSingle(ref _aaLease);
    }

    // ── 4. HDRP Volumes: Volumetric Fog + Shadow Cascades + Adaptive Shadow Distance ─────
    private void ScanVolumes(FpsEngineRequest req, int adaptiveShadowDist)
    {
        RetireMap(_volumeLeases);
        bool wantFog = req.DisableVolumetricFog;
        bool wantCascades = req.ShadowCascades > 0;
        bool wantShadowDist = adaptiveShadowDist > 0 && _app.Optimization.Runtime.Request.ShadowDistance == 0;
        if (!wantFog && !wantCascades && !wantShadowDist) return;

        foreach (var volume in UnityEngine.Object.FindObjectsOfType<Volume>())
        {
            if (!Loaded(volume) || !volume.isActiveAndEnabled || volume.weight <= 0f) continue;
            bool instantiated = volume.HasInstantiatedProfile();
            var view = instantiated ? volume.profile : volume.sharedProfile;
            if (!Live(view) || view.components == null) continue;

            bool needsClone = false;
            foreach (var c in view.components)
            {
                if (!Live(c) || !c.active) continue;
                if (wantFog)
                {
                    var fog = c.TryCast<Fog>();
                    if (Live(fog) && fog.enableVolumetricFog != null && fog.enableVolumetricFog.value)
                    { needsClone = true; break; }
                }
                if (wantCascades || wantShadowDist)
                {
                    var sh = c.TryCast<HDShadowSettings>();
                    if (Live(sh))
                    {
                        if (wantCascades && sh.cascadeShadowSplitCount != null && sh.cascadeShadowSplitCount.value > req.ShadowCascades)
                        { needsClone = true; break; }
                        if (wantShadowDist && sh.maxShadowDistance != null && sh.maxShadowDistance.value > adaptiveShadowDist)
                        { needsClone = true; break; }
                    }
                }
            }
            if (!needsClone) continue;

            // Only clone the per-volume runtime profile when a requested active component is present.
            var profile = volume.profile;
            if (!Live(profile) || profile.components == null) continue;
            var owner = volume;

            foreach (var c in profile.components)
            {
                if (!Live(c) || !c.active) continue;
                if (wantFog)
                {
                    var fog = c.TryCast<Fog>();
                    if (Live(fog) && fog.enableVolumetricFog != null && fog.enableVolumetricFog.value)
                    {
                        var p = fog.enableVolumetricFog;
                        string key = "vol.fog." + fog.GetInstanceID();
                        if (!_volumeLeases.ContainsKey(key))
                        {
                            SetLease(_volumeLeases, key, () => p.value, v => p.value = v, false, () => Loaded(owner) && Live(fog));
                            SetLease(_volumeLeases, key + ".ov", () => p.overrideState, v => p.overrideState = v, true, () => Loaded(owner) && Live(fog));
                            VolumetricFogLeases++;
                        }
                    }
                }
                if (wantCascades || wantShadowDist)
                {
                    var sh = c.TryCast<HDShadowSettings>();
                    if (!Live(sh)) continue;
                    if (wantCascades && sh.cascadeShadowSplitCount != null && sh.cascadeShadowSplitCount.value > req.ShadowCascades)
                    {
                        var p = sh.cascadeShadowSplitCount;
                        string key = "vol.casc." + sh.GetInstanceID();
                        if (!_volumeLeases.ContainsKey(key))
                        {
                            int target = Math.Min(p.value, req.ShadowCascades);
                            SetLease(_volumeLeases, key, () => p.value, v => p.value = v, target, () => Loaded(owner) && Live(sh));
                            SetLease(_volumeLeases, key + ".ov", () => p.overrideState, v => p.overrideState = v, true, () => Loaded(owner) && Live(sh));
                            CascadeLeases++;
                        }
                    }
                    if (wantShadowDist && sh.maxShadowDistance != null && sh.maxShadowDistance.value > adaptiveShadowDist)
                    {
                        var p = sh.maxShadowDistance;
                        string key = "vol.sdist." + sh.GetInstanceID();
                        if (!_volumeLeases.ContainsKey(key))
                        {
                            float target = M25RuntimePolicy.Distance(p.value, adaptiveShadowDist);
                            SetLease(_volumeLeases, key, () => p.value, v => p.value = v, target, () => Loaded(owner) && Live(sh));
                            SetLease(_volumeLeases, key + ".ov", () => p.overrideState, v => p.overrideState = v, true, () => Loaded(owner) && Live(sh));
                        }
                    }
                }
            }
        }
    }

    // ── 5. Instanced Decor Shadows (keeps grass visible, drops shadow pass cost) ─────────
    private void ScanDecorShadows()
    {
        if (_app.Optimization.DetailedSettings.HideDecor) return;
        _deadIds.Clear();
        foreach (var pair in _decorShadowLeases)
            if (!Loaded(pair.Value.Deco)) _deadIds.Add(pair.Key);
        foreach (int id in _deadIds) _decorShadowLeases.Remove(id);

        foreach (var d in UnityEngine.Object.FindObjectsOfType<DecoInstanceManager>())
        {
            if (_decorShadowLeases.Count >= MaxTrackedDecor) break;
            if (!Loaded(d) || !d.initialized || !d.useGPUInstancing) continue;
            int id = d.GetInstanceID();
            if (_decorShadowLeases.ContainsKey(id)) continue;
            var orig = d.shadowCasting;
            if (orig == ShadowCastingMode.Off) continue;
            d.shadowCasting = ShadowCastingMode.Off;
            if (d.shadowCasting == ShadowCastingMode.Off)
                _decorShadowLeases.Add(id, new DecorShadowLease { Deco = d, OrigMode = orig });
        }
    }

    private void RestoreDecorShadows()
    {
        foreach (var lease in _decorShadowLeases.Values)
        {
            if (!Live(lease.Deco)) continue;
            try
            {
                if (lease.Deco.shadowCasting == ShadowCastingMode.Off) lease.Deco.shadowCasting = lease.OrigMode;
                else if (lease.Deco.shadowCasting != lease.OrigMode) Conflicts++;
            }
            catch { }
        }
        _decorShadowLeases.Clear();
    }

    // ── 6. Terrain Quality Relief ────────────────────────────────────────────────────────
    private void ScanTerrains(int level)
    {
        RetireMap(_terrainLeases);
        TerrainCount = 0;
        foreach (var t in UnityEngine.Object.FindObjectsOfType<Terrain>())
        {
            if (!Loaded(t) || TerrainCount >= MaxTrackedTerrains) continue;
            TerrainCount++;
            var terrain = t;
            int id = t.GetInstanceID();
            float err = FpsDeepPolicy.TerrainPixelError(t.heightmapPixelError, level);
            if (err > t.heightmapPixelError + 0.01f)
                SetLease(_terrainLeases, "ter.err." + id, () => terrain.heightmapPixelError, v => terrain.heightmapPixelError = v, err, () => Loaded(terrain));

            float dens = FpsDeepPolicy.TerrainDetailDensity(t.detailObjectDensity, level);
            if (dens < t.detailObjectDensity - 0.01f)
                SetLease(_terrainLeases, "ter.dens." + id, () => terrain.detailObjectDensity, v => terrain.detailObjectDensity = v, dens, () => Loaded(terrain));

            float bill = FpsDeepPolicy.TerrainBillboardDistance(t.treeBillboardDistance, level);
            if (bill < t.treeBillboardDistance - 0.5f)
                SetLease(_terrainLeases, "ter.bill." + id, () => terrain.treeBillboardDistance, v => terrain.treeBillboardDistance = v, bill, () => Loaded(terrain));

            if (level >= 2 && t.treeMaximumFullLODCount > 16)
                SetLease(_terrainLeases, "ter.trees." + id, () => terrain.treeMaximumFullLODCount, v => terrain.treeMaximumFullLODCount = v, 16, () => Loaded(terrain));
        }
    }

    // ── 7. Distant Non-Directional Light Shadow Relief ───────────────────────────────────
    private void ScanPointLights()
    {
        // Do not fight M18RenderTools / M25RuntimeTools when global shadows are already turned off.
        if (_app.Optimization.DetailedSettings.DisableShadows || _app.Optimization.Runtime.Request.Shadows == M25ShadowMode.Off)
            return;

        _deadIds.Clear();
        foreach (var pair in _lightLeases)
            if (!Loaded(pair.Value.Light)) _deadIds.Add(pair.Key);
        foreach (int id in _deadIds) _lightLeases.Remove(id);

        _lightList.Clear();
        foreach (var light in UnityEngine.Object.FindObjectsOfType<HDAdditionalLightData>())
        {
            if (_lightList.Count >= MaxTrackedLights) break;
            if (!Loaded(light) || !light.isActiveAndEnabled) continue;
            if (light.type == HDLightType.Directional) continue; // Keep sun/moon directional lighting untouched here
            int id = light.GetInstanceID();
            if (!_lightLeases.TryGetValue(id, out var entry))
            {
                bool shadows = light.ShadowsEnabled();
                bool vol = light.affectsVolumetric;
                if (!shadows && !vol) continue;
                entry = new PointLightLease
                {
                    Light = light,
                    Tr = light.transform,
                    OrigShadows = shadows,
                    ExpectedShadows = shadows,
                    OrigVolumetric = vol,
                    ExpectedVolumetric = vol
                };
                _lightLeases.Add(id, entry);
            }
            _lightList.Add(entry);
        }
        _lightCursor = 0;
    }

    private void TickPointLightSlice(int nearMeters)
    {
        if (_lightList.Count == 0) return;
        var cam = Camera.main;
        if (!Loaded(cam)) return;
        Vector3 camPos = cam.transform.position;
        int budget = Math.Min(LightsPerSlice, _lightList.Count);
        for (int i = 0; i < budget; i++)
        {
            if (_lightCursor >= _lightList.Count) _lightCursor = 0;
            var entry = _lightList[_lightCursor++];
            if (entry.External || !Loaded(entry.Light) || !Live(entry.Tr)) continue;

            float d2 = (entry.Tr.position - camPos).sqrMagnitude;
            bool shouldCull = FpsDeepPolicy.CullPointLightShadow(d2, nearMeters, entry.Culled);
            if (shouldCull == entry.Culled) continue;

            bool curShadows = entry.Light.ShadowsEnabled();
            if (curShadows != entry.ExpectedShadows) { entry.External = true; Conflicts++; continue; }

            if (shouldCull)
            {
                if (entry.OrigShadows)
                {
                    entry.Light.EnableShadows(false);
                    entry.ExpectedShadows = false;
                }
                if (entry.OrigVolumetric && entry.Light.affectsVolumetric == entry.ExpectedVolumetric)
                {
                    entry.Light.affectsVolumetric = false;
                    entry.ExpectedVolumetric = false;
                }
                entry.Culled = true;
            }
            else
            {
                if (entry.OrigShadows)
                {
                    entry.Light.EnableShadows(true);
                    entry.ExpectedShadows = true;
                }
                if (entry.OrigVolumetric && entry.Light.affectsVolumetric == entry.ExpectedVolumetric)
                {
                    entry.Light.affectsVolumetric = true;
                    entry.ExpectedVolumetric = true;
                }
                entry.Culled = false;
            }
        }
        RecountStats();
    }

    private void RestorePointLights()
    {
        foreach (var entry in _lightLeases.Values)
        {
            if (entry.External || !entry.Culled || !Live(entry.Light)) continue;
            try
            {
                if (entry.OrigShadows)
                {
                    if (entry.Light.ShadowsEnabled() == entry.ExpectedShadows) entry.Light.EnableShadows(entry.OrigShadows);
                    else Conflicts++;
                }
                if (entry.OrigVolumetric)
                {
                    if (entry.Light.affectsVolumetric == entry.ExpectedVolumetric) entry.Light.affectsVolumetric = entry.OrigVolumetric;
                    else Conflicts++;
                }
            }
            catch { }
        }
        _lightLeases.Clear();
        _lightList.Clear();
        _lightCursor = 0;
        CulledPointLights = 0;
    }

    // ── 8. Actor & Ranch Simulation + Rendering Relief (Time-Sliced, Zero FindObjectsOfType)
    private void HarvestActors()
    {
        var gm = _app.Context?.GameModel;
        if (!Live(gm)) return;

        // Prune dead records from cached dictionary
        _deadIds.Clear();
        foreach (var pair in _actorById)
            if (!Live(pair.Value.Go) || !pair.Value.Go.activeInHierarchy) _deadIds.Add(pair.Key);
        foreach (int id in _deadIds) _actorById.Remove(id);

        _actors.Clear();
        var plorts = gm.plortGroup;
        var foods = gm.foodGroup;
        var crafts = gm.craftGroup;

        // Primary fast native registry: Vacuumable.VACUUMABLE_REGISTRY (live GameObjects only, zero FindObjectsOfType)
        try
        {
            var reg = Vacuumable.VACUUMABLE_REGISTRY;
            if (reg != null)
            {
                foreach (var pair in reg)
                {
                    if (_actors.Count >= MaxTrackedActors) break;
                    var go = pair.Key;
                    var vac = pair.Value;
                    if (!Live(go) || !Live(vac) || !go.activeInHierarchy) continue;
                    if (!go.scene.IsValid() || !go.scene.isLoaded) continue;

                    int id = go.GetInstanceID();
                    if (!_actorById.TryGetValue(id, out var rec))
                    {
                        var ident = vac._identifiable != null && !vac._identifiable.WasCollected ? vac._identifiable.identType : null;
                        bool loose = ident != null && !ident.WasCollected &&
                            ((plorts != null && plorts.IsMember(ident)) ||
                             (foods != null && foods.IsMember(ident)) ||
                             (crafts != null && crafts.IsMember(ident)));
                        rec = new ActorRecord
                        {
                            RootId = id,
                            Go = go,
                            Tr = go.transform,
                            Vac = vac,
                            Body = vac._body != null && !vac._body.WasCollected ? vac._body : go.GetComponent<Rigidbody>(),
                            LooseItem = loose
                        };
                        _actorById.Add(id, rec);
                    }
                    _actors.Add(rec);
                }
            }
        }
        catch { /* collection modified during harvest; keep partial snapshot until next refresh */ }

        if (_actorCursor >= _actors.Count) _actorCursor = 0;
        PruneDeadActorLeases();
    }

    private void EnsureActorComponents(ActorRecord rec, FpsEngineRequest req)
    {
        if (rec.ComponentsCached || !Live(rec.Go)) return;
        rec.ComponentsCached = true;
        try
        {
            var skinned = rec.Go.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            if (skinned != null && skinned.Length > 0)
            {
                rec.Skinned = new SkinnedMeshRenderer[skinned.Length];
                for (int i = 0; i < skinned.Length; i++) rec.Skinned[i] = skinned[i];
            }
            var anims = rec.Go.GetComponentsInChildren<Animator>(false);
            if (anims != null && anims.Length > 0)
            {
                rec.Animators = new Animator[anims.Length];
                for (int i = 0; i < anims.Length; i++) rec.Animators[i] = anims[i];
            }
            if (rec.LooseItem)
            {
                var rends = rec.Go.GetComponentsInChildren<Renderer>(false);
                if (rends != null && rends.Length > 0)
                {
                    rec.LooseRenderers = new Renderer[rends.Length];
                    for (int i = 0; i < rends.Length; i++) rec.LooseRenderers[i] = rends[i];
                }
            }
            var parts = rec.Go.GetComponentsInChildren<ParticleSystem>(false);
            if (parts != null && parts.Length > 0 && NativeParticleSafety.Supported)
            {
                List<ParticleSystem> safe = null;
                for (int i = 0; i < parts.Length; i++)
                {
                    var ps = parts[i];
                    if (!Live(ps)) continue;
                    string label = ps.name + " " + rec.Go.name;
                    if (NativeParticleSafety.TryRead(ps, out bool col, out bool tri) &&
                        FpsDeepPolicy.SafeActorParticle(label, col, tri))
                    {
                        safe ??= new List<ParticleSystem>(2);
                        safe.Add(ps);
                    }
                }
                if (safe != null) rec.Particles = safe.ToArray();
            }
        }
        catch { /* actor destroyed mid-inspection */ }
    }

    private void TickActorSlice(FpsEngineRequest req)
    {
        if (_actors.Count == 0) return;
        var cam = Camera.main;
        if (!Loaded(cam)) return;
        Vector3 camPos = cam.transform.position;
        int nearM = req.ActorReliefDistance;
        int budget = Math.Min(ActorsPerSlice, _actors.Count);

        for (int i = 0; i < budget; i++)
        {
            if (_actorCursor >= _actors.Count) _actorCursor = 0;
            var rec = _actors[_actorCursor++];
            if (!Live(rec.Go) || !Live(rec.Tr) || !rec.Go.activeInHierarchy) continue;

            EnsureActorComponents(rec, req);

            bool heldOrLaunched = Live(rec.Vac) && (rec.Vac.IsHeld() || rec.Vac.IsCaptive() || rec.Vac.IsLaunched());
            float d2 = (rec.Tr.position - camPos).sqrMagnitude;

            if (req.ActorSkinAnimRelief)
                ProcessActorSkinAndAnim(rec, heldOrLaunched, d2, nearM);

            if (req.LooseItemRelief && rec.LooseItem)
                ProcessLooseItem(rec, heldOrLaunched, d2, nearM);

            if (req.ActorParticleThrottle && rec.Particles != null)
                ProcessActorParticles(rec, heldOrLaunched, d2, nearM);
        }

        // Also wake any slept loose items that the player walked close to
        if (req.LooseItemRelief && _sleptLooseBodies.Count > 0)
        {
            _deadIds.Clear();
            foreach (var pair in _sleptLooseBodies)
            {
                var body = pair.Value;
                if (!Live(body) || !body.gameObject.activeInHierarchy || body.isKinematic || !body.IsSleeping())
                { _deadIds.Add(pair.Key); continue; }
                float d2 = (body.position - camPos).sqrMagnitude;
                if (FpsDeepPolicy.ShouldWakeLooseItem(false, d2, nearM))
                {
                    body.WakeUp();
                    _deadIds.Add(pair.Key);
                }
            }
            foreach (int id in _deadIds) _sleptLooseBodies.Remove(id);
        }

        RecountStats();
    }

    private void ProcessActorSkinAndAnim(ActorRecord rec, bool heldOrLaunched, float d2, int nearM)
    {
        if (rec.Skinned != null)
        {
            for (int i = 0; i < rec.Skinned.Length; i++)
            {
                var smr = rec.Skinned[i];
                if (!Live(smr)) continue;
                int id = smr.GetInstanceID();
                bool wantOffscreenDisable = !heldOrLaunched && d2 > nearM * nearM;
                bool wantBone2 = !heldOrLaunched && d2 > (nearM * 1.6f) * (nearM * 1.6f);

                if (!_skinnedLeases.TryGetValue(id, out var lease))
                {
                    if (!wantOffscreenDisable && !wantBone2) continue;
                    if (_skinnedLeases.Count >= MaxTrackedActors * 2) continue;
                    lease = new SkinnedLease
                    {
                        Renderer = smr,
                        OrigOffscreen = smr.updateWhenOffscreen,
                        ExpectedOffscreen = smr.updateWhenOffscreen,
                        OrigQuality = smr.quality,
                        ExpectedQuality = smr.quality
                    };
                    _skinnedLeases.Add(id, lease);
                }
                if (lease.External) continue;

                // updateWhenOffscreen = false for distant slimes
                if (lease.OrigOffscreen)
                {
                    bool desiredOff = !wantOffscreenDisable;
                    if (smr.updateWhenOffscreen != lease.ExpectedOffscreen) { lease.External = true; Conflicts++; continue; }
                    if (desiredOff != lease.ExpectedOffscreen)
                    {
                        smr.updateWhenOffscreen = desiredOff;
                        lease.ExpectedOffscreen = desiredOff;
                        lease.ModifiedOffscreen = !desiredOff;
                    }
                }
                // SkinQuality = Bone2 for far slimes (only lower from Auto/Bone4)
                if (lease.OrigQuality == SkinQuality.Auto || lease.OrigQuality == SkinQuality.Bone4)
                {
                    var desiredQ = wantBone2 ? SkinQuality.Bone2 : lease.OrigQuality;
                    if (smr.quality != lease.ExpectedQuality) { lease.External = true; Conflicts++; continue; }
                    if (desiredQ != lease.ExpectedQuality)
                    {
                        smr.quality = desiredQ;
                        lease.ExpectedQuality = desiredQ;
                        lease.ModifiedQuality = desiredQ != lease.OrigQuality;
                    }
                }
            }
        }

        if (rec.Animators != null)
        {
            for (int i = 0; i < rec.Animators.Length; i++)
            {
                var anim = rec.Animators[i];
                if (!Live(anim)) continue;
                int id = anim.GetInstanceID();
                _animatorLeases.TryGetValue(id, out var lease);
                int curTier = lease?.Tier ?? 0;
                int nextTier = heldOrLaunched ? 0 : FpsDeepPolicy.AnimatorTier(d2, nearM, curTier);
                if (nextTier == curTier) continue;

                if (lease == null)
                {
                    if (_animatorLeases.Count >= MaxTrackedActors) continue;
                    var orig = anim.cullingMode;
                    if (orig == AnimatorCullingMode.CullCompletely) continue;
                    lease = new AnimatorLease { Anim = anim, OrigMode = orig, ExpectedMode = orig, Tier = 0 };
                    _animatorLeases.Add(id, lease);
                }
                if (lease.External) continue;
                if (anim.cullingMode != lease.ExpectedMode) { lease.External = true; Conflicts++; continue; }

                AnimatorCullingMode desired = nextTier switch
                {
                    2 => AnimatorCullingMode.CullCompletely,
                    1 => lease.OrigMode == AnimatorCullingMode.AlwaysAnimate ? AnimatorCullingMode.CullUpdateTransforms : lease.OrigMode,
                    _ => lease.OrigMode
                };
                if (desired != lease.ExpectedMode)
                {
                    anim.cullingMode = desired;
                    lease.ExpectedMode = desired;
                }
                lease.Tier = nextTier;
            }
        }
    }

    private void ProcessLooseItem(ActorRecord rec, bool heldOrLaunched, float d2, int nearM)
    {
        // 1. Loose plort / food / resource shadow casting relief beyond near radius
        if (rec.LooseRenderers != null)
        {
            for (int i = 0; i < rec.LooseRenderers.Length; i++)
            {
                var rend = rec.LooseRenderers[i];
                if (!Live(rend)) continue;
                int id = rend.GetInstanceID();
                _looseShadowLeases.TryGetValue(id, out var lease);
                bool curCulled = lease?.Culled ?? false;
                bool wantCull = !heldOrLaunched && FpsDeepPolicy.CullLooseShadow(d2, nearM, curCulled);
                if (wantCull == curCulled) continue;

                if (lease == null)
                {
                    if (_looseShadowLeases.Count >= MaxTrackedActors * 2) continue;
                    var orig = rend.shadowCastingMode;
                    if (orig == ShadowCastingMode.Off) continue;
                    lease = new ShadowLease { Rend = rend, OrigMode = orig, ExpectedMode = orig };
                    _looseShadowLeases.Add(id, lease);
                }
                if (lease.External) continue;
                if (rend.shadowCastingMode != lease.ExpectedMode) { lease.External = true; Conflicts++; continue; }

                var desired = wantCull ? ShadowCastingMode.Off : lease.OrigMode;
                rend.shadowCastingMode = desired;
                lease.ExpectedMode = desired;
                lease.Culled = wantCull;
            }
        }

        // 2. Idle loose item Rigidbody sleep (never touch kinematic, held, moving or nearby items)
        var body = rec.Body;
        if (!Live(body) || body.isKinematic) return;
        int bodyId = body.GetInstanceID();
        if (heldOrLaunched)
        {
            if (_sleptLooseBodies.Remove(bodyId) && body.IsSleeping()) body.WakeUp();
            return;
        }
        if (body.IsSleeping()) return;
        if (_sleptLooseBodies.Count >= MaxTrackedActors) return;
        float speedSq = body.linearVelocity.sqrMagnitude;
        float angSq = body.angularVelocity.sqrMagnitude;
        if (FpsDeepPolicy.MaySleepLooseItem(false, false, d2, nearM, speedSq, angSq))
        {
            body.Sleep();
            _sleptLooseBodies[bodyId] = body;
        }
    }

    private void ProcessActorParticles(ActorRecord rec, bool heldOrLaunched, float d2, int nearM)
    {
        for (int i = 0; i < rec.Particles.Length; i++)
        {
            var ps = rec.Particles[i];
            if (!Live(ps)) continue;
            int id = ps.GetInstanceID();
            _particleLeases.TryGetValue(id, out var lease);
            float curScale = lease?.CurrentScale ?? 1f;
            float nextScale = heldOrLaunched ? 1f : FpsDeepPolicy.ParticleEmissionScale(d2, nearM, curScale);
            if (Math.Abs(nextScale - curScale) < 0.01f) continue;

            var em = ps.emission;
            if (lease == null)
            {
                if (_particleLeases.Count >= MaxTrackedActors) continue;
                float orig = em.rateOverTimeMultiplier;
                if (!float.IsFinite(orig) || orig <= 0.001f) continue;
                lease = new ParticleRateLease { System = ps, OrigRate = orig, ExpectedRate = orig, CurrentScale = 1f };
                _particleLeases.Add(id, lease);
            }
            if (lease.External) continue;
            if (Math.Abs(em.rateOverTimeMultiplier - lease.ExpectedRate) > 0.05f) { lease.External = true; Conflicts++; continue; }

            float desired = nextScale >= 0.99f ? lease.OrigRate : lease.OrigRate * nextScale;
            em.rateOverTimeMultiplier = desired;
            lease.ExpectedRate = desired;
            lease.CurrentScale = nextScale;
        }
    }

    private void PruneDeadActorLeases()
    {
        void Prune<T>(Dictionary<int, T> dict, Func<T, bool> alive)
        {
            _deadIds.Clear();
            foreach (var pair in dict) if (!alive(pair.Value)) _deadIds.Add(pair.Key);
            foreach (int id in _deadIds) dict.Remove(id);
        }
        Prune(_skinnedLeases, v => Live(v.Renderer));
        Prune(_animatorLeases, v => Live(v.Anim));
        Prune(_looseShadowLeases, v => Live(v.Rend));
        Prune(_particleLeases, v => Live(v.System));
        Prune(_sleptLooseBodies, v => Live(v));
    }

    private void RestoreSkinAndAnimators()
    {
        foreach (var lease in _skinnedLeases.Values)
        {
            if (lease.External || !Live(lease.Renderer)) continue;
            try
            {
                if (lease.ModifiedOffscreen)
                {
                    if (lease.Renderer.updateWhenOffscreen == lease.ExpectedOffscreen) lease.Renderer.updateWhenOffscreen = lease.OrigOffscreen;
                    else Conflicts++;
                }
                if (lease.ModifiedQuality)
                {
                    if (lease.Renderer.quality == lease.ExpectedQuality) lease.Renderer.quality = lease.OrigQuality;
                    else Conflicts++;
                }
            }
            catch { }
        }
        _skinnedLeases.Clear();

        foreach (var lease in _animatorLeases.Values)
        {
            if (lease.External || lease.Tier == 0 || !Live(lease.Anim)) continue;
            try
            {
                if (lease.Anim.cullingMode == lease.ExpectedMode) lease.Anim.cullingMode = lease.OrigMode;
                else Conflicts++;
            }
            catch { }
        }
        _animatorLeases.Clear();
        CulledAnimators = 0;
        OffscreenSkinned = 0;
    }

    private void RestoreLooseShadows()
    {
        foreach (var lease in _looseShadowLeases.Values)
        {
            if (lease.External || !lease.Culled || !Live(lease.Rend)) continue;
            try
            {
                if (lease.Rend.shadowCastingMode == lease.ExpectedMode) lease.Rend.shadowCastingMode = lease.OrigMode;
                else Conflicts++;
            }
            catch { }
        }
        _looseShadowLeases.Clear();
        CulledLooseShadows = 0;
    }

    private void WakeAllLooseItems()
    {
        foreach (var body in _sleptLooseBodies.Values)
        {
            try { if (Live(body) && !body.isKinematic && body.IsSleeping()) body.WakeUp(); }
            catch { }
        }
        _sleptLooseBodies.Clear();
    }

    private void RestoreActorParticles()
    {
        foreach (var lease in _particleLeases.Values)
        {
            if (lease.External || lease.CurrentScale >= 0.99f || !Live(lease.System)) continue;
            try
            {
                var em = lease.System.emission;
                if (Math.Abs(em.rateOverTimeMultiplier - lease.ExpectedRate) <= 0.05f) em.rateOverTimeMultiplier = lease.OrigRate;
                else Conflicts++;
            }
            catch { }
        }
        _particleLeases.Clear();
        ThrottledParticles = 0;
    }

    // ── Shared Lease Helpers ─────────────────────────────────────────────────────────────
    private void SetLease<T>(Dictionary<string, ScalarEntry> map, string key, Func<T> read, Action<T> write, T target, Func<bool> alive = null)
        where T : IEquatable<T>
    {
        if (map.ContainsKey(key) || map.Count >= 512) return;
        try
        {
            var lease = new M25ScalarLease<T>(read, write, target);
            if (!lease.Owned) return;
            lease.Apply();
            map.Add(key, new ScalarEntry
            {
                Alive = alive ?? (() => true),
                Restore = () => { lease.Restore(); if (lease.Conflict) Conflicts++; }
            });
        }
        catch { /* skip unsupported binding cleanly */ }
    }

    private void RetireMap(Dictionary<string, ScalarEntry> map)
    {
        _retiredKeys.Clear();
        foreach (var pair in map) if (!pair.Value.Alive()) _retiredKeys.Add(pair.Key);
        foreach (string key in _retiredKeys) map.Remove(key);
    }

    private static void RestoreMap(Dictionary<string, ScalarEntry> map)
    {
        foreach (var pair in map)
        {
            try { if (pair.Value.Alive()) pair.Value.Restore(); }
            catch { }
        }
        map.Clear();
    }

    private static void RestoreSingle(ref ScalarEntry entry)
    {
        var e = entry;
        entry = null;
        if (e == null) return;
        try { if (e.Alive()) e.Restore(); }
        catch { }
    }

    private void RecountStats()
    {
        int anims = 0, skins = 0, shadows = 0, fx = 0, lights = 0;
        foreach (var v in _animatorLeases.Values) if (!v.External && v.Tier > 0) anims++;
        foreach (var v in _skinnedLeases.Values) if (!v.External && (v.ModifiedOffscreen || v.ModifiedQuality)) skins++;
        foreach (var v in _looseShadowLeases.Values) if (!v.External && v.Culled) shadows++;
        foreach (var v in _particleLeases.Values) if (!v.External && v.CurrentScale < 0.99f) fx++;
        foreach (var v in _lightLeases.Values) if (!v.External && v.Culled) lights++;
        CulledAnimators = anims;
        OffscreenSkinned = skins;
        CulledLooseShadows = shadows;
        ThrottledParticles = fx;
        CulledPointLights = lights;
    }

    internal void RefreshLocalizedStatus() => UpdateStatus();

    private void UpdateStatus()
    {
        if (!Active)
        {
            Status = FpsLocCatalog.T("status.deep.restored");
            return;
        }
        Status = FpsLocCatalog.Format("status.deep.active",
            AdaptiveTier, TrackedActors, CulledLooseShadows + DecorShadowsCulled, CulledPointLights);
    }

    internal void Restore()
    {
        RestoreSingle(ref _adaptiveLodLease);
        RestoreSingle(ref _adaptiveMaxLodLease);
        RestoreCameraAntialiasing();
        RestoreLayerCulling();
        RestoreMap(_qualityLeases);
        RestoreMap(_volumeLeases);
        RestoreMap(_terrainLeases);
        RestoreDecorShadows();
        RestorePointLights();
        RestoreSkinAndAnimators();
        RestoreLooseShadows();
        WakeAllLooseItems();
        RestoreActorParticles();

        _actors.Clear();
        _actorById.Clear();
        _actorCursor = 0;
        _adaptive.SetTarget(0);
        _userRequest = FpsEngineRequest.Off;
        _applied = new FpsAdaptiveTierEffect(FpsEngineRequest.Off, 1f, 0, 0);
        VolumetricFogLeases = 0;
        CascadeLeases = 0;
        TerrainCount = 0;
        RecountStats();
        Status = FpsLocCatalog.T("status.deep.restored");
    }

    private static ulong SceneStamp()
    {
        ulong h = 14695981039346656037UL;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            h = M20DiscoveryPolicy.AppendScene(h, SceneManager.GetSceneAt(i).handle);
        return h;
    }

    internal string Diagnostics() => "DeepFPS: " + JsonSerializer.Serialize(new
    {
        Active,
        AdaptiveTarget = _userRequest.AdaptiveTargetFps,
        AdaptiveTier,
        AdaptivePhase = AdaptivePhase.ToString(),
        AdaptiveTransitions = _adaptive.Transitions,
        TrackedActors,
        CulledAnimators,
        OffscreenSkinned,
        CulledLooseShadows,
        SleptLooseItems,
        ThrottledParticles,
        CulledPointLights,
        DecorShadowsCulled,
        VolumetricFogLeases,
        CascadeLeases,
        LayerCullActive,
        TerrainCount,
        Conflicts,
        TelemetryAvgFps = Math.Round(FpsTelemetry.Current.AvgFps, 1),
        Telemetry1PctLow = Math.Round(FpsTelemetry.Current.OnePercentLowFps, 1),
        TelemetryP99Ms = Math.Round(FpsTelemetry.Current.P99Ms, 2)
    }) + "\n";
}
