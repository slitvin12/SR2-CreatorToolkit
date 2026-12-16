using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.Player;
using Il2CppMonomiPark.SlimeRancher.SceneManagement;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Persistent Camera & Player Pose Bookmarks.
// Saves exact Position + Yaw + Pitch + FOV + Flight state + SceneGroup per save in
// UserData\CreatorToolkit\camera-poses-<save>.json (atomic writes; never mutates .sav files).
internal sealed class CreatorPoseTools
{
    internal static CreatorPoseTools Instance { get; private set; }
    internal static void Init(ToolkitMod app) => Instance = new CreatorPoseTools(app);

    private readonly ToolkitMod _app;
    private CameraPoseStore _store = new();
    private IntPtr _session;
    private string _loadedSaveKey = "";
    private string _file = "";
    private bool _writable;

    // Pending post-teleport look/FOV application.
    private bool _pendingLook;
    private bool _waitingTransitStart;
    private float _pendingYaw, _pendingPitch, _pendingFov;
    private bool _pendingApplyFov, _pendingCustomFov;
    private float _pendingDeadline, _pendingSettleUntil;

    internal bool ApplyFovOnRestore { get; private set; } = true;
    internal IReadOnlyList<CameraPoseRecord> Poses => _store.Poses;
    internal string Status { get; private set; } = "Закладки камеры хранятся отдельно для каждого сейва";

    private CreatorPoseTools(ToolkitMod app) => _app = app;

    internal void SetApplyFov(bool apply) => ApplyFovOnRestore = apply;

    private static bool IsCoopSaveKey(string key) =>
        key.StartsWith("coop_", StringComparison.Ordinal) || key.StartsWith("lyc_", StringComparison.Ordinal);

    internal void EnsureLoaded()
    {
        if (!_app.Ready) return;
        string coopKey = _app.Coop?.Role == CoopRole.Client ? (_app.Coop.CoopSaveKey ?? "") : "";
        bool useCoop = coopKey.Length > 0 && WaypointStore.SaveKey(coopKey);
        if (_session != IntPtr.Zero && _session == _app.Session && (useCoop ? _loadedSaveKey == coopKey : !IsCoopSaveKey(_loadedSaveKey)))
            return;

        string saveName;
        if (useCoop) saveName = coopKey;
        else
        {
            var metadata = NativeSaveMetadata.Read(GameContext.Instance?.AutoSaveDirector);
            if (metadata == null || !metadata.HasValue || !WaypointStore.SaveKey(metadata.Value.GameName)) return;
            saveName = metadata.Value.GameName;
        }

        _session = _app.Session;
        _loadedSaveKey = saveName;
        _store = new CameraPoseStore { Save = saveName };
        _file = Path.Combine(_app.DataDirectory, "camera-poses-" + saveName + ".json");
        _writable = true;
        try
        {
            if (File.Exists(_file))
            {
                if (new FileInfo(_file).Length > CreatorV010Policy.MaxJsonBytes)
                    throw new InvalidDataException("Файл закладок камеры слишком велик.");
                _store = CameraPoseStore.Read(File.ReadAllText(_file), saveName);
            }
            Status = "Закладок камеры: " + _store.Poses.Count + " / " + CreatorV010Policy.MaxCameraPoses;
        }
        catch (Exception e)
        {
            _writable = false;
            Status = "Файл закладок камеры не принят: " + e.Message;
        }
    }

    private void Guard()
    {
        EnsureLoaded();
        if (!_writable || _session != _app.Session || !_app.Ready || _app.Map.Busy)
            throw new InvalidOperationException("Закладки камеры недоступны во время смены мира или ошибки файла.");
    }

    private void Commit()
    {
        Directory.CreateDirectory(_app.DataDirectory);
        string temp = _file + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, _store.Json());
            File.Move(temp, _file, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        Status = "Закладок камеры: " + _store.Poses.Count + " / " + CreatorV010Policy.MaxCameraPoses + " · сохранены";
    }

    private CameraPoseRecord CaptureSnapshot(string name, string id)
    {
        var controller = _app.Player?.Controller;
        var motor = controller?.Motor;
        var player = _app.Context?.Player?.GetComponentInChildren<TeleportablePlayer>(true);
        if (controller == null || motor == null || player?.SceneGroup == null)
            throw new InvalidOperationException("Игрок или камера ещё не готовы.");

        Vector3 pos = motor.TransientPosition;
        if (!ExplorerPolicy.Coordinates(pos.x, pos.y, pos.z))
            throw new InvalidOperationException("Невалидные координаты игрока.");

        Quaternion camRot = Quaternion.identity;
        var camCtrl = controller._cameraController;
        if (camCtrl != null && !camCtrl.WasCollected) camRot = camCtrl.Rotation;
        else if (Camera.main != null && !Camera.main.WasCollected) camRot = Camera.main.transform.rotation;

        Vector3 euler = camRot.eulerAngles;
        float yaw = CreatorV010Policy.NormalizeYaw(euler.y);
        float pitch = CreatorV010Policy.ClampPitch(euler.x);
        var cap = _app.Capture;
        bool customFov = cap != null && cap.CustomFov;
        float fov = CreatorV010Policy.ClampPoseFov(customFov ? cap.FovValue : (Camera.main != null && !Camera.main.WasCollected ? Camera.main.fieldOfView : CapturePolicy.DefaultFov));

        return new CameraPoseRecord
        {
            Id = id,
            Name = CreatorV010Policy.CleanName(name, "Кадр " + (_store.Poses.Count + 1)),
            Group = player.SceneGroup.name,
            X = pos.x,
            Y = pos.y,
            Z = pos.z,
            Yaw = yaw,
            Pitch = pitch,
            Fov = fov,
            CustomFov = customFov,
            Flying = _app.Player.Flight,
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
    }

    internal CameraPoseRecord SaveCurrent(string name)
    {
        Guard();
        if (_store.Poses.Count >= CreatorV010Policy.MaxCameraPoses)
            throw new InvalidOperationException("Лимит — " + CreatorV010Policy.MaxCameraPoses + " закладок камеры. Удалите лишнюю.");
        var record = CaptureSnapshot(name, Guid.NewGuid().ToString("N"));
        _store.Poses.Add(record);
        try { Commit(); } catch { _store.Poses.Remove(record); throw; }
        _app.Notify("Сохранена закладка камеры «" + record.Name + "».");
        return record;
    }

    internal void Overwrite(string id)
    {
        Guard();
        int idx = _store.Poses.FindIndex(p => p.Id == id);
        if (idx < 0) throw new InvalidOperationException("Закладка камеры не найдена.");
        var prev = _store.Poses[idx];
        var updated = CaptureSnapshot(prev.Name, prev.Id);
        _store.Poses[idx] = updated;
        try { Commit(); } catch { _store.Poses[idx] = prev; throw; }
        _app.Notify("Обновлён ракурс «" + updated.Name + "».");
    }

    internal void Delete(string id)
    {
        Guard();
        int idx = _store.Poses.FindIndex(p => p.Id == id);
        if (idx < 0) return;
        var prev = _store.Poses[idx];
        _store.Poses.RemoveAt(idx);
        try { Commit(); } catch { _store.Poses.Insert(idx, prev); throw; }
        _app.Notify("Удалена закладка «" + prev.Name + "».");
    }

    internal void ApplyPose(string id)
    {
        Guard();
        var pose = _store.Poses.Find(p => p.Id == id);
        if (pose == null) throw new InvalidOperationException("Закладка камеры не найдена.");
        var group = ResolveSceneGroup(pose.Group);
        if (group == null) throw new InvalidOperationException("Игровая зона «" + pose.Group + "» не найдена.");

        var player = _app.Context?.Player?.GetComponentInChildren<TeleportablePlayer>(true);
        var controller = _app.Player?.Controller;
        var motor = controller?.Motor;
        if (player?.SceneGroup == null || controller == null || motor == null)
            throw new InvalidOperationException("Игрок ещё не готов к переходу.");

        Vector3 target = new(pose.X, pose.Y, pose.Z);
        bool sameGroup = string.Equals(player.SceneGroup.name, group.name, StringComparison.Ordinal);

        // If already in the same island and flying (or saved mid-air with flight allowed), move directly so mid-air B-roll angles stay exact.
        if (sameGroup && (pose.Flying || _app.Player.Flight))
        {
            if (pose.Flying && !_app.Player.Flight) _app.Player.SetFlight(true);
            _app.CloseMenu();
            motor.SetPosition(target, true);
            motor.BaseVelocity = Vector3.zero;
            controller.ResetVelocity(false);
            ArmPendingLook(pose, false);
            ApplyLookImmediate(pose.Yaw, pose.Pitch);
            ApplyFovIfWanted(pose.Fov, pose.CustomFov);
            _app.Notify("Применён ракурс «" + pose.Name + "».");
            return;
        }

        ArmPendingLook(pose, true);
        _app.Map.RequestTeleport(new MapTools.Point
        {
            Id = "camera-pose-" + pose.Id,
            Name = pose.Name,
            Group = group,
            GroupName = group.name,
            Position = target,
            ExactHeight = true,
            AllowNearbyLanding = true,
        });
        _app.Notify("Переход к ракурсу «" + pose.Name + "»…");
    }

    private void ArmPendingLook(CameraPoseRecord pose, bool viaTransit)
    {
        _pendingLook = true;
        _waitingTransitStart = viaTransit;
        _pendingYaw = pose.Yaw;
        _pendingPitch = pose.Pitch;
        _pendingFov = pose.Fov;
        _pendingCustomFov = pose.CustomFov;
        _pendingApplyFov = ApplyFovOnRestore;
        _pendingDeadline = Time.unscaledTime + (viaTransit ? 25f : 1f);
        _pendingSettleUntil = viaTransit ? 0f : Time.unscaledTime + 0.25f;
    }

    private void ApplyLookImmediate(float yaw, float pitch)
    {
        var camCtrl = _app.Player?.Controller?._cameraController;
        if (camCtrl != null && !camCtrl.WasCollected)
        {
            camCtrl.SetRotation(Quaternion.Euler(pitch, yaw, 0f));
            CreatorCameraRigTools.Instance?.NotifyExternalCameraJump();
        }
    }

    private void ApplyFovIfWanted(float fov, bool customFov)
    {
        if (!_pendingApplyFov || _app.Capture == null) return;
        if (customFov)
        {
            _app.Capture.SetFov(fov);
            _app.Capture.SetCustomFov(true);
        }
        else if (_app.Capture.CustomFov)
        {
            _app.Capture.SetFov(fov);
        }
    }

    private static SceneGroup ResolveSceneGroup(string groupName)
    {
        if (string.IsNullOrEmpty(groupName)) return null;
        var current = SystemContext.Instance?.SceneLoader?.CurrentSceneGroup;
        if (current != null && !current.WasCollected && string.Equals(current.name, groupName, StringComparison.Ordinal))
            return current;
        foreach (var group in Resources.FindObjectsOfTypeAll<SceneGroup>())
            if (group != null && !group.WasCollected && group.IsGameplay && string.Equals(group.name, groupName, StringComparison.Ordinal))
                return group;
        return null;
    }

    internal void Tick()
    {
        if (!_pendingLook) return;
        float now = Time.unscaledTime;
        if (!_app.Ready || now > _pendingDeadline) { _pendingLook = false; return; }
        if (_waitingTransitStart)
        {
            if (_app.Map.Busy) return;
            _waitingTransitStart = false;
            if (!_app.Map.LastTransitSucceeded) { _pendingLook = false; return; }
            ApplyFovIfWanted(_pendingFov, _pendingCustomFov);
            _pendingSettleUntil = now + 0.30f;
        }
        ApplyLookImmediate(_pendingYaw, _pendingPitch);
        if (now >= _pendingSettleUntil) _pendingLook = false;
    }

    internal void Reset()
    {
        _pendingLook = false;
        _waitingTransitStart = false;
        _session = IntPtr.Zero;
        _loadedSaveKey = "";
        _file = "";
        _writable = false;
        _store = new CameraPoseStore();
        Status = "Закладки камеры хранятся отдельно для каждого сейва";
    }
}
