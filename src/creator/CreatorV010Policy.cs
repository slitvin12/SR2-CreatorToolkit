using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace CreatorToolkit;

internal enum RanchPlortTarget
{
    Refinery = 0,
    Market = 1,
    Silo = 2,
}

internal enum ChickenKind
{
    None = 0,
    Hen = 1,
    Roostro = 2,
    Chick = 3,
    Elder = 4,
}

internal enum StageCleanupKind
{
    Tarrs = 0,
    LoosePlorts = 1,
    LooseFood = 2,
    LooseChickens = 3,
}

// Pure deterministic policies & JSON stores for Creator Toolkit v0.10.0 features.
// Zero Unity/Il2Cpp/MelonLoader dependencies so every rule is offline-tested.
internal static class CreatorV010Policy
{
    internal const int MaxCameraPoses = 24;
    internal const int MaxVacLoadouts = 16;
    internal const int MaxVacSlotsPerLoadout = 12;
    internal const int MaxNameLength = 40;
    internal const int MaxJsonBytes = 128 * 1024;
    internal const int MaxPlortsPerSweep = 512;
    internal const int MaxStageActorsPerSweep = 512;
    internal const int MaxGardensPerSweep = 64;
    internal const float CoopAutoIntervalSeconds = 5f;

    internal static readonly float[] RanchRadii = { 25f, 50f, 80f, 120f };
    internal static readonly float[] StageRadii = { 15f, 30f, 60f, 100f };
    internal static readonly int[] CoopHenCaps = { 4, 8, 12, 16 };
    internal static readonly int[] CoopRoostroCaps = { 1, 2, 4 };

    internal readonly struct LightingPreset
    {
        internal readonly string Id;
        internal readonly string Title;
        internal readonly float Hour;
        internal LightingPreset(string id, string title, float hour) { Id = id; Title = title; Hour = hour; }
    }

    internal static readonly LightingPreset[] LightingPresets =
    {
        new("golden", "Золотой час · 06:30", 6.5f),
        new("noon", "Ясный полдень · 12:00", 12.0f),
        new("sunset", "Тёплый закат · 17:45", 17.75f),
        new("night", "Звёздная ночь · 23:00", 23.0f),
    };

    internal static float ClampRanchRadius(float value)
    {
        if (!float.IsFinite(value)) return 50f;
        float best = RanchRadii[0];
        float bestDiff = Math.Abs(value - best);
        for (int i = 1; i < RanchRadii.Length; i++)
        {
            float d = Math.Abs(value - RanchRadii[i]);
            if (d < bestDiff) { best = RanchRadii[i]; bestDiff = d; }
        }
        return best;
    }

    internal static float ClampStageRadius(float value)
    {
        if (!float.IsFinite(value)) return 30f;
        float best = StageRadii[0];
        float bestDiff = Math.Abs(value - best);
        for (int i = 1; i < StageRadii.Length; i++)
        {
            float d = Math.Abs(value - StageRadii[i]);
            if (d < bestDiff) { best = StageRadii[i]; bestDiff = d; }
        }
        return best;
    }

    internal static int ClampHenCap(int value)
    {
        int best = CoopHenCaps[1];
        int bestDiff = int.MaxValue;
        for (int i = 0; i < CoopHenCaps.Length; i++)
        {
            int d = Math.Abs(value - CoopHenCaps[i]);
            if (d < bestDiff) { best = CoopHenCaps[i]; bestDiff = d; }
        }
        return best;
    }

    internal static int ClampRoostroCap(int value)
    {
        int best = CoopRoostroCaps[1];
        int bestDiff = int.MaxValue;
        for (int i = 0; i < CoopRoostroCaps.Length; i++)
        {
            int d = Math.Abs(value - CoopRoostroCaps[i]);
            if (d < bestDiff) { best = CoopRoostroCaps[i]; bestDiff = d; }
        }
        return best;
    }

    internal static float NormalizeYaw(float yaw)
    {
        if (!float.IsFinite(yaw)) return 0f;
        float r = yaw % 360f;
        if (r < 0f) r += 360f;
        return r >= 360f ? 0f : r;
    }

    internal static float ClampPitch(float pitch)
    {
        if (!float.IsFinite(pitch)) return 0f;
        // Convert Unity 0..360 euler X into signed -180..180 first.
        float p = pitch % 360f;
        if (p > 180f) p -= 360f;
        else if (p < -180f) p += 360f;
        return Math.Clamp(p, -89f, 89f);
    }

    internal static float ClampPoseFov(float fov) => CapturePolicy.Fov(fov);

    internal static string CleanName(string raw, string fallback)
    {
        string cleaned = TextEditBuffer.Sanitize(raw ?? "", MaxNameLength).Trim();
        return cleaned.Length > 0 ? cleaned : fallback;
    }

    internal static ChickenKind ClassifyChicken(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return ChickenKind.None;
        int dot = reference.LastIndexOf('.');
        string name = dot >= 0 ? reference.Substring(dot + 1) : reference;
        if (name.Length == 0) return ChickenKind.None;
        if (name.StartsWith("Elder", StringComparison.OrdinalIgnoreCase) &&
            (name.EndsWith("Hen", StringComparison.OrdinalIgnoreCase) || name.EndsWith("Rooster", StringComparison.OrdinalIgnoreCase)))
            return ChickenKind.Elder;
        if (name.EndsWith("Chick", StringComparison.OrdinalIgnoreCase)) return ChickenKind.Chick;
        if (string.Equals(name, "Rooster", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Rooster", StringComparison.OrdinalIgnoreCase))
            return ChickenKind.Roostro;
        if (name.EndsWith("Hen", StringComparison.OrdinalIgnoreCase)) return ChickenKind.Hen;
        return ChickenKind.None;
    }

    internal static bool IsTarrReference(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return false;
        int dot = reference.LastIndexOf('.');
        string name = dot >= 0 ? reference.Substring(dot + 1) : reference;
        return string.Equals(name, "Tarr", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith("Tarr", StringComparison.OrdinalIgnoreCase);
    }

    // Decides how many birds of each group to trim from a single coop while keeping a healthy flock.
    internal static void ComputeCoopTrim(int elders, int hens, int roostros, int chicks, int maxHens, int maxRoostros, bool trimElders,
        out int removeElders, out int removeHens, out int removeRoostros, out int removeChicks)
    {
        elders = Math.Max(0, elders);
        hens = Math.Max(0, hens);
        roostros = Math.Max(0, roostros);
        chicks = Math.Max(0, chicks);
        maxHens = Math.Max(0, maxHens);
        maxRoostros = Math.Max(0, maxRoostros);
        removeElders = trimElders ? elders : 0;
        removeHens = Math.Max(0, hens - maxHens);
        removeRoostros = Math.Max(0, roostros - maxRoostros);
        int keptAdults = (elders - removeElders) + (hens - removeHens) + (roostros - removeRoostros);
        int chickLimit = Math.Max(4, (maxHens + maxRoostros) * 2 - keptAdults);
        removeChicks = Math.Max(0, chicks - chickLimit);
    }

    // ── Smooth Cinematic Camera Rotation & Auto-Pan Policy ────────────────────────────────
    internal const string CameraRigFile = "camera-rig.cfg";
    internal const float MinCameraSmoothness = 0.05f;
    internal const float MaxCameraSmoothness = 0.95f;
    internal const float DefaultCameraSmoothness = 0.65f;
    internal const float MinCameraTauSeconds = 0.04f;
    internal const float MaxCameraTauSeconds = 0.48f;
    internal const float MinCameraDeltaTime = 0.0005f;
    internal const float MaxCameraDeltaTime = 0.05f;
    internal const float CameraCutYawDegrees = 75f;
    internal const float CameraCutPitchDegrees = 60f;
    internal const float MinAutoPanYaw = -45f;
    internal const float MaxAutoPanYaw = 45f;
    internal const float DefaultAutoPanYaw = 12f;
    internal const float MinAutoPanPitch = -15f;
    internal const float MaxAutoPanPitch = 15f;
    internal const float DefaultAutoPanPitch = 0f;

    // ── Spawn Inspector Quantity Row Layout Budget ────────────────────────────────────────
    internal const float SpawnRightPanelWidth = 366f;
    internal const float SpawnCardPad = 18f;
    internal const float SpawnPlaceButtonWidth = 172f;
    internal const float SpawnQuantityRowGap = 8f;
    internal const float SpawnQuantityRowHeight = 38f;

    internal static void ComputeSpawnQuantityRow(
        float cardWidth,
        out float labelX,
        out float labelWidth,
        out float buttonX,
        out float buttonWidth,
        out float rowHeight)
    {
        float inner = Math.Max(120f, cardWidth - SpawnCardPad * 2f);
        buttonWidth = Math.Min(SpawnPlaceButtonWidth, MathF.Floor(inner * 0.54f));
        labelX = SpawnCardPad;
        labelWidth = Math.Max(80f, inner - buttonWidth - SpawnQuantityRowGap);
        buttonX = SpawnCardPad + labelWidth + SpawnQuantityRowGap;
        rowHeight = SpawnQuantityRowHeight;
    }

    internal static float ClampCameraSmoothness(float value)
    {
        if (!float.IsFinite(value)) return DefaultCameraSmoothness;
        return MathF.Round(Math.Clamp(value, MinCameraSmoothness, MaxCameraSmoothness) * 100f) / 100f;
    }

    internal static float CameraTauSeconds(float smoothness)
    {
        float clamped = ClampCameraSmoothness(smoothness);
        float t = (clamped - MinCameraSmoothness) / (MaxCameraSmoothness - MinCameraSmoothness);
        return MinCameraTauSeconds + (0.35f * t + 0.65f * t * t) * (MaxCameraTauSeconds - MinCameraTauSeconds);
    }

    internal static float ClampPitchRange(float pitch, float minPitch, float maxPitch)
    {
        float p = ClampPitch(pitch);
        float lo = float.IsFinite(minPitch) ? Math.Clamp(minPitch, -89f, 89f) : -89f;
        float hi = float.IsFinite(maxPitch) ? Math.Clamp(maxPitch, -89f, 89f) : 89f;
        if (hi < lo) { float swap = lo; lo = hi; hi = swap; }
        return Math.Clamp(p, lo, hi);
    }

    internal static float ClampAutoPanYaw(float degPerSec)
    {
        if (!float.IsFinite(degPerSec)) return DefaultAutoPanYaw;
        return MathF.Round(Math.Clamp(degPerSec, MinAutoPanYaw, MaxAutoPanYaw) * 2f) / 2f;
    }

    internal static float ClampAutoPanPitch(float degPerSec)
    {
        if (!float.IsFinite(degPerSec)) return DefaultAutoPanPitch;
        return MathF.Round(Math.Clamp(degPerSec, MinAutoPanPitch, MaxAutoPanPitch) * 2f) / 2f;
    }

    internal static float DeltaAngle(float fromDeg, float toDeg)
    {
        if (!float.IsFinite(fromDeg) || !float.IsFinite(toDeg)) return 0f;
        float d = (toDeg - fromDeg) % 360f;
        if (d > 180f) d -= 360f;
        else if (d <= -180f) d += 360f;
        return d;
    }

    // Analytic critically damped spring: unconditionally stable at any FPS, zero overshoot, C1 smooth.
    internal static void StepCriticallyDampedScalar(ref float current, ref float velocity, float target, float tau, float dt)
    {
        if (!float.IsFinite(target)) target = 0f;
        if (!float.IsFinite(current)) { current = target; velocity = 0f; return; }
        if (!float.IsFinite(velocity)) velocity = 0f;
        if (!float.IsFinite(dt) || dt <= 0f) return;
        if (!float.IsFinite(tau) || tau <= 0.001f) { current = target; velocity = 0f; return; }
        float step = Math.Min(dt, 0.1f);
        float omega = 2f / tau;
        float x0 = current - target;
        float temp = velocity + omega * x0;
        float exp = MathF.Exp(-omega * step);
        current = target + (x0 + temp * step) * exp;
        velocity = (velocity - omega * temp * step) * exp;
        if (MathF.Abs(current - target) < 0.0005f && MathF.Abs(velocity) < 0.001f)
        {
            current = target;
            velocity = 0f;
        }
    }

    internal static void StepCriticallyDampedAngle(ref float currentYaw, ref float velocity, float targetYaw, float tau, float dt)
    {
        targetYaw = NormalizeYaw(targetYaw);
        if (!float.IsFinite(currentYaw)) { currentYaw = targetYaw; velocity = 0f; return; }
        float rel = DeltaAngle(targetYaw, currentYaw);
        StepCriticallyDampedScalar(ref rel, ref velocity, 0f, tau, dt);
        currentYaw = NormalizeYaw(targetYaw + rel);
    }

    internal struct SmoothCameraState
    {
        internal bool Tracking;
        internal bool ExternalJump;
        internal float TargetYaw;
        internal float TargetPitch;
        internal float CurrentYaw;
        internal float CurrentPitch;
        internal float VelocityYaw;
        internal float VelocityPitch;
        internal float LastObservedYaw;
        internal float LastObservedPitch;
        internal float AutoPanBlend;
    }

    internal static void ResetSmoothCamera(ref SmoothCameraState state)
    {
        state.Tracking = false;
        state.ExternalJump = false;
        state.VelocityYaw = 0f;
        state.VelocityPitch = 0f;
        state.AutoPanBlend = 0f;
    }

    internal static void SnapSmoothCamera(ref SmoothCameraState state, float yaw, float pitch, float minPitch = -89f, float maxPitch = 89f)
    {
        float y = NormalizeYaw(yaw);
        float p = ClampPitchRange(pitch, minPitch, maxPitch);
        state.Tracking = true;
        state.ExternalJump = false;
        state.TargetYaw = state.CurrentYaw = state.LastObservedYaw = y;
        state.TargetPitch = state.CurrentPitch = state.LastObservedPitch = p;
        state.VelocityYaw = 0f;
        state.VelocityPitch = 0f;
    }

    // Minecraft-F8 / CineCam inertial smooth camera step:
    //  - Extracts exact raw frame input delta since LastObservedYaw/Pitch (0% eaten input).
    //  - Guards against teleports / respawns / discontinuous cuts (>75 deg yaw or >60 deg pitch).
    //  - Accumulates full un-attenuated target angles + optional constant-speed Auto-Pan.
    //  - Advances CurrentYaw/Pitch with an analytic critically-damped 2nd-order angular spring.
    internal static bool StepSmoothCamera(
        ref SmoothCameraState state,
        float gameYaw,
        float gamePitch,
        float minPitch,
        float maxPitch,
        float rawDeltaTime,
        bool smoothLook,
        float smoothness,
        bool autoPanActive,
        float autoPanYawDegPerSec,
        float autoPanPitchDegPerSec)
    {
        if (!float.IsFinite(gameYaw) || !float.IsFinite(gamePitch))
        {
            ResetSmoothCamera(ref state);
            return false;
        }

        float curGameYaw = NormalizeYaw(gameYaw);
        float curGamePitch = ClampPitchRange(gamePitch, minPitch, maxPitch);

        if (!state.Tracking || state.ExternalJump)
        {
            SnapSmoothCamera(ref state, curGameYaw, curGamePitch, minPitch, maxPitch);
            return false;
        }

        float rawDeltaYaw = DeltaAngle(state.LastObservedYaw, curGameYaw);
        float rawDeltaPitch = DeltaAngle(state.LastObservedPitch, curGamePitch);

        if (MathF.Abs(rawDeltaYaw) > CameraCutYawDegrees || MathF.Abs(rawDeltaPitch) > CameraCutPitchDegrees)
        {
            SnapSmoothCamera(ref state, curGameYaw, curGamePitch, minPitch, maxPitch);
            return false;
        }

        if (!float.IsFinite(rawDeltaTime) || rawDeltaTime <= 0f)
        {
            state.LastObservedYaw = curGameYaw;
            state.LastObservedPitch = curGamePitch;
            return false;
        }

        float dt = Math.Clamp(rawDeltaTime, MinCameraDeltaTime, MaxCameraDeltaTime);

        state.TargetYaw = NormalizeYaw(state.TargetYaw + rawDeltaYaw);
        state.TargetPitch = ClampPitchRange(state.TargetPitch + rawDeltaPitch, minPitch, maxPitch);

        if (autoPanActive)
        {
            state.AutoPanBlend = Math.Min(1f, state.AutoPanBlend + dt / 0.35f);
            float yawRate = ClampAutoPanYaw(autoPanYawDegPerSec);
            float pitchRate = ClampAutoPanPitch(autoPanPitchDegPerSec);
            state.TargetYaw = NormalizeYaw(state.TargetYaw + yawRate * state.AutoPanBlend * dt);
            state.TargetPitch = ClampPitchRange(state.TargetPitch + pitchRate * state.AutoPanBlend * dt, minPitch, maxPitch);
        }
        else
        {
            state.AutoPanBlend = 0f;
        }

        if (smoothLook)
        {
            float tau = CameraTauSeconds(smoothness);
            StepCriticallyDampedAngle(ref state.CurrentYaw, ref state.VelocityYaw, state.TargetYaw, tau, dt);
            StepCriticallyDampedScalar(ref state.CurrentPitch, ref state.VelocityPitch, state.TargetPitch, tau, dt);
            state.CurrentPitch = ClampPitchRange(state.CurrentPitch, minPitch, maxPitch);
        }
        else
        {
            state.CurrentYaw = state.TargetYaw;
            state.CurrentPitch = state.TargetPitch;
            state.VelocityYaw = 0f;
            state.VelocityPitch = 0f;
        }

        state.LastObservedYaw = curGameYaw;
        state.LastObservedPitch = curGamePitch;
        return true;
    }

    internal struct CameraRigConfig
    {
        internal bool SmoothEnabled;
        internal float Smoothness;
        internal float AutoPanYaw;
        internal float AutoPanPitch;
    }

    internal static CameraRigConfig DefaultCameraRigConfig() => new()
    {
        SmoothEnabled = false,
        Smoothness = DefaultCameraSmoothness,
        AutoPanYaw = DefaultAutoPanYaw,
        AutoPanPitch = DefaultAutoPanPitch,
    };

    internal static CameraRigConfig ParseCameraRigConfig(string text)
    {
        var cfg = DefaultCameraRigConfig();
        if (string.IsNullOrEmpty(text)) return cfg;
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string k = line.Substring(0, eq).Trim().ToLowerInvariant();
            string v = line.Substring(eq + 1).Trim();
            switch (k)
            {
                case "smooth.enabled":
                    cfg.SmoothEnabled = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "smooth.amount":
                    if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float sm))
                        cfg.Smoothness = ClampCameraSmoothness(sm);
                    break;
                case "pan.yaw":
                    if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float py))
                        cfg.AutoPanYaw = ClampAutoPanYaw(py);
                    break;
                case "pan.pitch":
                    if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float pp))
                        cfg.AutoPanPitch = ClampAutoPanPitch(pp);
                    break;
            }
        }
        return cfg;
    }

    internal static string SerializeCameraRigConfig(CameraRigConfig cfg)
    {
        var sb = new StringBuilder("# Creator Toolkit: smooth cinematic camera rig (auto-pan always starts off)\n");
        sb.Append("smooth.enabled=").Append(cfg.SmoothEnabled ? "1" : "0").Append('\n');
        sb.Append("smooth.amount=").Append(ClampCameraSmoothness(cfg.Smoothness).ToString("0.00", CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("pan.yaw=").Append(ClampAutoPanYaw(cfg.AutoPanYaw).ToString("0.0", CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("pan.pitch=").Append(ClampAutoPanPitch(cfg.AutoPanPitch).ToString("0.0", CultureInfo.InvariantCulture)).Append('\n');
        return sb.ToString();
    }

    // ── Clean HUD-less Lossless PNG Screenshot Policy ─────────────────────────────────────
    internal const string ScreenshotConfigFile = "screenshots.cfg";
    internal const string DefaultScreenshotHotkey = "F9";
    internal static readonly int[] ScreenshotScales = { 1, 2, 4 };
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] PngIendTrailer = { 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82 };
    private static readonly char[] ForbiddenPathChars = { '"', '*', '?', '<', '>', '|' };

    internal static int ClampScreenshotScale(int scale)
    {
        int best = ScreenshotScales[0];
        int bestDiff = int.MaxValue;
        for (int i = 0; i < ScreenshotScales.Length; i++)
        {
            int d = Math.Abs(scale - ScreenshotScales[i]);
            if (d < bestDiff) { best = ScreenshotScales[i]; bestDiff = d; }
        }
        return best;
    }

    internal static bool ValidateScreenshotFolder(string raw, out string normalized, out string error)
    {
        normalized = "";
        error = null;
        string trimmed = (raw ?? "").Trim().Trim('"');
        if (trimmed.Length == 0) { error = "Укажите путь к папке для скриншотов."; return false; }
        if (trimmed.Length > 240) { error = "Путь к папке слишком длинный (макс. 240 символов)."; return false; }
        for (int i = 0; i < trimmed.Length; i++)
        {
            char c = trimmed[i];
            if (char.IsControl(c) || Array.IndexOf(ForbiddenPathChars, c) >= 0)
            { error = "Путь содержит недопустимые символы."; return false; }
        }
        if (!Path.IsPathRooted(trimmed)) { error = "Укажите полный путь к папке (например, C:\\Users\\...)."; return false; }
        foreach (var part in trimmed.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
            if (part == "..") { error = "Путь не должен содержать «..»."; return false; }
        try
        {
            string full = Path.GetFullPath(trimmed);
            string root = Path.GetPathRoot(full) ?? "";
            if (full.Length > root.Length) full = full.TrimEnd('\\', '/');
            normalized = full;
            return true;
        }
        catch
        {
            error = "Некорректный путь к папке.";
            return false;
        }
    }

    internal static string BuildScreenshotFileName(DateTime localNow, int sequence)
    {
        int seq = Math.Clamp(sequence, 1, 999);
        return string.Format(CultureInfo.InvariantCulture, "SR2_{0:yyyy-MM-dd_HH-mm-ss}_{1:D3}.png", localNow, seq);
    }

    internal static bool IsCompletePng(byte[] header, byte[] tail, out int width, out int height)
    {
        width = height = 0;
        if (header == null || header.Length < 24 || tail == null || tail.Length < PngIendTrailer.Length) return false;
        for (int i = 0; i < PngSignature.Length; i++)
            if (header[i] != PngSignature[i]) return false;
        if (header[12] != (byte)'I' || header[13] != (byte)'H' || header[14] != (byte)'D' || header[15] != (byte)'R')
            return false;
        int w = (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19];
        int h = (header[20] << 24) | (header[21] << 16) | (header[22] << 8) | header[23];
        if (w <= 0 || h <= 0 || w > 32768 || h > 32768) return false;
        int offset = tail.Length - PngIendTrailer.Length;
        for (int i = 0; i < PngIendTrailer.Length; i++)
            if (tail[offset + i] != PngIendTrailer[i]) return false;
        width = w;
        height = h;
        return true;
    }

    internal struct ScreenshotConfig
    {
        internal string Folder;
        internal string Hotkey;
        internal int Scale;
        internal bool HideHud;
        internal bool ShowToast;
    }

    internal static ScreenshotConfig DefaultScreenshotConfig(string defaultFolder) => new()
    {
        Folder = defaultFolder ?? "",
        Hotkey = DefaultScreenshotHotkey,
        Scale = 1,
        HideHud = true,
        ShowToast = true,
    };

    internal static ScreenshotConfig ParseScreenshotConfig(string text, string defaultFolder)
    {
        var cfg = DefaultScreenshotConfig(defaultFolder);
        if (string.IsNullOrEmpty(text)) return cfg;
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string k = line.Substring(0, eq).Trim().ToLowerInvariant();
            string v = line.Substring(eq + 1).Trim();
            switch (k)
            {
                case "folder":
                    if (ValidateScreenshotFolder(v, out string norm, out _)) cfg.Folder = norm;
                    break;
                case "hotkey":
                    cfg.Hotkey = v.Length == 0 ? "" : (ActionHotkeyPolicy.Key(v) ?? cfg.Hotkey);
                    break;
                case "scale":
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int sc))
                        cfg.Scale = ClampScreenshotScale(sc);
                    break;
                case "hide_hud":
                    cfg.HideHud = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "show_toast":
                    cfg.ShowToast = v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase);
                    break;
            }
        }
        return cfg;
    }

    internal static string SerializeScreenshotConfig(ScreenshotConfig cfg)
    {
        var sb = new StringBuilder("# Creator Toolkit: clean HUD-less screenshot settings\n");
        sb.Append("folder=").Append(cfg.Folder ?? "").Append('\n');
        sb.Append("hotkey=").Append(string.IsNullOrEmpty(cfg.Hotkey) ? "" : (ActionHotkeyPolicy.Key(cfg.Hotkey) ?? "")).Append('\n');
        sb.Append("scale=").Append(ClampScreenshotScale(cfg.Scale).ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("hide_hud=").Append(cfg.HideHud ? "1" : "0").Append('\n');
        sb.Append("show_toast=").Append(cfg.ShowToast ? "1" : "0").Append('\n');
        return sb.ToString();
    }
}

internal sealed class CameraPoseRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Yaw { get; set; }
    public float Pitch { get; set; }
    public float Fov { get; set; } = CapturePolicy.DefaultFov;
    public bool CustomFov { get; set; }
    public bool Flying { get; set; }
    public long Created { get; set; }
}

internal sealed class CameraPoseStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public int Version { get; set; } = 1;
    public string Save { get; set; } = "";
    public List<CameraPoseRecord> Poses { get; set; } = new();

    internal string Json() => JsonSerializer.Serialize(this, Options);

    internal static CameraPoseStore Read(string text, string expectedSave)
    {
        if (string.IsNullOrEmpty(text) || text.Length > CreatorV010Policy.MaxJsonBytes)
            throw new InvalidDataException("Файл закладок камеры пуст или превышает допустимый размер.");
        var store = JsonSerializer.Deserialize<CameraPoseStore>(text)
            ?? throw new InvalidDataException("Файл закладок камеры не содержит данных.");
        store.Validate(expectedSave);
        return store;
    }

    internal void Validate(string expectedSave)
    {
        if (Version != 1) throw new InvalidDataException("Неподдерживаемая версия файла закладок камеры.");
        if (!WaypointStore.SaveKey(expectedSave) || !string.Equals(Save, expectedSave, StringComparison.Ordinal))
            throw new InvalidDataException("Файл закладок камеры принадлежит другому сейву.");
        Poses ??= new();
        if (Poses.Count > CreatorV010Policy.MaxCameraPoses)
            throw new InvalidDataException("Превышен лимит закладок камеры.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in Poses)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.Id) || p.Id.Length > 64 || !ids.Add(p.Id))
                throw new InvalidDataException("Некорректный или дублирующийся ID закладки камеры.");
            if (string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > CreatorV010Policy.MaxNameLength || p.Name.Any(char.IsControl))
                throw new InvalidDataException("Некорректное название закладки камеры.");
            if (string.IsNullOrWhiteSpace(p.Group) || p.Group.Length > 128 || p.Group.Any(char.IsControl))
                throw new InvalidDataException("Некорректная зона закладки камеры.");
            if (!ExplorerPolicy.Coordinates(p.X, p.Y, p.Z))
                throw new InvalidDataException("Некорректные координаты закладки камеры.");
            if (!float.IsFinite(p.Yaw) || !float.IsFinite(p.Pitch) || !float.IsFinite(p.Fov))
                throw new InvalidDataException("Некорректные углы или FOV закладки камеры.");
            p.Yaw = CreatorV010Policy.NormalizeYaw(p.Yaw);
            p.Pitch = CreatorV010Policy.ClampPitch(p.Pitch);
            p.Fov = CreatorV010Policy.ClampPoseFov(p.Fov);
        }
    }
}

internal sealed class VacSlotRecord
{
    public int Index { get; set; }
    public string ReferenceId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Count { get; set; }
}

internal sealed class VacLoadoutRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public List<VacSlotRecord> Slots { get; set; } = new();
    public long Created { get; set; }
}

internal sealed class VacLoadoutStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    public int Version { get; set; } = 1;
    public List<VacLoadoutRecord> Loadouts { get; set; } = new();

    internal string Json() => JsonSerializer.Serialize(this, Options);

    internal static VacLoadoutStore Read(string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > CreatorV010Policy.MaxJsonBytes)
            throw new InvalidDataException("Файл пресетов вакпака пуст или превышает допустимый размер.");
        var store = JsonSerializer.Deserialize<VacLoadoutStore>(text)
            ?? throw new InvalidDataException("Файл пресетов вакпака не содержит данных.");
        store.Validate();
        return store;
    }

    internal void Validate()
    {
        if (Version != 1) throw new InvalidDataException("Неподдерживаемая версия файла пресетов вакпака.");
        Loadouts ??= new();
        if (Loadouts.Count > CreatorV010Policy.MaxVacLoadouts)
            throw new InvalidDataException("Превышен лимит пресетов вакпака.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in Loadouts)
        {
            if (l == null || string.IsNullOrWhiteSpace(l.Id) || l.Id.Length > 64 || !ids.Add(l.Id))
                throw new InvalidDataException("Некорректный или дублирующийся ID пресета вакпака.");
            if (string.IsNullOrWhiteSpace(l.Name) || l.Name.Length > CreatorV010Policy.MaxNameLength || l.Name.Any(char.IsControl))
                throw new InvalidDataException("Некорректное название пресета вакпака.");
            l.Slots ??= new();
            if (l.Slots.Count > CreatorV010Policy.MaxVacSlotsPerLoadout)
                throw new InvalidDataException("Слишком много слотов в пресете вакпака.");
            var slotIndexes = new HashSet<int>();
            foreach (var s in l.Slots)
            {
                if (s == null || s.Index < 0 || s.Index >= CreatorV010Policy.MaxVacSlotsPerLoadout || !slotIndexes.Add(s.Index))
                    throw new InvalidDataException("Некорректный индекс слота в пресете вакпака.");
                if (string.IsNullOrWhiteSpace(s.ReferenceId) || s.ReferenceId.Length > 128 || s.ReferenceId.Any(char.IsControl))
                    throw new InvalidDataException("Некорректный ID ресурса в пресете вакпака.");
                if (s.Count < 1 || s.Count > 100000)
                    throw new InvalidDataException("Некорректное количество ресурса в пресете вакпака.");
                s.Name = CreatorV010Policy.CleanName(s.Name, s.ReferenceId);
            }
        }
    }
}
