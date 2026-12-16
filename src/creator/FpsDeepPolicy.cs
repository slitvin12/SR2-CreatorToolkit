using System;

namespace CreatorToolkit;

// Pure policy for the v1.2.0 / v0.10.0 Deep FPS Engine, Ranch/Actor Relief, Spherical Layer
// Culling, HDRP Lighting/Fog/Terrain Relief, and Adaptive FPS Target Auto-Scaler.
// Zero Unity, IL2CPP, filesystem or save dependencies — fully unit-testable offline.
internal readonly record struct FpsEngineRequest(
    bool ActorSkinAnimRelief,
    bool LooseItemRelief,
    bool ActorParticleThrottle,
    int ActorReliefDistance,
    bool SphericalLayerCull,
    int LayerCullScalePercent,
    bool DisableVolumetricFog,
    int ShadowCascades,
    bool DistantLightShadowsOff,
    bool DecorShadowsOff,
    int SkinWeightsCap,
    bool FastQualityFlags,
    int AntialiasingCap,
    int TerrainReliefLevel,
    int AdaptiveTargetFps)
{
    internal static FpsEngineRequest Off => new(
        ActorSkinAnimRelief: false,
        LooseItemRelief: false,
        ActorParticleThrottle: false,
        ActorReliefDistance: 24,
        SphericalLayerCull: false,
        LayerCullScalePercent: 75,
        DisableVolumetricFog: false,
        ShadowCascades: 0,
        DistantLightShadowsOff: false,
        DecorShadowsOff: false,
        SkinWeightsCap: 0,
        FastQualityFlags: false,
        AntialiasingCap: 0,
        TerrainReliefLevel: 0,
        AdaptiveTargetFps: 0);

    // Balanced preset: keeps SR2 looking close to vanilla while relieving dense ranches & HDRP cost.
    internal static FpsEngineRequest Balanced => new(
        ActorSkinAnimRelief: true,
        LooseItemRelief: true,
        ActorParticleThrottle: true,
        ActorReliefDistance: 24,
        SphericalLayerCull: true,
        LayerCullScalePercent: 75,
        DisableVolumetricFog: false,
        ShadowCascades: 2,
        DistantLightShadowsOff: true,
        DecorShadowsOff: true,
        SkinWeightsCap: 2,
        FastQualityFlags: false,
        AntialiasingCap: 0,
        TerrainReliefLevel: 1,
        AdaptiveTargetFps: 0);

    // Maximum preset: full CPU + GPU relief across actors, HDRP volumetric fog, cascades, lights & terrain.
    internal static FpsEngineRequest Maximum => new(
        ActorSkinAnimRelief: true,
        LooseItemRelief: true,
        ActorParticleThrottle: true,
        ActorReliefDistance: 16,
        SphericalLayerCull: true,
        LayerCullScalePercent: 55,
        DisableVolumetricFog: true,
        ShadowCascades: 1,
        DistantLightShadowsOff: true,
        DecorShadowsOff: true,
        SkinWeightsCap: 1,
        FastQualityFlags: true,
        AntialiasingCap: 1,
        TerrainReliefLevel: 2,
        AdaptiveTargetFps: 0);

    internal FpsEngineRequest Clamped() => new(
        ActorSkinAnimRelief,
        LooseItemRelief,
        ActorParticleThrottle,
        FpsDeepPolicy.ClampActorDistance(ActorReliefDistance),
        SphericalLayerCull,
        FpsDeepPolicy.ClampLayerScale(LayerCullScalePercent),
        DisableVolumetricFog,
        FpsDeepPolicy.ClampShadowCascades(ShadowCascades),
        DistantLightShadowsOff,
        DecorShadowsOff,
        FpsDeepPolicy.ClampSkinWeights(SkinWeightsCap),
        FastQualityFlags,
        FpsDeepPolicy.ClampAntialiasing(AntialiasingCap),
        FpsDeepPolicy.ClampTerrainLevel(TerrainReliefLevel),
        FpsDeepPolicy.ClampAdaptiveTarget(AdaptiveTargetFps));

    internal bool AnyStatic =>
        ActorSkinAnimRelief || LooseItemRelief || ActorParticleThrottle ||
        SphericalLayerCull || DisableVolumetricFog || ShadowCascades > 0 ||
        DistantLightShadowsOff || DecorShadowsOff || SkinWeightsCap > 0 ||
        FastQualityFlags || AntialiasingCap > 0 || TerrainReliefLevel > 0;

    internal bool Any => AnyStatic || AdaptiveTargetFps > 0;
}

internal enum FpsAdaptivePhase { Steady, Rising, Easing, Paused }

internal readonly record struct FpsAdaptiveTierEffect(
    FpsEngineRequest EffectiveRequest,
    float LodBiasMultiplier,
    int AdaptiveShadowDistanceCap,
    int MaximumLodLevel);

internal static class FpsDeepPolicy
{
    internal static readonly int[] ActorDistancePresets = { 16, 24, 36, 50 };
    internal static readonly int[] LayerScalePresets = { 55, 75, 90 };
    internal static readonly int[] AdaptiveTargets = { 0, 60, 90, 120, 144 };

    internal static int ClampActorDistance(int meters) => meters <= 0 ? 24 : Math.Clamp(meters, 12, 80);
    internal static int ClampLayerScale(int percent) => percent <= 0 ? 75 : Math.Clamp(percent, 45, 100);
    internal static int ClampShadowCascades(int count) => count switch { 1 => 1, 2 => 2, _ => 0 };
    internal static int ClampSkinWeights(int bones) => bones switch { 1 => 1, 2 => 2, _ => 0 };
    internal static int ClampAntialiasing(int mode) => mode switch { 1 => 1, 2 => 2, _ => 0 };
    internal static int ClampTerrainLevel(int level) => Math.Clamp(level, 0, 2);
    internal static int ClampAdaptiveTarget(int fps) => fps switch
    {
        60 => 60,
        90 => 90,
        120 => 120,
        144 => 144,
        _ => 0
    };

    // Merge user base request with an adaptive relief tier (0..4).
    // Strictly monotonic: adaptive only tightens relief beyond userBase, never weakens a user choice.
    internal static FpsAdaptiveTierEffect ResolveAdaptiveTier(FpsEngineRequest userBase, int tier)
    {
        var b = userBase.Clamped();
        int t = Math.Clamp(tier, 0, 4);
        if (t == 0) return new FpsAdaptiveTierEffect(b, 1f, 0, 0);

        bool skinAnim = b.ActorSkinAnimRelief || t >= 1;
        bool loose = b.LooseItemRelief || t >= 1;
        bool actorFx = b.ActorParticleThrottle || t >= 2;
        int dist = b.ActorReliefDistance;
        if (t >= 3) dist = Math.Min(dist, 20);
        if (t >= 4) dist = Math.Min(dist, 16);

        bool layerCull = b.SphericalLayerCull || t >= 2;
        int layerScale = b.LayerCullScalePercent;
        if (t == 2) layerScale = Math.Min(layerScale, 80);
        else if (t == 3) layerScale = Math.Min(layerScale, 68);
        else if (t >= 4) layerScale = Math.Min(layerScale, 55);

        bool volFog = b.DisableVolumetricFog || t >= 3;
        int cascades = b.ShadowCascades;
        if (t == 2 || t == 3) cascades = cascades == 0 ? 2 : Math.Min(cascades, 2);
        else if (t >= 4) cascades = 1;

        bool distLights = b.DistantLightShadowsOff || t >= 2;
        bool decorShadows = b.DecorShadowsOff || t >= 1;

        int skinWeights = b.SkinWeightsCap;
        if (t >= 1 && t <= 3) skinWeights = skinWeights == 0 ? 2 : Math.Min(skinWeights, 2);
        else if (t >= 4) skinWeights = 1;

        bool fastFlags = b.FastQualityFlags || t >= 3;
        int aaCap = b.AntialiasingCap;
        if (t >= 4 && aaCap == 0) aaCap = 1; // FXAA at emergency Tier 4

        int terrain = Math.Max(b.TerrainReliefLevel, t >= 3 ? 2 : t >= 2 ? 1 : 0);

        var eff = new FpsEngineRequest(
            skinAnim, loose, actorFx, dist,
            layerCull, layerScale,
            volFog, cascades, distLights, decorShadows,
            skinWeights, fastFlags, aaCap, terrain,
            b.AdaptiveTargetFps).Clamped();

        float lodMul = t switch { 1 => 0.85f, 2 => 0.70f, 3 => 0.55f, _ => 0.40f };
        int shadowCap = t switch { 1 => 0, 2 => 55, 3 => 35, _ => 20 };
        int maxLod = t >= 4 ? 1 : 0;
        return new FpsAdaptiveTierEffect(eff, lodMul, shadowCap, maxLod);
    }

    // Distance-based actor relief rules with explicit hysteresis bands to prevent boundary flicker.
    internal static int AnimatorTier(float distSq, int nearMeters, int currentTier)
    {
        if (!float.IsFinite(distSq) || distSq < 0f) return 0;
        int near = ClampActorDistance(nearMeters);
        float midIn = near;
        float midOut = Math.Max(8f, near - 5f);
        float farIn = near * 2f;
        float farOut = Math.Max(midIn + 4f, farIn - 6f);

        if (currentTier >= 2)
        {
            if (distSq >= farOut * farOut) return 2;
            if (distSq >= midOut * midOut) return 1;
            return 0;
        }
        if (currentTier == 1)
        {
            if (distSq >= farIn * farIn) return 2;
            if (distSq >= midOut * midOut) return 1;
            return 0;
        }
        if (distSq >= farIn * farIn) return 2;
        if (distSq >= midIn * midIn) return 1;
        return 0;
    }

    internal static bool CullLooseShadow(float distSq, int nearMeters, bool currentlyCulled)
    {
        if (!float.IsFinite(distSq) || distSq < 0f) return false;
        float cutoff = ClampActorDistance(nearMeters);
        float threshold = currentlyCulled ? Math.Max(6f, cutoff - 4f) : cutoff;
        return distSq > threshold * threshold;
    }

    internal static bool MaySleepLooseItem(bool heldOrLaunched, bool isKinematic, float distSq, int nearMeters, float speedSq, float angularSq)
    {
        if (heldOrLaunched || isKinematic) return false;
        if (!float.IsFinite(distSq) || !float.IsFinite(speedSq) || !float.IsFinite(angularSq)) return false;
        float cutoff = Math.Max(14f, ClampActorDistance(nearMeters) * 0.85f);
        return distSq > cutoff * cutoff && speedSq < 0.01f && angularSq < 0.01f;
    }

    internal static bool ShouldWakeLooseItem(bool heldOrLaunched, float distSq, int nearMeters)
    {
        if (heldOrLaunched) return true;
        if (!float.IsFinite(distSq) || distSq < 0f) return true;
        float wake = Math.Max(8f, ClampActorDistance(nearMeters) * 0.85f - 4f);
        return distSq < wake * wake;
    }

    internal static float ParticleEmissionScale(float distSq, int nearMeters, float currentScale)
    {
        if (!float.IsFinite(distSq) || distSq < 0f) return 1f;
        int near = ClampActorDistance(nearMeters);
        float mid = near;
        float midOut = Math.Max(8f, near - 4f);
        float far = near * 1.9f;
        float farOut = Math.Max(mid + 4f, far - 5f);

        if (currentScale <= 0.01f)
        {
            if (distSq >= farOut * farOut) return 0f;
            if (distSq >= midOut * midOut) return 0.25f;
            return 1f;
        }
        if (currentScale < 0.99f)
        {
            if (distSq >= far * far) return 0f;
            if (distSq >= midOut * midOut) return 0.25f;
            return 1f;
        }
        if (distSq >= far * far) return 0f;
        if (distSq >= mid * mid) return 0.25f;
        return 1f;
    }

    // Strict safety filter for actor/plort particles: never throttle collision/trigger or hazard VFX.
    internal static bool SafeActorParticle(string name, bool collision, bool trigger)
    {
        if (collision || trigger) return false;
        string n = (name ?? "").ToLowerInvariant();
        foreach (string blocked in new[]
        {
            "tarr", "damage", "attack", "danger", "warning", "hit", "portal", "teleport",
            "shock", "lightning", "electric", "explosion", "boom", "hazard", "lava",
            "beacon", "marker", "gadget", "laser", "beam", "vac", "rad", "aura", "fire"
        })
        {
            if (n.Contains(blocked)) return false;
        }
        return true;
    }

    internal static bool CullPointLightShadow(float distSq, int nearMeters, bool currentlyCulled)
    {
        if (!float.IsFinite(distSq) || distSq < 0f) return false;
        float cutoff = Math.Max(22f, ClampActorDistance(nearMeters) * 1.5f);
        float threshold = currentlyCulled ? Math.Max(14f, cutoff - 6f) : cutoff;
        return distSq > threshold * threshold;
    }

    // Computes a safe 32-layer spherical cull array. Only small/dynamic layers are bounded;
    // Default (terrain/world/landmarks), Water, UI, Player, Held, PenWalls stay untouched (0 = farClip).
    internal static float[] BuildLayerCullDistances(
        float[] original,
        float farClip,
        int scalePercent,
        int transparentFxLayer,
        int actorLayer,
        int actorStaticLayer,
        int actorIgnorePlayerLayer,
        int interactableLayer,
        int gadgetLayer)
    {
        var result = new float[32];
        if (original != null)
        {
            int copy = Math.Min(32, original.Length);
            for (int i = 0; i < copy; i++)
                result[i] = float.IsFinite(original[i]) && original[i] >= 0f ? original[i] : 0f;
        }

        if (!float.IsFinite(farClip) || farClip <= 20f) return result;
        float scale = ClampLayerScale(scalePercent) / 100f;

        void ApplyLayer(int layer, float baseMeters)
        {
            if (layer <= 0 || layer >= 32) return; // Never touch layer 0 (Default) or out-of-range
            float desired = Math.Clamp(baseMeters * scale, 28f, farClip);
            float prev = result[layer];
            if (prev > 0f) desired = Math.Min(prev, desired); // Never extend an existing tighter cull
            result[layer] = desired;
        }

        ApplyLayer(transparentFxLayer, 95f);
        ApplyLayer(actorLayer, 145f);
        ApplyLayer(actorStaticLayer, 130f);
        ApplyLayer(actorIgnorePlayerLayer, 120f);
        ApplyLayer(interactableLayer, 110f);
        ApplyLayer(gadgetLayer, 165f);
        return result;
    }

    internal static float TerrainPixelError(float original, int level)
    {
        if (!float.IsFinite(original) || original <= 0f) return original;
        int l = ClampTerrainLevel(level);
        if (l == 0) return original;
        float mult = l == 1 ? 1.6f : 2.5f;
        return Math.Max(original, Math.Min(40f, original * mult));
    }

    internal static float TerrainDetailDensity(float original, int level)
    {
        if (!float.IsFinite(original) || original <= 0f) return original;
        int l = ClampTerrainLevel(level);
        if (l == 0) return original;
        float factor = l == 1 ? 0.55f : 0.25f;
        return Math.Clamp(original * factor, 0.05f, original);
    }

    internal static float TerrainBillboardDistance(float original, int level)
    {
        if (!float.IsFinite(original) || original <= 0f) return original;
        int l = ClampTerrainLevel(level);
        if (l == 0) return original;
        float factor = l == 1 ? 0.65f : 0.42f;
        return Math.Clamp(original * factor, 15f, original);
    }
}

// Smooth hysteresis state machine for Adaptive FPS Target (0 = off, 60 / 90 / 120 / 144 FPS).
// Guarantees single-step tier transitions (0..4) with sustained hold windows and cooldowns
// so transient micro-stutters or borderline FPS never cause rapid ping-pong oscillation.
internal sealed class FpsAdaptiveController
{
    internal const int MaxTier = 4;
    internal const float EscalateRatio = 0.90f;
    internal const float EscalateLowRatio = 0.65f;
    internal const float RecoverRatio = 1.07f;
    internal const float RecoverLowRatio = 0.80f;
    internal const float EscalateHoldSeconds = 2.5f;
    internal const float RecoverHoldSeconds = 6.0f;
    internal const float EscalateCooldownSeconds = 3.0f;
    internal const float RecoverCooldownSeconds = 5.0f;

    internal int TargetFps { get; private set; }
    internal int Tier { get; private set; }
    internal FpsAdaptivePhase Phase { get; private set; } = FpsAdaptivePhase.Steady;
    internal int Transitions { get; private set; }

    private float _lowAccum, _highAccum, _cooldown;

    internal void SetTarget(int targetFps)
    {
        int clamped = FpsDeepPolicy.ClampAdaptiveTarget(targetFps);
        if (clamped == TargetFps) return;
        TargetFps = clamped;
        Reset();
    }

    internal void Reset()
    {
        Tier = 0;
        _lowAccum = 0f;
        _highAccum = 0f;
        _cooldown = 0f;
        Phase = FpsAdaptivePhase.Steady;
    }

    // Returns true when Tier changed on this step.
    internal bool Step(float avgFps, float onePercentLowFps, float dtSeconds, bool eligible)
    {
        if (TargetFps <= 0)
        {
            Phase = FpsAdaptivePhase.Steady;
            if (Tier != 0) { Tier = 0; return true; }
            return false;
        }
        if (!eligible || !float.IsFinite(dtSeconds) || dtSeconds <= 0f || !float.IsFinite(avgFps) || avgFps <= 0f)
        {
            _lowAccum = 0f;
            _highAccum = 0f;
            Phase = FpsAdaptivePhase.Paused;
            return false;
        }

        float dt = Math.Min(dtSeconds, 1.0f);
        if (_cooldown > 0f) _cooldown = Math.Max(0f, _cooldown - dt);

        float low = float.IsFinite(onePercentLowFps) && onePercentLowFps > 0f ? onePercentLowFps : avgFps;
        bool underTarget = avgFps < TargetFps * EscalateRatio || low < TargetFps * EscalateLowRatio;
        bool clearHeadroom = avgFps > TargetFps * RecoverRatio && low > TargetFps * RecoverLowRatio;

        if (underTarget && Tier < MaxTier)
        {
            _highAccum = 0f;
            _lowAccum += dt;
            Phase = FpsAdaptivePhase.Rising;
            if (_cooldown <= 0f && _lowAccum >= EscalateHoldSeconds)
            {
                Tier++;
                Transitions++;
                _lowAccum = 0f;
                _cooldown = EscalateCooldownSeconds;
                Phase = FpsAdaptivePhase.Steady;
                return true;
            }
            return false;
        }

        if (clearHeadroom && Tier > 0)
        {
            _lowAccum = 0f;
            _highAccum += dt;
            Phase = FpsAdaptivePhase.Easing;
            if (_cooldown <= 0f && _highAccum >= RecoverHoldSeconds)
            {
                Tier--;
                Transitions++;
                _highAccum = 0f;
                _cooldown = RecoverCooldownSeconds;
                Phase = FpsAdaptivePhase.Steady;
                return true;
            }
            return false;
        }

        // Inside deadband [0.90*target .. 1.07*target]: smoothly decay accumulators so noise never triggers.
        _lowAccum = Math.Max(0f, _lowAccum - dt * 0.5f);
        _highAccum = Math.Max(0f, _highAccum - dt * 0.5f);
        Phase = FpsAdaptivePhase.Steady;
        return false;
    }
}
