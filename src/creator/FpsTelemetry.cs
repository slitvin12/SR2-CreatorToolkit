using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace CreatorToolkit;

// Zero-allocation rolling frame-time and 1% Low FPS tracker shared by Creator Toolkit and SlimeFPS.
// Strictly read-only passive observer: never mutates quality, camera, actors or saves.
internal static class FpsTelemetry
{
    private static readonly float[] Ring = new float[FpsTelemetryPolicy.WindowCapacity];
    private static readonly float[] Scratch = new float[FpsTelemetryPolicy.WindowCapacity];
    private static int _writeIndex, _filled, _lastFrame = -1;
    private static float _nextRefresh;
    private static string _cachedLang = "";
    private static int _cachedTier = -1;
    private static bool _cachedAdaptive, _cachedDeep;
    private static bool _configLoaded;
    private static string _configDir = "";

    internal static FpsTelemetrySnapshot Current { get; private set; } = FpsTelemetrySnapshot.Empty;
    internal static float EmaFps { get; private set; }
    internal static float EmaLowFps { get; private set; }
    internal static bool HudEnabled { get; private set; }
    internal static int Revision { get; private set; }

    // Preformatted display strings updated at most twice per second (zero OnGUI allocations).
    internal static string HeaderLine { get; private set; } = "";
    internal static string HudMainText { get; private set; } = "—";
    internal static string HudDetailText { get; private set; } = "";
    internal static string HudTierText { get; private set; } = "";

    internal static void EnsureConfigLoaded(string dataDirectory)
    {
        if (_configLoaded && string.Equals(_configDir, dataDirectory, StringComparison.Ordinal)) return;
        _configLoaded = true;
        _configDir = dataDirectory ?? "";
        if (string.IsNullOrEmpty(_configDir)) return;
        try
        {
            string file = Path.Combine(_configDir, "fps-telemetry.cfg");
            if (!File.Exists(file)) return;
            foreach (string raw in File.ReadAllLines(file))
            {
                string line = raw.Trim();
                if (line.StartsWith("telemetry.hud=", StringComparison.OrdinalIgnoreCase))
                {
                    string v = line.Substring("telemetry.hud=".Length).Trim();
                    HudEnabled = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        catch { /* non-fatal display preference */ }
    }

    internal static void SetHudEnabled(bool enabled, string dataDirectory)
    {
        EnsureConfigLoaded(dataDirectory);
        if (HudEnabled == enabled) return;
        HudEnabled = enabled;
        Revision++;
        if (string.IsNullOrEmpty(dataDirectory)) return;
        try
        {
            string file = Path.Combine(dataDirectory, "fps-telemetry.cfg");
            string temp = file + ".tmp";
            File.WriteAllText(temp, "# SlimeFPS / Creator Toolkit: extended telemetry HUD\ntelemetry.hud=" + (enabled ? "1" : "0") + "\n");
            if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
        }
        catch { /* non-fatal */ }
    }

    internal static void ResetWindow()
    {
        _writeIndex = _filled = 0;
        _lastFrame = -1;
        _nextRefresh = 0f;
        EmaFps = 0f;
        EmaLowFps = 0f;
        Current = FpsTelemetrySnapshot.Empty;
        HeaderLine = "";
        HudMainText = "—";
        HudDetailText = "";
        HudTierText = "";
        Revision++;
    }

    internal static void Tick()
    {
        int frame = Time.frameCount;
        if (frame == _lastFrame) return;
        _lastFrame = frame;

        if (FpsTelemetryPolicy.AcceptDelta(Time.unscaledDeltaTime, out float ms))
        {
            Ring[_writeIndex] = ms;
            _writeIndex++;
            if (_writeIndex >= Ring.Length) _writeIndex = 0;
            if (_filled < Ring.Length) _filled++;
        }

        float now = Time.unscaledTime;
        var deep = ToolkitMod.I?.Optimization?.Deep;
        int tier = deep?.AdaptiveTier ?? 0;
        bool adaptive = deep?.AdaptiveActive == true;
        bool deepOn = deep?.Active == true;
        string lang = Loc.Language ?? "ru";

        if (now < _nextRefresh && lang == _cachedLang && tier == _cachedTier && adaptive == _cachedAdaptive && deepOn == _cachedDeep)
            return;

        if (now >= _nextRefresh)
        {
            _nextRefresh = now + FpsTelemetryPolicy.RefreshSeconds;
            if (_filled >= 4)
            {
                var snap = FpsTelemetryPolicy.Summarize(Ring, _filled, Scratch);
                Current = snap;
                if (snap.Valid)
                {
                    EmaFps = FpsTelemetryPolicy.StepEma(EmaFps, snap.AvgFps, 0.25f);
                    EmaLowFps = FpsTelemetryPolicy.StepEma(EmaLowFps, snap.OnePercentLowFps, 0.25f);
                }
            }
        }

        _cachedLang = lang;
        _cachedTier = tier;
        _cachedAdaptive = adaptive;
        _cachedDeep = deepOn;
        RebuildLabels(tier, adaptive, deepOn);
        Revision++;
    }

    private static void RebuildLabels(int tier, bool adaptive, bool deepOn)
    {
        var snap = Current;
        string msUnit = FpsLocCatalog.T("unit.ms");
        string lowTag = FpsLocCatalog.T("hud.low.tag");
        string tierTag = FpsLocCatalog.T("hud.tier.tag");

        if (!snap.Valid)
        {
            HudMainText = "—";
            HudDetailText = "";
            HudTierText = adaptive ? tierTag + tier : (deepOn ? "OPT" : "");
            HeaderLine = "";
            return;
        }

        string avgStr = Mathf.RoundToInt(snap.AvgFps).ToString(CultureInfo.InvariantCulture);
        string lowStr = Mathf.RoundToInt(snap.OnePercentLowFps).ToString(CultureInfo.InvariantCulture);
        string msStr = snap.AvgMs.ToString("0.0", CultureInfo.InvariantCulture);
        HudMainText = avgStr;
        HudDetailText = lowTag + " " + lowStr + " · " + msStr + " " + msUnit;
        HudTierText = adaptive ? tierTag + tier : (deepOn ? "OPT" : "");
        HeaderLine = avgStr + " FPS · " + lowTag + " " + lowStr + " · " + msStr + " " + msUnit +
            (HudTierText.Length > 0 ? " · " + HudTierText : "");
    }
}
