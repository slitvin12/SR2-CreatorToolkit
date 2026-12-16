using System;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppMonomiPark.KFC;
using Il2CppMonomiPark.SlimeRancher.Player.CharacterController;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.1 — Smooth Cinematic Camera Rotation & Constant-Speed Auto-Pan.
// Cooperative Harmony Postfix on KFCCameraHandler.CameraLateUpdate (0-arg void method, Priority.Last,
// installed once at startup in OnInitializeMelon) runs strictly AFTER FirstPersonCameraController
// updates _planarDirection / _targetVerticalAngle and BEFORE SRCharacterController.LateUpdate
// (DefaultExecutionOrder 1000) rotates the KCC motor and before HDRP renders.
//
// Why this eliminates all judder and input-eating:
//  1. Never runs before KFCCameraHandler.LateUpdate (unlike MelonMod.OnLateUpdate / SM_Component).
//  2. Never calls FirstPersonCameraController.SetRotation() per-frame (which tilted _followTransform.up,
//     corrupted yaw axes, wiped _targetVerticalAngle, and snapped ResetPosition() every frame).
//  3. Reads raw un-smoothed look deltas from _planarDirection / _targetVerticalAngle (zero head-bob
//     pollution, zero feedback-loop attenuation), advances a critically-damped 2nd-order angular spring,
//     and writes Transform.rotation = smoothPlanar * smoothVertical * CameraSpringEffect.
//  4. Seamlessly handles FreeCam / external cameras via LateTick fallback when CameraLateUpdate is not
//     driving Camera.main, and syncs target back to current view on disable / menu open (zero snap).
internal sealed class CreatorCameraRigTools
{
    internal static CreatorCameraRigTools Instance { get; private set; }
    internal static void Init(ToolkitMod app) => Instance = new CreatorCameraRigTools(app);

    private readonly ToolkitMod _app;
    private CreatorV010Policy.SmoothCameraState _state;
    private IntPtr _trackedCamPtr;
    private bool _trackedIsFreeCam;
    private int _lastHookFrame = -10;
    private float _saveAt = -1f;

    internal bool SmoothLook { get; private set; }
    internal float Smoothness { get; private set; } = CreatorV010Policy.DefaultCameraSmoothness;
    internal bool AutoPanActive { get; private set; }
    internal float AutoPanYaw { get; private set; } = CreatorV010Policy.DefaultAutoPanYaw;
    internal float AutoPanPitch { get; private set; } = CreatorV010Policy.DefaultAutoPanPitch;
    internal bool Active => SmoothLook || AutoPanActive;
    internal string Status { get; private set; } = "Обычный поворот камеры";

    private CreatorCameraRigTools(ToolkitMod app) => _app = app;

    private string ConfigPath() => string.IsNullOrEmpty(_app.DataDirectory)
        ? ""
        : Path.Combine(_app.DataDirectory, CreatorV010Policy.CameraRigFile);

    internal void Load()
    {
        string path = ConfigPath();
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        try
        {
            var cfg = CreatorV010Policy.ParseCameraRigConfig(File.ReadAllText(path, Encoding.UTF8));
            SmoothLook = cfg.SmoothEnabled;
            Smoothness = cfg.Smoothness;
            AutoPanYaw = cfg.AutoPanYaw;
            AutoPanPitch = cfg.AutoPanPitch;
            AutoPanActive = false; // Auto-pan never starts spinning on load.
            RefreshStatus();
        }
        catch (Exception e) { _app.LoggerInstance.Warning("[camera-rig] load: " + e.Message); }
    }

    private void QueueSave() => _saveAt = Time.unscaledTime + 0.35f;

    internal void Flush()
    {
        if (_saveAt < 0f) return;
        _saveAt = -1f;
        SaveNow();
    }

    private void SaveNow()
    {
        string path = ConfigPath();
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            Directory.CreateDirectory(_app.DataDirectory);
            var cfg = new CreatorV010Policy.CameraRigConfig
            {
                SmoothEnabled = SmoothLook,
                Smoothness = Smoothness,
                AutoPanYaw = AutoPanYaw,
                AutoPanPitch = AutoPanPitch,
            };
            string temp = path + ".tmp";
            File.WriteAllText(temp, CreatorV010Policy.SerializeCameraRigConfig(cfg), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }
        catch (Exception e) { _app.LoggerInstance.Warning("[camera-rig] save: " + e.Message); }
    }

    internal void SetSmoothLook(bool enabled, bool notify = true)
    {
        if (SmoothLook == enabled) return;
        SmoothLook = enabled;
        if (!Active) SyncAndRelease(null);
        else if (!SmoothLook)
        {
            // Keep current view angle without snapping forward to unseen coast target when turning off smoothing mid-AutoPan.
            if (_state.Tracking)
            {
                SyncGameLookToCurrent(_app.Player?.Controller?._cameraController);
                _state.TargetYaw = _state.LastObservedYaw = _state.CurrentYaw;
                _state.TargetPitch = _state.LastObservedPitch = _state.CurrentPitch;
            }
            _state.VelocityYaw = 0f;
            _state.VelocityPitch = 0f;
        }
        SaveNow();
        RefreshStatus();
        if (notify) _app.Notify(SmoothLook ? "Плавный поворот камеры: ВКЛ" : "Плавный поворот камеры: ВЫКЛ");
    }

    internal void SetSmoothness(float value)
    {
        float clamped = CreatorV010Policy.ClampCameraSmoothness(value);
        if (Mathf.Abs(clamped - Smoothness) < 0.001f) return;
        Smoothness = clamped;
        QueueSave();
        RefreshStatus();
    }

    internal void SetAutoPan(bool active, bool notify = true)
    {
        if (AutoPanActive == active) return;
        AutoPanActive = active;
        if (AutoPanActive) _state.AutoPanBlend = 0f;
        else if (!SmoothLook) SyncAndRelease(null);
        RefreshStatus();
        if (notify) _app.Notify(AutoPanActive ? "Автоповорот камеры: ВКЛ" : "Автоповорот камеры: ВЫКЛ");
    }

    internal void SetAutoPanYaw(float degPerSec)
    {
        float clamped = CreatorV010Policy.ClampAutoPanYaw(degPerSec);
        if (Mathf.Abs(clamped - AutoPanYaw) < 0.01f) return;
        AutoPanYaw = clamped;
        QueueSave();
        RefreshStatus();
    }

    internal void SetAutoPanPitch(float degPerSec)
    {
        float clamped = CreatorV010Policy.ClampAutoPanPitch(degPerSec);
        if (Mathf.Abs(clamped - AutoPanPitch) < 0.01f) return;
        AutoPanPitch = clamped;
        QueueSave();
        RefreshStatus();
    }

    internal void NotifyExternalCameraJump()
    {
        _state.ExternalJump = true;
        _state.VelocityYaw = 0f;
        _state.VelocityPitch = 0f;
    }

    private void ReleaseTracking()
    {
        CreatorV010Policy.ResetSmoothCamera(ref _state);
        _trackedCamPtr = IntPtr.Zero;
        _trackedIsFreeCam = false;
    }

    private void SyncAndRelease(SRCameraController camCtrl)
    {
        if (_state.Tracking && !_trackedIsFreeCam)
            SyncGameLookToCurrent(camCtrl ?? _app.Player?.Controller?._cameraController);
        ReleaseTracking();
    }

    private void SyncGameLookToCurrent(SRCameraController camCtrl)
    {
        if (camCtrl == null || camCtrl.WasCollected) return;
        ReadPitchLimits(camCtrl, out float minPitch, out float maxPitch);
        camCtrl._planarDirection = HorizontalForward(_state.CurrentYaw);
        camCtrl._targetVerticalAngle = CreatorV010Policy.ClampPitchRange(_state.CurrentPitch, minPitch, maxPitch);
    }

    private void RefreshStatus()
    {
        if (SmoothLook && AutoPanActive)
            Status = "Плавная камера (" + Mathf.RoundToInt(Smoothness * 100f) + "%) · автоповорот " + FormatRate(AutoPanYaw) + "°/с";
        else if (SmoothLook)
            Status = "Плавная камера активна · инерция " + Mathf.RoundToInt(Smoothness * 100f) + "%";
        else if (AutoPanActive)
            Status = "Автоповорот активен · " + FormatRate(AutoPanYaw) + "°/с";
        else
            Status = "Обычный поворот камеры";
    }

    private static string FormatRate(float v) => (v > 0f ? "+" : "") + v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    private bool IsBlocked() =>
        _app.MenuOpen || _app.Map.Busy || _app.Map.NativeMapOpen ||
        NativeUiPriority.HasNativeFocus || (_app.Coop?.UiOpen ?? false) || (_app.Coop?.ChatOpen ?? false) ||
        Time.timeScale <= 0f || Cursor.lockState != CursorLockMode.Locked;

    private static Vector3 HorizontalForward(float yawDeg)
    {
        float rad = yawDeg * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
    }

    private static void ReadPitchLimits(SRCameraController camCtrl, out float minPitch, out float maxPitch)
    {
        minPitch = -89f;
        maxPitch = 89f;
        var parms = camCtrl._parameters;
        if (parms == null || parms.WasCollected) return;
        float lo = parms._minVerticalAngle;
        float hi = parms._maxVerticalAngle;
        if (float.IsFinite(lo) && float.IsFinite(hi) && hi > lo)
        {
            minPitch = Mathf.Clamp(lo, -89f, 89f);
            maxPitch = Mathf.Clamp(hi, -89f, 89f);
        }
    }

    private static float ReadPlanarYaw(SRCameraController camCtrl)
    {
        Vector3 planar = camCtrl._planarDirection;
        if (float.IsFinite(planar.x) && float.IsFinite(planar.z) && (planar.x * planar.x + planar.z * planar.z) > 1e-6f)
            return CreatorV010Policy.NormalizeYaw(Mathf.Atan2(planar.x, planar.z) * Mathf.Rad2Deg);
        var tr = camCtrl.Transform;
        return (tr != null && !tr.WasCollected) ? CreatorV010Policy.NormalizeYaw(tr.rotation.eulerAngles.y) : 0f;
    }

    private static Quaternion ReadSpringRotation(SRCameraController camCtrl)
    {
        var spring = camCtrl.CameraSpringEffect;
        if (spring == null || spring.WasCollected) return Quaternion.identity;
        Vector3 sr = spring.RotationalSpringValue;
        if (!float.IsFinite(sr.x) || !float.IsFinite(sr.y) || !float.IsFinite(sr.z)) return Quaternion.identity;
        if (sr.sqrMagnitude < 1e-8f) return Quaternion.identity;
        return Quaternion.Euler(sr);
    }

    // Primary path: called from KFCCameraHandler.CameraLateUpdate Postfix right after
    // FirstPersonCameraController.UpdatePositionAndRotation and strictly before
    // SRCharacterController.LateUpdate (DefaultExecutionOrder 1000) & HDRP rendering.
    internal void OnAfterCameraLateUpdate(KFCCameraHandler handler)
    {
        if (!_app.Ready || !Active)
        {
            if (_state.Tracking) SyncAndRelease(null);
            return;
        }

        var camCtrl = handler?.TryCast<SRCameraHandler>()?._camera ?? _app.Player?.Controller?._cameraController;
        if (camCtrl == null || camCtrl.WasCollected)
        {
            if (_state.Tracking) ReleaseTracking();
            return;
        }

        var camTr = camCtrl.Transform;
        if (camTr == null || camTr.WasCollected)
        {
            if (_state.Tracking) ReleaseTracking();
            return;
        }

        // If an external FreeCam replaced Camera.main, let LateTick smooth that camera instead.
        var mainCam = Camera.main;
        if (mainCam != null && !mainCam.WasCollected && mainCam.transform.Pointer != camTr.Pointer)
            return;

        _lastHookFrame = Time.frameCount;

        if (IsBlocked())
        {
            if (_state.Tracking) SyncAndRelease(camCtrl);
            return;
        }

        StepSRCameraController(camCtrl, camTr);
    }

    private void StepSRCameraController(SRCameraController camCtrl, Transform camTr)
    {
        if (_trackedCamPtr != camCtrl.Pointer || _trackedIsFreeCam)
        {
            _trackedCamPtr = camCtrl.Pointer;
            _trackedIsFreeCam = false;
            CreatorV010Policy.ResetSmoothCamera(ref _state);
        }

        ReadPitchLimits(camCtrl, out float minPitch, out float maxPitch);
        float gameYaw = ReadPlanarYaw(camCtrl);
        float gamePitch = CreatorV010Policy.ClampPitchRange(camCtrl._targetVerticalAngle, minPitch, maxPitch);

        bool apply = CreatorV010Policy.StepSmoothCamera(
            ref _state,
            gameYaw,
            gamePitch,
            minPitch,
            maxPitch,
            Time.unscaledDeltaTime,
            SmoothLook,
            Smoothness,
            AutoPanActive,
            AutoPanYaw,
            AutoPanPitch);

        if (!apply) return;

        if (AutoPanActive)
        {
            // Keep the game's un-smoothed target direction synchronized with constant-speed Auto-Pan
            // so manual mouse deltas compose cleanly on top without drift or pitch wind-up.
            camCtrl._planarDirection = HorizontalForward(_state.TargetYaw);
            camCtrl._targetVerticalAngle = _state.TargetPitch;
            _state.LastObservedYaw = _state.TargetYaw;
            _state.LastObservedPitch = _state.TargetPitch;
        }

        Quaternion springRot = ReadSpringRotation(camCtrl);
        camTr.rotation = Quaternion.Euler(0f, _state.CurrentYaw, 0f) * Quaternion.Euler(_state.CurrentPitch, 0f, 0f) * springRot;
    }

    // Secondary / FreeCam & config-flush tick called from ToolkitMod.OnLateUpdate.
    internal void LateTick()
    {
        if (_saveAt >= 0f && Time.unscaledTime >= _saveAt) Flush();
        if (!_app.Ready || !Active)
        {
            if (_state.Tracking) SyncAndRelease(null);
            return;
        }

        if (IsBlocked())
        {
            if (_state.Tracking) SyncAndRelease(null);
            return;
        }

        // When our KFCCameraHandler.CameraLateUpdate Postfix is actively running, never double-step
        // inside MelonMod.OnLateUpdate (which runs earlier in Unity's execution order).
        if (CreatorCameraRigHooks.Available && (Time.frameCount - _lastHookFrame) < 2)
            return;

        var camCtrl = _app.Player?.Controller?._cameraController;
        var mainCam = Camera.main;
        if (mainCam == null || mainCam.WasCollected)
        {
            if (_state.Tracking) ReleaseTracking();
            return;
        }

        // Hook-unavailable fallback for Beatrix camera: still uses clean planar/pitch fields (never SetRotation).
        if (camCtrl != null && !camCtrl.WasCollected)
        {
            var camTr = camCtrl.Transform;
            if (camTr != null && !camTr.WasCollected && camTr.Pointer == mainCam.transform.Pointer)
            {
                StepSRCameraController(camCtrl, camTr);
                return;
            }
        }

        // FreeCam / external camera transform path (raw-delta extraction with 0% eaten input).
        var freeTr = mainCam.transform;
        if (_trackedCamPtr != freeTr.Pointer || !_trackedIsFreeCam)
        {
            _trackedCamPtr = freeTr.Pointer;
            _trackedIsFreeCam = true;
            CreatorV010Policy.ResetSmoothCamera(ref _state);
        }

        Vector3 curEuler = freeTr.rotation.eulerAngles;
        float freeYaw = CreatorV010Policy.NormalizeYaw(curEuler.y);
        float freePitch = CreatorV010Policy.ClampPitch(curEuler.x);

        bool apply = CreatorV010Policy.StepSmoothCamera(
            ref _state,
            freeYaw,
            freePitch,
            -89f,
            89f,
            Time.unscaledDeltaTime,
            SmoothLook,
            Smoothness,
            AutoPanActive,
            AutoPanYaw,
            AutoPanPitch);

        if (!apply) return;

        freeTr.rotation = Quaternion.Euler(_state.CurrentPitch, _state.CurrentYaw, 0f);
        Vector3 post = freeTr.rotation.eulerAngles;
        _state.LastObservedYaw = CreatorV010Policy.NormalizeYaw(post.y);
        _state.LastObservedPitch = CreatorV010Policy.ClampPitch(post.x);
    }

    internal bool Handle(string command)
    {
        switch (command)
        {
            case "smooth-cam-on": SetSmoothLook(true); return true;
            case "smooth-cam-off": SetSmoothLook(false); return true;
            case "auto-pan-on": SetAutoPan(true); return true;
            case "auto-pan-off": SetAutoPan(false); return true;
            default: return false;
        }
    }

    internal string Diagnostics() =>
        $"SmoothCamera: {SmoothLook} smoothness={Smoothness:F2} tauMs={CreatorV010Policy.CameraTauSeconds(Smoothness) * 1000f:F0} " +
        $"autoPan={AutoPanActive} yawRate={AutoPanYaw:F1} pitchRate={AutoPanPitch:F1} " +
        $"hook={CreatorCameraRigHooks.Available} mode={(_trackedIsFreeCam ? "freecam" : "sr-cam")} tracking={_state.Tracking}\n";

    internal void Reset()
    {
        AutoPanActive = false;
        SyncAndRelease(null);
        Flush();
        RefreshStatus();
    }

    internal void Shutdown()
    {
        AutoPanActive = false;
        SyncAndRelease(null);
        Flush();
    }
}

// Cooperative Harmony Postfix on KFCCameraHandler.CameraLateUpdate (0-parameter void method):
// installed once at mod initialization, Priority.Last, tracked by HookCoexistence, never cancels vanilla.
internal static class CreatorCameraRigHooks
{
    internal static bool Installed { get; private set; }
    internal static bool Available { get; private set; }
    internal static string InstallError { get; private set; } = "";

    internal static int Install(HarmonyLib.Harmony harmony)
    {
        if (Installed) return 0;
        Installed = true;
        MethodInfo original = null;
        HarmonyMethod post = null;
        try
        {
            original = AccessTools.Method(typeof(KFCCameraHandler), nameof(KFCCameraHandler.CameraLateUpdate), Type.EmptyTypes);
            if (original == null) throw new MissingMethodException(nameof(KFCCameraHandler), nameof(KFCCameraHandler.CameraLateUpdate));
            var method = AccessTools.Method(typeof(CreatorCameraRigHooks), nameof(AfterCameraLateUpdate));
            if (method == null) throw new MissingMethodException(nameof(CreatorCameraRigHooks), nameof(AfterCameraLateUpdate));
            post = new HarmonyMethod(method, HarmonyLib.Priority.Last);
            harmony.Patch(original, postfix: post);
            HookCoexistence.Track(original, post.method);
            Available = true;
            return 1;
        }
        catch (Exception e)
        {
            HookCoexistence.InstallFailed(original, post?.method, e);
            InstallError = "KFCCameraHandler.CameraLateUpdate: " + e.Message;
            ToolkitMod.I?.Fail("patch smooth camera", e);
            return 0;
        }
    }

    private static void AfterCameraLateUpdate(KFCCameraHandler __instance)
    {
        var rig = CreatorCameraRigTools.Instance;
        if (rig == null || !rig.Active) return;
        try { rig.OnAfterCameraLateUpdate(__instance); }
        catch (Exception e) { HookCoexistence.Fault(nameof(AfterCameraLateUpdate), e); }
    }
}
