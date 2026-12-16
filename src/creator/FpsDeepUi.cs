using System;
using System.Globalization;
using UnityEngine;

namespace CreatorToolkit;

// Subpages 4 ("Upscale"), 5 ("Scene / HDRP" + FrameSettings passes), and 6 ("Auto-FPS") of
// OptimizationPage — shared identically between Creator Toolkit (Tab 8) and SlimeFPS (F8 window).
// Uses only L.Label / L.Box / Button / Hint wrappers and FpsLocCatalog for 9-language parity.
internal sealed partial class ToolkitUi
{
    private static readonly int[] DeepCascadeValues = { 0, 2, 1 };
    private static readonly int[] DeepSkinValues = { 0, 2, 1 };
    private static readonly int[] DeepAaValues = { 0, 1, 2 };
    private static readonly int[] DeepTerrainValues = { 0, 1, 2 };

    private static readonly FpsUpscaleBackend[] UpscaleBackends =
    {
        FpsUpscaleBackend.Off, FpsUpscaleBackend.DLSS, FpsUpscaleBackend.FSR2, FpsUpscaleBackend.STP, FpsUpscaleBackend.TAAU
    };
    private static readonly FpsUpscalePreset[] UpscalePresets =
    {
        FpsUpscalePreset.NativeAA, FpsUpscalePreset.Quality, FpsUpscalePreset.Balanced,
        FpsUpscalePreset.Performance, FpsUpscalePreset.UltraPerformance, FpsUpscalePreset.Custom
    };
    private static readonly string[] UpscalePresetKeys =
    {
        "upscale.preset.native", "upscale.preset.quality", "upscale.preset.balanced",
        "upscale.preset.perf", "upscale.preset.ultra", "upscale.preset.custom"
    };
    private static readonly (FpsFramePassMask Bit, string Key)[] HdrpPassItems =
    {
        (FpsFramePassMask.SSR, "pass.ssr"),
        (FpsFramePassMask.SSAO, "pass.ssao"),
        (FpsFramePassMask.SSGI, "pass.ssgi"),
        (FpsFramePassMask.ContactShadows, "pass.contact"),
        (FpsFramePassMask.SubsurfaceScattering, "pass.sss"),
        (FpsFramePassMask.Volumetrics, "pass.vol"),
        (FpsFramePassMask.VolumetricClouds, "pass.clouds"),
        (FpsFramePassMask.Decals, "pass.decals"),
        (FpsFramePassMask.Distortion, "pass.distort"),
        (FpsFramePassMask.PostFxLite, "pass.postlite"),
        (FpsFramePassMask.Bloom, "pass.bloom"),
        (FpsFramePassMask.PlanarReflections, "pass.probes")
    };

    private void GraphicsUpscaling(Rect area)
    {
        var upscaler = _app.Optimization.Upscaler;
        float pad = 16f, w = area.width, iw = w - pad * 2f;
        bool outerEnabled = GUI.enabled;

        // ── Top Card: Native HDRP Upscaling (y = 108..314, h = 206) ──────────────────────
        L.Box(new Rect(0, 108, w, 206), GUIContent.none, _card);
        float titleW = iw * 0.44f;
        L.Label(new Rect(pad, 114, titleW, 24), FpsLocCatalog.T("card.upscale.title"), _tableHeading);

        string liveRes;
        if (!upscaler.DrsWriteVerified && upscaler.DrsWriteReason != "pending")
            liveRes = FpsLocCatalog.Format("upscale.live.blocked", upscaler.DrsWriteReason);
        else if (upscaler.ActiveBackend != FpsUpscaleBackend.Off && upscaler.ScaledSize.x > 0 && upscaler.ScaledSize.y > 0)
            liveRes = FpsLocCatalog.Format("upscale.live.active", upscaler.ScaledSize.x, upscaler.ScaledSize.y, Screen.width, Screen.height, upscaler.ActiveRenderPercent);
        else
            liveRes = FpsLocCatalog.Format("upscale.live.off", Screen.width, Screen.height);
        L.Label(new Rect(pad + titleW + 8f, 115, iw - titleW - 8f, 24), liveRes, _small);

        string yes = FpsLocCatalog.T("upscale.hw.yes"), no = FpsLocCatalog.T("upscale.hw.no");
        string fgTag = upscaler.NativeFgDetected ? yes : FpsLocCatalog.T("upscale.hw.fgna");
        L.Label(new Rect(pad, 140, iw, 22),
            FpsLocCatalog.Format("upscale.hw.line",
                upscaler.DlssDetected ? yes : no,
                upscaler.Fsr2Detected ? yes : no,
                upscaler.StpSupported ? yes : no,
                fgTag), _small);

        // Method row (y = 166, h = 34)
        L.Label(new Rect(pad, 166, 92, 34), FpsLocCatalog.T("upscale.method"), _small);
        float mx = pad + 96f, mw = (iw - 96f - 24f) / 5f;
        for (int i = 0; i < UpscaleBackends.Length; i++)
        {
            var b = UpscaleBackends[i];
            bool supported = b == FpsUpscaleBackend.Off ||
                (upscaler.DrsWriteVerified && FpsUpscalerPolicy.IsBackendSupported(b, upscaler.DlssDetected, upscaler.Fsr2Detected, upscaler.StpSupported));
            string cap = b switch
            {
                FpsUpscaleBackend.Off => FpsLocCatalog.T("state.off"),
                FpsUpscaleBackend.DLSS => "DLSS",
                FpsUpscaleBackend.FSR2 => "FSR 2",
                FpsUpscaleBackend.STP => "STP",
                _ => "TAAU"
            };
            GUI.enabled = outerEnabled && supported;
            if (Button(new Rect(mx + i * (mw + 6f), 166, mw, 34), cap, _upscaleDraft.Backend == b ? _selectedButton : _button))
            {
                _upscaleDraft = _upscaleDraft with { Backend = b };
                _renderChanged = true;
            }
        }
        GUI.enabled = outerEnabled;

        // Preset row (y = 206, h = 34)
        bool upscaleOn = _upscaleDraft.Backend != FpsUpscaleBackend.Off;
        L.Label(new Rect(pad, 206, 92, 34), FpsLocCatalog.T("upscale.preset"), _small);
        float px = pad + 96f, pw = (iw - 96f - 30f) / 6f;
        GUI.enabled = outerEnabled && upscaleOn;
        for (int i = 0; i < UpscalePresets.Length; i++)
        {
            var p = UpscalePresets[i];
            string cap = p == FpsUpscalePreset.NativeAA && _upscaleDraft.Backend == FpsUpscaleBackend.DLSS
                ? "DLAA"
                : FpsLocCatalog.T(UpscalePresetKeys[i]);
            if (Button(new Rect(px + i * (pw + 6f), 206, pw, 34), cap,
                upscaleOn && _upscaleDraft.Preset == p ? _selectedButton : _button))
            {
                int pct = p == FpsUpscalePreset.Custom
                    ? FpsUpscalerPolicy.ResolveRenderPercent(_upscaleDraft.Backend, _upscaleDraft.Preset, _upscaleDraft.CustomScalePercent)
                    : FpsUpscalerPolicy.ResolveRenderPercent(_upscaleDraft.Backend, p, _upscaleDraft.CustomScalePercent);
                _upscaleDraft = _upscaleDraft with { Preset = p, CustomScalePercent = pct };
                _renderChanged = true;
            }
        }

        // Scale steppers & Sharpness row (y = 246, h = 32)
        int effPct = FpsUpscalerPolicy.ResolveRenderPercent(_upscaleDraft.Backend, _upscaleDraft.Preset, _upscaleDraft.CustomScalePercent);
        L.Label(new Rect(pad, 246, 92, 32), FpsLocCatalog.T("upscale.scale"), _small);
        float sx = pad + 96f;
        if (Button(new Rect(sx, 246, 48, 32), "-5%", _button))
        {
            _upscaleDraft = _upscaleDraft with
            {
                Preset = FpsUpscalePreset.Custom,
                CustomScalePercent = FpsUpscalerPolicy.ClampScale(effPct - 5)
            };
            _renderChanged = true;
        }
        L.Label(new Rect(sx + 54f, 246, 62, 32), effPct.ToString(CultureInfo.InvariantCulture) + "%", _label);
        if (Button(new Rect(sx + 120f, 246, 48, 32), "+5%", _button))
        {
            _upscaleDraft = _upscaleDraft with
            {
                Preset = FpsUpscalePreset.Custom,
                CustomScalePercent = FpsUpscalerPolicy.ClampScale(effPct + 5)
            };
            _renderChanged = true;
        }

        float shLabelX = sx + 190f;
        L.Label(new Rect(shLabelX, 246, 86, 32), FpsLocCatalog.T("upscale.sharp"), _small);
        float shx = shLabelX + 90f, shw = (pad + iw - shx - 24f) / 5f;
        for (int i = 0; i < FpsUpscalerPolicy.SharpnessPresets.Length; i++)
        {
            int sh = FpsUpscalerPolicy.SharpnessPresets[i];
            if (Button(new Rect(shx + i * (shw + 6f), 246, shw, 32), sh + "%",
                upscaleOn && _upscaleDraft.SharpnessPercent == sh ? _selectedButton : _button))
            {
                _upscaleDraft = _upscaleDraft with { SharpnessPercent = sh };
                _renderChanged = true;
            }
        }
        GUI.enabled = outerEnabled;

        Hint(new Rect(pad, 284, iw, 26), FpsLocCatalog.T("upscale.hint"), _small);

        // ── Bottom Card: Frame Pacing & FG Companion (y = 322..466, h = 144) ─────────────
        L.Box(new Rect(0, 322, w, 144), GUIContent.none, _card);
        L.Label(new Rect(pad, 328, iw, 26), FpsLocCatalog.T("card.pacing.title"), _tableHeading);

        float halfW = (iw - 12f) / 2f;
        if (Button(new Rect(pad, 358, halfW, 38),
            FpsLocCatalog.T(_upscaleDraft.FgCleanFrames ? "pacing.lowlat.on" : "pacing.lowlat.off"),
            _upscaleDraft.FgCleanFrames ? _selectedButton : _button))
        {
            _upscaleDraft = _upscaleDraft with { FgCleanFrames = !_upscaleDraft.FgCleanFrames };
            _renderChanged = true;
        }

        GUI.enabled = outerEnabled && upscaleOn;
        if (Button(new Rect(pad + halfW + 12f, 358, halfW, 38),
            FpsLocCatalog.T(_upscaleDraft.AdaptiveDrs ? "pacing.adrs.on" : "pacing.adrs.off"),
            upscaleOn && _upscaleDraft.AdaptiveDrs ? _selectedButton : _button))
        {
            _upscaleDraft = _upscaleDraft with { AdaptiveDrs = !_upscaleDraft.AdaptiveDrs };
            _renderChanged = true;
        }
        GUI.enabled = outerEnabled;

        L.Label(new Rect(pad, 404, iw, 24), FpsLocCatalog.T("pacing.fg.note"), _small);
        Hint(new Rect(pad, 430, iw, 28), FpsLocCatalog.T("pacing.hint"), _small);
    }

    private void GraphicsSceneAndHdrp(Rect area)
    {
        float w = area.width, gap = 12f, col = (w - gap * 2f) / 3f, pad = 12f, iw = col - pad * 2f;
        float x1 = col + gap, x2 = (col + gap) * 2f;

        // ── Top Row (3 clean columns, y = 108..276, h = 168) ─────────────────────────────
        // Col 1: Ranch & Actors
        L.Box(new Rect(0, 108, col, 168), GUIContent.none, _card);
        L.Label(new Rect(pad, 112, iw, 24), FpsLocCatalog.T("card.actors.title"), _tableHeading);

        if (Button(new Rect(pad, 138, iw, 28),
            FpsLocCatalog.T(_deepDraft.ActorSkinAnimRelief ? "actors.skin.on" : "actors.skin.off"),
            _deepDraft.ActorSkinAnimRelief ? _selectedButton : _button))
        { _deepDraft = _deepDraft with { ActorSkinAnimRelief = !_deepDraft.ActorSkinAnimRelief }; _renderChanged = true; }

        if (Button(new Rect(pad, 170, iw, 28),
            FpsLocCatalog.T(_deepDraft.LooseItemRelief ? "actors.loose.on" : "actors.loose.off"),
            _deepDraft.LooseItemRelief ? _selectedButton : _button))
        { _deepDraft = _deepDraft with { LooseItemRelief = !_deepDraft.LooseItemRelief }; _renderChanged = true; }

        if (Button(new Rect(pad, 202, iw, 28),
            FpsLocCatalog.T(_deepDraft.ActorParticleThrottle ? "actors.fx.on" : "actors.fx.off"),
            _deepDraft.ActorParticleThrottle ? _selectedButton : _button))
        { _deepDraft = _deepDraft with { ActorParticleThrottle = !_deepDraft.ActorParticleThrottle }; _renderChanged = true; }

        L.Label(new Rect(pad, 236, 66, 28), FpsLocCatalog.T("actors.radius"), _small);
        float rx = pad + 68f, rw = (iw - 68f - 12f) / 4f;
        string mUnit = FpsLocCatalog.T("unit.m");
        for (int i = 0; i < FpsDeepPolicy.ActorDistancePresets.Length; i++)
        {
            int dist = FpsDeepPolicy.ActorDistancePresets[i];
            if (Button(new Rect(rx + i * (rw + 4f), 236, rw, 28), dist + mUnit,
                _deepDraft.ActorReliefDistance == dist ? _selectedButton : _button))
            { _deepDraft = _deepDraft with { ActorReliefDistance = dist }; _renderChanged = true; }
        }

        // Col 2: HDRP Lighting, Fog & Grass Shadows
        L.Box(new Rect(x1, 108, col, 168), GUIContent.none, _card);
        L.Label(new Rect(x1 + pad, 112, iw, 24), FpsLocCatalog.T("card.hdrp.short"), _tableHeading);

        if (Button(new Rect(x1 + pad, 138, iw, 28),
            FpsLocCatalog.T(_deepDraft.DisableVolumetricFog ? "hdrp.volfog.on" : "hdrp.volfog.off"),
            _deepDraft.DisableVolumetricFog ? _selectedButton : _button))
        { _deepDraft = _deepDraft with { DisableVolumetricFog = !_deepDraft.DisableVolumetricFog }; _renderChanged = true; }

        if (Button(new Rect(x1 + pad, 170, iw, 28),
            FpsLocCatalog.T(_deepDraft.DistantLightShadowsOff ? "hdrp.lights.on" : "hdrp.lights.off"),
            _deepDraft.DistantLightShadowsOff ? _selectedButton : _button))
        { _deepDraft = _deepDraft with { DistantLightShadowsOff = !_deepDraft.DistantLightShadowsOff }; _renderChanged = true; }

        if (Button(new Rect(x1 + pad, 202, iw, 28),
            FpsLocCatalog.T(_deepDraft.DecorShadowsOff ? "cull.decor.on" : "cull.decor.off"),
            _deepDraft.DecorShadowsOff ? _selectedButton : _button))
        { _deepDraft = _deepDraft with { DecorShadowsOff = !_deepDraft.DecorShadowsOff }; _renderChanged = true; }

        L.Label(new Rect(x1 + pad, 236, 86, 28), FpsLocCatalog.T("hdrp.cascades.short"), _small);
        float cx = x1 + pad + 88f, cw = (iw - 88f - 8f) / 3f;
        for (int i = 0; i < DeepCascadeValues.Length; i++)
        {
            int val = DeepCascadeValues[i];
            string cap = val == 0 ? FpsLocCatalog.T("state.game") : val.ToString(CultureInfo.InvariantCulture);
            if (Button(new Rect(cx + i * (cw + 4f), 236, cw, 28), cap,
                _deepDraft.ShadowCascades == val ? _selectedButton : _button))
            { _deepDraft = _deepDraft with { ShadowCascades = val }; _renderChanged = true; }
        }

        // Col 3: Layer Culling, Terrain & Quality
        L.Box(new Rect(x2, 108, col, 168), GUIContent.none, _card);
        L.Label(new Rect(x2 + pad, 112, iw, 24), FpsLocCatalog.T("card.layers.short"), _tableHeading);

        // Layer cull 4-chip row: Off (wider for RU/DE/PT) | 60% | 75% | 90%
        L.Label(new Rect(x2 + pad, 138, 56, 28), FpsLocCatalog.T("cull.layers.label"), _small);
        float lx = x2 + pad + 58f, availL = iw - 58f - 12f;
        float offW = Mathf.Max(64f, availL * 0.28f), pctW = (availL - offW) / 3f;
        if (Button(new Rect(lx, 138, offW, 28), FpsLocCatalog.T("state.off"),
            !_deepDraft.SphericalLayerCull ? _selectedButton : _button))
        { _deepDraft = _deepDraft with { SphericalLayerCull = false }; _renderChanged = true; }
        for (int i = 0; i < FpsDeepPolicy.LayerScalePresets.Length; i++)
        {
            int pct = FpsDeepPolicy.LayerScalePresets[i];
            if (Button(new Rect(lx + offW + 4f + i * (pctW + 4f), 138, pctW, 28), pct + "%",
                _deepDraft.SphericalLayerCull && _deepDraft.LayerCullScalePercent == pct ? _selectedButton : _button))
            { _deepDraft = _deepDraft with { SphericalLayerCull = true, LayerCullScalePercent = pct }; _renderChanged = true; }
        }

        // Terrain row (full-width 3 pills: Game | Med | High)
        L.Label(new Rect(x2 + pad, 170, 64, 28), FpsLocCatalog.T("cull.terrain.short"), _small);
        float tx = x2 + pad + 66f, tw3 = (iw - 66f - 8f) / 3f;
        for (int i = 0; i < DeepTerrainValues.Length; i++)
        {
            int val = DeepTerrainValues[i];
            string cap = val == 0 ? FpsLocCatalog.T("state.game")
                : val == 1 ? FpsLocCatalog.T("state.med")
                : FpsLocCatalog.T("state.high");
            if (Button(new Rect(tx + i * (tw3 + 4f), 170, tw3, 28), cap,
                _deepDraft.TerrainReliefLevel == val ? _selectedButton : _button))
            { _deepDraft = _deepDraft with { TerrainReliefLevel = val }; _renderChanged = true; }
        }

        // AA row (full-width 3 pills: Game | FXAA | Off)
        L.Label(new Rect(x2 + pad, 202, 64, 28), FpsLocCatalog.T("qual.aa.short"), _small);
        for (int i = 0; i < DeepAaValues.Length; i++)
        {
            int val = DeepAaValues[i];
            string cap = val == 0 ? FpsLocCatalog.T("state.game") : val == 1 ? "FXAA" : FpsLocCatalog.T("state.off");
            if (Button(new Rect(tx + i * (tw3 + 4f), 202, tw3, 28), cap,
                _deepDraft.AntialiasingCap == val ? _selectedButton : _button))
            { _deepDraft = _deepDraft with { AntialiasingCap = val }; _renderChanged = true; }
        }

        // Skin weights row (full-width 3 pills: Game | 2 | 1 — spacious for RU/EN/JA/DE)
        L.Label(new Rect(x2 + pad, 236, 64, 28), FpsLocCatalog.T("qual.skin.short"), _small);
        for (int i = 0; i < DeepSkinValues.Length; i++)
        {
            int val = DeepSkinValues[i];
            string cap = val == 0 ? FpsLocCatalog.T("state.game") : val.ToString(CultureInfo.InvariantCulture);
            if (Button(new Rect(tx + i * (tw3 + 4f), 236, tw3, 28), cap,
                _deepDraft.SkinWeightsCap == val ? _selectedButton : _button))
            { _deepDraft = _deepDraft with { SkinWeightsCap = val }; _renderChanged = true; }
        }

        // ── Bottom Full-Width Card: HDRP RenderGraph FrameSettings Pass Culling (y = 284..466)
        float bpad = 16f, biw = w - bpad * 2f;
        L.Box(new Rect(0, 284, w, 182), GUIContent.none, _card);
        float fastBtnW = 364f;
        L.Label(new Rect(bpad, 290, biw - fastBtnW - 12f, 24), FpsLocCatalog.T("card.passes.title"), _tableHeading);
        if (Button(new Rect(bpad + biw - fastBtnW, 288, fastBtnW, 26),
            FpsLocCatalog.T(_deepDraft.FastQualityFlags ? "qual.flags.on" : "qual.flags.off"),
            _deepDraft.FastQualityFlags ? _selectedButton : _button))
        { _deepDraft = _deepDraft with { FastQualityFlags = !_deepDraft.FastQualityFlags }; _renderChanged = true; }

        float pw = (biw - 24f) / 4f;
        for (int i = 0; i < HdrpPassItems.Length; i++)
        {
            int colIdx = i % 4, rowIdx = i / 4;
            var item = HdrpPassItems[i];
            bool off = (_upscaleDraft.DisabledPasses & item.Bit) != 0;
            if (Button(new Rect(bpad + colIdx * (pw + 8f), 320 + rowIdx * 38f, pw, 32),
                FpsLocCatalog.T(item.Key), off ? _selectedButton : _button))
            {
                _upscaleDraft = _upscaleDraft with
                {
                    DisabledPasses = off
                        ? _upscaleDraft.DisabledPasses & ~item.Bit
                        : _upscaleDraft.DisabledPasses | item.Bit
                };
                _renderChanged = true;
            }
        }
        Hint(new Rect(bpad, 436, biw, 24), FpsLocCatalog.T("passes.hint"), _small);
    }

    private void GraphicsAdaptive(Rect area)
    {
        var deep = _app.Optimization.Deep;
        var upscaler = _app.Optimization.Upscaler;
        float pad = 16f, w = area.width;

        // ── Top Full-Width Card: Adaptive FPS Target (y = 108..244, h = 136) ─────────────
        L.Box(new Rect(0, 108, w, 136), GUIContent.none, _card);
        L.Label(new Rect(pad, 114, w - pad * 2f, 28), FpsLocCatalog.T("card.adaptive.title"), _tableHeading);

        float bw = (w - pad * 2f - 32f) / 5f;
        for (int i = 0; i < FpsDeepPolicy.AdaptiveTargets.Length; i++)
        {
            int target = FpsDeepPolicy.AdaptiveTargets[i];
            string cap = target == 0 ? FpsLocCatalog.T("state.off") : target + " FPS";
            if (Button(new Rect(pad + i * (bw + 8f), 146, bw, 38), cap,
                _deepDraft.AdaptiveTargetFps == target ? _selectedButton : _button))
            { _deepDraft = _deepDraft with { AdaptiveTargetFps = target }; _renderChanged = true; }
        }

        string adaptiveStatus;
        if (deep.AdaptiveActive)
        {
            string phaseKey = deep.AdaptivePhase switch
            {
                FpsAdaptivePhase.Rising => "adaptive.phase.rising",
                FpsAdaptivePhase.Easing => "adaptive.phase.easing",
                FpsAdaptivePhase.Paused => "adaptive.phase.paused",
                _ => "adaptive.phase.steady"
            };
            adaptiveStatus = FpsLocCatalog.Format("adaptive.state.active",
                deep.Request.AdaptiveTargetFps, deep.AdaptiveTier, FpsLocCatalog.T(phaseKey));
        }
        else adaptiveStatus = FpsLocCatalog.T("adaptive.state.off");

        L.Label(new Rect(pad, 190, w - pad * 2f, 24), adaptiveStatus, _atlasDetail);
        Hint(new Rect(pad, 214, w - pad * 2f, 24), FpsLocCatalog.T("adaptive.hint"), _small);

        // ── Bottom Row: Live Telemetry (Left) & Active Engine Relief (Right) (y = 256..464)
        float col = (w - 20f) / 2f, rx = col + 20f, iw = col - pad * 2f;

        L.Box(new Rect(0, 256, col, 208), GUIContent.none, _card);
        L.Label(new Rect(pad, 264, iw, 28), FpsLocCatalog.T("card.telemetry.title"), _tableHeading);
        var snap = FpsTelemetry.Current;
        if (snap.Valid)
        {
            L.Label(new Rect(pad, 298, iw, 28),
                FpsLocCatalog.Format("telemetry.avg",
                    Mathf.RoundToInt(snap.AvgFps).ToString(CultureInfo.InvariantCulture),
                    snap.AvgMs.ToString("0.0", CultureInfo.InvariantCulture)), _label);
            L.Label(new Rect(pad, 330, iw, 28),
                FpsLocCatalog.Format("telemetry.low",
                    Mathf.RoundToInt(snap.OnePercentLowFps).ToString(CultureInfo.InvariantCulture),
                    snap.P99Ms.ToString("0.0", CultureInfo.InvariantCulture)), _label);
            L.Label(new Rect(pad, 362, iw, 26),
                FpsLocCatalog.Format("telemetry.peak",
                    snap.MaxMs.ToString("0.0", CultureInfo.InvariantCulture),
                    snap.Samples.ToString(CultureInfo.InvariantCulture)), _small);
        }
        else
        {
            L.Label(new Rect(pad, 316, iw, 40), FpsLocCatalog.T("telemetry.waiting"), _muted);
        }

        FpsTelemetry.EnsureConfigLoaded(_app.DataDirectory);
        if (Button(new Rect(pad, 404, iw, 42),
            FpsLocCatalog.T(FpsTelemetry.HudEnabled ? "hud.extended.on" : "hud.extended.off"),
            FpsTelemetry.HudEnabled ? _selectedButton : _button))
        {
            FpsTelemetry.SetHudEnabled(!FpsTelemetry.HudEnabled, _app.DataDirectory);
        }

        L.Box(new Rect(rx, 256, col, 208), GUIContent.none, _card);
        L.Label(new Rect(rx + pad, 264, iw, 28), FpsLocCatalog.T("card.relief.title"), _tableHeading);
        if (deep.Active || upscaler.Active)
        {
            string fogTag = deep.VolumetricFogLeases > 0 ? FpsLocCatalog.T("state.off") : FpsLocCatalog.T("state.game");
            string cascTag = deep.EffectiveRequest.ShadowCascades > 0
                ? deep.EffectiveRequest.ShadowCascades.ToString(CultureInfo.InvariantCulture)
                : FpsLocCatalog.T("state.game");
            string layerTag = deep.LayerCullActive
                ? deep.EffectiveRequest.LayerCullScalePercent + "%"
                : FpsLocCatalog.T("state.off");
            string upName = upscaler.ActiveBackend switch
            {
                FpsUpscaleBackend.DLSS => upscaler.ActiveRenderPercent >= 100 ? "DLAA" : "DLSS",
                FpsUpscaleBackend.FSR2 => upscaler.ActiveRenderPercent >= 100 ? "FSR 2 Native" : "FSR 2",
                FpsUpscaleBackend.STP => "STP",
                FpsUpscaleBackend.TAAU => "TAAU",
                _ => FpsLocCatalog.T("state.off")
            };
            string llTag = FpsLocCatalog.T(upscaler.FgCleanFramesActive ? "state.on" : "state.off");

            L.Label(new Rect(rx + pad, 294, iw, 26),
                FpsLocCatalog.Format("relief.actors", deep.TrackedActors, deep.CulledAnimators, deep.OffscreenSkinned), _atlasDetail);
            L.Label(new Rect(rx + pad, 324, iw, 26),
                FpsLocCatalog.Format("relief.loose", deep.CulledLooseShadows, deep.SleptLooseItems, deep.ThrottledParticles), _atlasDetail);
            L.Label(new Rect(rx + pad, 354, iw, 26),
                FpsLocCatalog.Format("relief.hdrp", fogTag, cascTag, deep.CulledPointLights, deep.DecorShadowsCulled), _atlasDetail);
            L.Label(new Rect(rx + pad, 384, iw, 26),
                FpsLocCatalog.Format("relief.layers", layerTag, deep.TerrainCount, deep.Conflicts + upscaler.Conflicts), _atlasDetail);
            L.Label(new Rect(rx + pad, 414, iw, 26),
                FpsLocCatalog.Format("relief.upscale", upName, upscaler.ActiveRenderPercent, upscaler.DisabledPassCount, llTag), _atlasDetail);
        }
        else
        {
            L.Label(new Rect(rx + pad, 316, iw, 64), FpsLocCatalog.T("relief.idle"), _muted);
        }
    }
}
