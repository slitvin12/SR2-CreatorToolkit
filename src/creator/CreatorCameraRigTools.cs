using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Smooth Cinematic Camera Rotation & Constant-Speed Auto-Pan.
// Zero Harmony hooks: runs in OnLateUpdate after SRCharacterController updates rotation,
// reads exact frame look delta, integrates an analytic critically-damped angular spring,
// and restores 100% instant vanilla look responsiveness the moment both modes are OFF.
internal sealed class CreatorCameraRigTools
{
    internal static CreatorCameraRigTools Instance { get; private set; }
    internal static void Init(ToolkitMod app) => Instance = new CreatorCameraRigTools(app);

    private readonly ToolkitMod _app;
    private bool _tracking;
    private bool _externalJump;
    private float _targetYaw, _targetPitch;
    private float _curYaw, _curPitch;
    private float _velYaw, _velPitch;
    private float _lastAppliedYaw, _lastAppliedPitch;
    private float _panBlend;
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
        if (!Active) ReleaseTracking();
        else if (!SmoothLook) { _velYaw = 0f; _velPitch = 0f; }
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
        if (AutoPanActive) _panBlend = 0f;
        else if (!SmoothLook) ReleaseTracking();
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
        _externalJump = true;
        _velYaw = 0f;
        _velPitch = 0f;
    }

    private void ReleaseTracking()
    {
        _tracking = false;
        _externalJump = false;
        _velYaw = 0f;
        _velPitch = 0f;
        _panBlend = 0f;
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

    internal void LateTick()
    {
        if (_saveAt >= 0f && Time.unscaledTime >= _saveAt) Flush();
        if (!_app.Ready || !Active)
        {
            if (_tracking) ReleaseTracking();
            return;
        }

        // Never fight menus, map, pause, native UI, chat or unlocked cursor.
        bool blocked = _app.MenuOpen || _app.Map.Busy || _app.Map.NativeMapOpen ||
            NativeUiPriority.HasNativeFocus || (_app.Coop?.UiOpen ?? false) || (_app.Coop?.ChatOpen ?? false) ||
            Time.timeScale <= 0f || Cursor.lockState != CursorLockMode.Locked;
        if (blocked)
        {
            if (_tracking) ReleaseTracking();
            return;
        }

        var camCtrl = _app.Player?.Controller?._cameraController;
        if (camCtrl == null || camCtrl.WasCollected)
        {
            if (_tracking) ReleaseTracking();
            return;
        }

        Vector3 curr = camCtrl.Rotation.eulerAngles;
        float currYaw = CreatorV010Policy.NormalizeYaw(curr.y);
        float currPitch = CreatorV010Policy.ClampPitch(curr.x);

        if (!_tracking || _externalJump)
        {
            _tracking = true;
            _externalJump = false;
            _targetYaw = _curYaw = _lastAppliedYaw = currYaw;
            _targetPitch = _curPitch = _lastAppliedPitch = currPitch;
            _velYaw = 0f;
            _velPitch = 0f;
            return;
        }

        float rawDeltaYaw = CreatorV010Policy.DeltaAngle(_lastAppliedYaw, currYaw);
        float rawDeltaPitch = currPitch - _lastAppliedPitch;

        // Large discontinuous jump (teleport, sleep, respawn, pose apply): snap cleanly.
        if (Mathf.Abs(rawDeltaYaw) > 60f || Mathf.Abs(rawDeltaPitch) > 45f)
        {
            _targetYaw = _curYaw = _lastAppliedYaw = currYaw;
            _targetPitch = _curPitch = _lastAppliedPitch = currPitch;
            _velYaw = 0f;
            _velPitch = 0f;
            return;
        }

        float dt = Time.unscaledDeltaTime;
        if (!float.IsFinite(dt) || dt <= 0f) return;

        _targetYaw = CreatorV010Policy.NormalizeYaw(_targetYaw + rawDeltaYaw);
        _targetPitch = CreatorV010Policy.ClampPitch(_targetPitch + rawDeltaPitch);

        if (AutoPanActive)
        {
            _panBlend = Mathf.MoveTowards(_panBlend, 1f, dt / 0.35f);
            _targetYaw = CreatorV010Policy.NormalizeYaw(_targetYaw + AutoPanYaw * _panBlend * dt);
            _targetPitch = CreatorV010Policy.ClampPitch(_targetPitch + AutoPanPitch * _panBlend * dt);
        }
        else
        {
            _panBlend = 0f;
        }

        if (SmoothLook)
        {
            float tau = CreatorV010Policy.CameraTauSeconds(Smoothness);
            CreatorV010Policy.StepCriticallyDampedAngle(ref _curYaw, ref _velYaw, _targetYaw, tau, dt);
            CreatorV010Policy.StepCriticallyDampedScalar(ref _curPitch, ref _velPitch, _targetPitch, tau, dt);
            _curPitch = CreatorV010Policy.ClampPitch(_curPitch);
        }
        else
        {
            _curYaw = _targetYaw;
            _curPitch = _targetPitch;
            _velYaw = 0f;
            _velPitch = 0f;
        }

        camCtrl.SetRotation(Quaternion.Euler(_curPitch, _curYaw, 0f));
        Vector3 post = camCtrl.Rotation.eulerAngles;
        _lastAppliedYaw = CreatorV010Policy.NormalizeYaw(post.y);
        _lastAppliedPitch = CreatorV010Policy.ClampPitch(post.x);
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
        $"SmoothCamera: {SmoothLook} smoothness={Smoothness:F2} autoPan={AutoPanActive} yawRate={AutoPanYaw:F1} pitchRate={AutoPanPitch:F1}\n";

    internal void Reset()
    {
        AutoPanActive = false;
        ReleaseTracking();
        Flush();
        RefreshStatus();
    }

    internal void Shutdown()
    {
        AutoPanActive = false;
        ReleaseTracking();
        Flush();
    }
}
