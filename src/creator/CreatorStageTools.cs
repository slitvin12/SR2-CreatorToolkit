using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.Slime;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Creator Scene Staging & Radius Actor Director:
// 1) Radius Freeze / Unfreeze AI & Physics (pose local actors without freezing the whole island).
// 2) Turn Slimes Toward Camera (horizontal yaw posing for screenshots/thumbnails).
// 3) Calm Slimes in Radius (zero hunger/agitation/fear + clear Feral state).
// 4) Targeted Radius Cleanup (Tarrs, Loose Plorts, Loose Food, Loose Chickens; protects corrals/coops).
// 5) One-Click Filming Lighting & Time-Lock Presets (Golden Hour, Noon, Sunset, Starry Night).
internal sealed class CreatorStageTools
{
    internal static CreatorStageTools Instance { get; private set; }
    internal static void Init(ToolkitMod app) => Instance = new CreatorStageTools(app);

    private sealed class FrozenActor
    {
        internal Rigidbody Body;
        internal RigidbodyConstraints Constraints;
        internal Vector3 Velocity, AngularVelocity;
        internal readonly List<Behaviour> Disabled = new();
    }

    private readonly ToolkitMod _app;
    private readonly Dictionary<IntPtr, FrozenActor> _frozen = new();
    private readonly List<IntPtr> _retired = new();
    private readonly HashSet<IntPtr> _protectedActors = new();
    private Il2CppSystem.Collections.Generic.List<IdentifiableType> _trackedTypes;
    private Il2CppSystem.Collections.Generic.List<Identifiable> _trackedMembers;
    private float _nextPrune;

    internal float Radius { get; private set; } = 30f;
    internal bool ClearWeatherOnLighting { get; private set; } = true;
    internal int FrozenCount => _frozen.Count;
    internal string Status { get; private set; } = "Режиссёр сцены готов";

    private CreatorStageTools(ToolkitMod app) => _app = app;

    internal void SetRadius(float radius) => Radius = CreatorV010Policy.ClampStageRadius(radius);
    internal void SetClearWeatherOnLighting(bool clear) => ClearWeatherOnLighting = clear;

    private Vector3 PlayerPosition()
    {
        var motor = _app.Player?.Controller?.Motor;
        if (motor == null) throw new InvalidOperationException("Позиция игрока ещё не готова.");
        return motor.TransientPosition;
    }

    // ── 1. Radius Freeze / Unfreeze ───────────────────────────────────────────────────────
    internal int FreezeInRadius()
    {
        if (!_app.Ready || _app.Map.Busy) throw new InvalidOperationException("Дождитесь загрузки мира.");
        var origin = PlayerPosition();
        var index = _app.Context?.GameModel?.identifiablesByIdent;
        if (index == null) throw new InvalidOperationException("Нативный индекс акторов ещё не готов.");
        PruneRetired();

        int added = 0, examined = 0;
        var seenTypes = new HashSet<IntPtr>();
        foreach (var entry in _app.Actors.Catalog)
        {
            if (examined >= CreatorV010Policy.MaxStageActorsPerSweep) break;
            if (entry == null || entry.IsPrototype || entry.IsRadiant || entry.Type == null) continue;
            bool isSlime = entry.Type.TryCast<SlimeDefinition>() != null;
            bool isAnimal = entry.Type.IsAnimal;
            if (!isSlime && !isAnimal) continue;
            if (!seenTypes.Add(entry.Type.Pointer)) continue;
            if (!index.TryGetValue(entry.Type, out var models) || models == null) continue;

            for (int i = 0; i < models.Count && examined < CreatorV010Policy.MaxStageActorsPerSweep; i++)
            {
                var go = models[i]?.GetGameObject();
                if (go == null || go.WasCollected || !go.activeInHierarchy || !go.scene.IsValid() || !go.scene.isLoaded) continue;
                if (!ExplorerPolicy.Within((go.transform.position - origin).sqrMagnitude, Radius)) continue;
                examined++;
                var vac = go.GetComponent<Vacuumable>();
                if (vac != null && vac.IsHeld()) continue;
                var body = go.GetComponent<Rigidbody>() ?? go.GetComponentInParent<Rigidbody>();
                if (body == null || body.WasCollected || _frozen.ContainsKey(body.Pointer)) continue;

                var snap = new FrozenActor
                {
                    Body = body,
                    Constraints = body.constraints,
                    Velocity = body.isKinematic ? Vector3.zero : body.velocity,
                    AngularVelocity = body.isKinematic ? Vector3.zero : body.angularVelocity,
                };
                _frozen[body.Pointer] = snap;
                foreach (var plexer in body.GetComponentsInChildren<SubbehaviourPlexer>(true))
                    if (plexer != null && !plexer.WasCollected && plexer.enabled) { snap.Disabled.Add(plexer); plexer.enabled = false; }
                foreach (var ai in body.GetComponentsInChildren<Subbehaviour>(true))
                    if (ai != null && !ai.WasCollected && ai.enabled) { snap.Disabled.Add(ai); ai.enabled = false; }
                foreach (var eater in body.GetComponentsInChildren<SlimeEat>(true))
                    if (eater != null && !eater.WasCollected && eater.enabled) { snap.Disabled.Add(eater); eater.enabled = false; }
                if (!body.isKinematic)
                {
                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                body.constraints = RigidbodyConstraints.FreezeAll;
                if (!body.isKinematic) body.Sleep();
                added++;
            }
        }
        Status = added > 0
            ? "Заморожено рядом (" + ((int)Radius) + " м): +" + added + " · всего " + _frozen.Count
            : "В радиусе " + ((int)Radius) + " м новых активных акторов нет (уже заморожено: " + _frozen.Count + ")";
        _app.Notify(Status);
        return added;
    }

    internal int UnfreezeAll(bool notify = true)
    {
        int count = _frozen.Count;
        foreach (var snap in _frozen.Values) RestoreOne(snap);
        _frozen.Clear();
        _retired.Clear();
        if (notify)
        {
            Status = count > 0 ? "Разморожено акторов сцены: " + count : "Замороженных акторов сцены нет";
            _app.Notify(Status);
        }
        return count;
    }

    internal void ToggleRadiusFreeze()
    {
        if (_frozen.Count > 0) UnfreezeAll(true);
        else FreezeInRadius();
    }

    private void PruneRetired()
    {
        if (_frozen.Count == 0) return;
        _retired.Clear();
        foreach (var pair in _frozen)
        {
            var body = pair.Value.Body;
            if (body == null || body.WasCollected || !body.gameObject.scene.IsValid() ||
                !body.gameObject.scene.isLoaded || !body.gameObject.activeInHierarchy)
            {
                RestoreOne(pair.Value);
                _retired.Add(pair.Key);
            }
        }
        for (int i = 0; i < _retired.Count; i++) _frozen.Remove(_retired[i]);
        _retired.Clear();
    }

    private void RestoreOne(FrozenActor snap)
    {
        try
        {
            if (snap.Body != null && !snap.Body.WasCollected)
            {
                snap.Body.constraints = snap.Constraints;
                if (!snap.Body.isKinematic)
                {
                    snap.Body.velocity = snap.Velocity;
                    snap.Body.angularVelocity = snap.AngularVelocity;
                    snap.Body.WakeUp();
                }
            }
        }
        catch (Exception e) { _app.Fail("stage restore actor", e); }
        for (int i = 0; i < snap.Disabled.Count; i++)
        {
            var b = snap.Disabled[i];
            try { if (b != null && !b.WasCollected) b.enabled = true; } catch { }
        }
        snap.Disabled.Clear();
        snap.Body = null;
    }

    // ── 2. Face Camera (Pose Slimes) ──────────────────────────────────────────────────────
    internal int FaceCameraInRadius()
    {
        if (!_app.Ready || _app.Map.Busy) throw new InvalidOperationException("Дождитесь загрузки мира.");
        var origin = PlayerPosition();
        var cam = Camera.main;
        Vector3 lookTarget = cam != null && !cam.WasCollected ? cam.transform.position : origin + Vector3.up * 1.6f;
        var index = _app.Context?.GameModel?.identifiablesByIdent;
        if (index == null) throw new InvalidOperationException("Нативный индекс акторов ещё не готов.");

        int posed = 0;
        var seenTypes = new HashSet<IntPtr>();
        foreach (var entry in _app.Actors.Catalog)
        {
            if (posed >= CreatorV010Policy.MaxStageActorsPerSweep) break;
            if (entry == null || entry.IsPrototype || entry.IsRadiant || entry.Type == null) continue;
            if (entry.Type.TryCast<SlimeDefinition>() == null) continue;
            if (!seenTypes.Add(entry.Type.Pointer)) continue;
            if (!index.TryGetValue(entry.Type, out var models) || models == null) continue;
            for (int i = 0; i < models.Count && posed < CreatorV010Policy.MaxStageActorsPerSweep; i++)
            {
                var go = models[i]?.GetGameObject();
                if (go == null || go.WasCollected || !go.activeInHierarchy || !go.scene.IsValid() || !go.scene.isLoaded) continue;
                if (!ExplorerPolicy.Within((go.transform.position - origin).sqrMagnitude, Radius)) continue;
                Vector3 flat = lookTarget - go.transform.position;
                flat.y = 0f;
                if (flat.sqrMagnitude < 0.01f) continue;
                Quaternion rot = Quaternion.LookRotation(flat.normalized, Vector3.up);
                var body = go.GetComponent<Rigidbody>();
                if (body != null && !body.WasCollected)
                {
                    bool frozen = _frozen.ContainsKey(body.Pointer);
                    if (frozen) body.constraints = RigidbodyConstraints.FreezePosition;
                    body.rotation = rot;
                    go.transform.rotation = rot;
                    if (!body.isKinematic) body.angularVelocity = Vector3.zero;
                    if (frozen)
                    {
                        body.constraints = RigidbodyConstraints.FreezeAll;
                        if (!body.isKinematic) body.Sleep();
                    }
                }
                else go.transform.rotation = rot;
                posed++;
            }
        }
        Status = posed > 0
            ? "Повёрнуто к камере слаймов: " + posed + " (" + ((int)Radius) + " м)"
            : "В радиусе " + ((int)Radius) + " м слаймов для позирования не найдено";
        _app.Notify(Status);
        return posed;
    }

    // ── 3. Calm Slimes in Radius ──────────────────────────────────────────────────────────
    internal int CalmSlimesInRadius()
    {
        if (!_app.Ready || _app.Map.Busy) throw new InvalidOperationException("Дождитесь загрузки мира.");
        var origin = PlayerPosition();
        var index = _app.Context?.GameModel?.identifiablesByIdent;
        if (index == null) throw new InvalidOperationException("Нативный индекс слаймов ещё не готов.");

        int calmed = 0, deferaled = 0;
        var seenTypes = new HashSet<IntPtr>();
        foreach (var entry in _app.Actors.Catalog)
        {
            if (calmed >= CreatorV010Policy.MaxStageActorsPerSweep) break;
            if (entry == null || entry.IsPrototype || entry.IsRadiant || entry.Type == null) continue;
            if (entry.Type.TryCast<SlimeDefinition>() == null) continue;
            if (!seenTypes.Add(entry.Type.Pointer)) continue;
            if (!index.TryGetValue(entry.Type, out var models) || models == null) continue;
            for (int i = 0; i < models.Count && calmed < CreatorV010Policy.MaxStageActorsPerSweep; i++)
            {
                var go = models[i]?.GetGameObject();
                if (go == null || go.WasCollected || !go.activeInHierarchy || !go.scene.IsValid() || !go.scene.isLoaded) continue;
                if (!ExplorerPolicy.Within((go.transform.position - origin).sqrMagnitude, Radius)) continue;
                bool touched = false;
                var emotions = go.GetComponent<SlimeEmotions>();
                if (emotions != null && !emotions.WasCollected)
                {
                    emotions.Set(SlimeEmotions.Emotion.HUNGER, 0f);
                    emotions.Set(SlimeEmotions.Emotion.AGITATION, 0f);
                    emotions.Set(SlimeEmotions.Emotion.FEAR, 0f);
                    touched = true;
                }
                var feral = go.GetComponent<SlimeFeral>();
                if (feral != null && !feral.WasCollected && feral.IsFeral())
                {
                    feral.ClearFeral(true);
                    deferaled++;
                    touched = true;
                }
                if (touched) calmed++;
            }
        }
        Status = calmed > 0
            ? "Успокоено слаймов: " + calmed + (deferaled > 0 ? " (снята дикость: " + deferaled + ")" : "")
            : "В радиусе " + ((int)Radius) + " м слаймов не найдено";
        _app.Notify(Status);
        return calmed;
    }

    // ── 4. Targeted Radius Cleanup ────────────────────────────────────────────────────────
    internal int CleanupInRadius(StageCleanupKind kind)
    {
        if (!_app.Ready || _app.Map.Busy || _app.Audit.MainAutosaveHeld)
            throw new InvalidOperationException("Дождитесь загрузки мира.");
        if (_app.Coop?.InSession == true)
            throw new InvalidOperationException("Кооп: точечная очистка акторов не синхронизируется и доступна только в одиночной игре.");

        var origin = PlayerPosition();
        var index = _app.Context?.GameModel?.identifiablesByIdent;
        if (index == null) throw new InvalidOperationException("Нативный индекс предметов ещё не готов.");

        // Protect actors inside corrals and coops for everything except emergency Tarr cleanup.
        _protectedActors.Clear();
        if (kind != StageCleanupKind.Tarrs)
        {
            CollectPlotMembers(LandPlot.Id.CORRAL, _protectedActors);
            CollectPlotMembers(LandPlot.Id.COOP, _protectedActors);
        }

        int removed = 0;
        var seenTypes = new HashSet<IntPtr>();
        var toDestroy = new List<GameObject>();
        foreach (var entry in _app.Actors.Catalog)
        {
            if (toDestroy.Count >= CreatorV010Policy.MaxStageActorsPerSweep) break;
            if (entry == null || entry.IsPrototype || entry.IsRadiant || entry.Type == null) continue;
            if (!MatchesCleanupKind(entry, kind)) continue;
            if (!seenTypes.Add(entry.Type.Pointer)) continue;
            if (!index.TryGetValue(entry.Type, out var models) || models == null) continue;

            for (int i = 0; i < models.Count && toDestroy.Count < CreatorV010Policy.MaxStageActorsPerSweep; i++)
            {
                var go = models[i]?.GetGameObject();
                if (go == null || go.WasCollected || !go.activeInHierarchy || !go.scene.IsValid() || !go.scene.isLoaded) continue;
                if (_protectedActors.Contains(go.Pointer)) continue;
                if (!ExplorerPolicy.Within((go.transform.position - origin).sqrMagnitude, Radius)) continue;
                var vac = go.GetComponent<Vacuumable>();
                if (vac != null && (vac.IsHeld() || vac.IsCaptive())) continue;
                if (kind == StageCleanupKind.LooseFood)
                {
                    var cycle = go.GetComponent<ResourceCycle>();
                    if (cycle != null && !cycle.WasCollected)
                    {
                        var st = cycle.GetState();
                        if (st == ResourceCycle.State.UNRIPE || st == ResourceCycle.State.RIPE) continue;
                    }
                }
                toDestroy.Add(go);
            }
        }
        _protectedActors.Clear();

        for (int i = 0; i < toDestroy.Count; i++)
        {
            var go = toDestroy[i];
            if (go == null || go.WasCollected) continue;
            try
            {
                Destroyer.DestroyActor(go, "CreatorToolkit stage cleanup " + kind);
                removed++;
            }
            catch (Exception e) { _app.Fail("stage cleanup", e); }
        }
        PruneRetired();

        string label = kind switch
        {
            StageCleanupKind.Tarrs => "Варров",
            StageCleanupKind.LoosePlorts => "свободных плортов",
            StageCleanupKind.LooseFood => "свободной еды",
            _ => "диких куриц",
        };
        Status = removed > 0
            ? "Удалено " + label + " (" + ((int)Radius) + " м): " + removed
            : "В радиусе " + ((int)Radius) + " м подходящих целей (" + label + ") не найдено";
        _app.Notify(Status);
        return removed;
    }

    private static bool MatchesCleanupKind(ActorTools.Entry entry, StageCleanupKind kind)
    {
        return kind switch
        {
            StageCleanupKind.Tarrs => CreatorV010Policy.IsTarrReference(entry.Reference) || CreatorV010Policy.IsTarrReference(entry.Type.name),
            StageCleanupKind.LoosePlorts => entry.Type.IsPlort,
            StageCleanupKind.LooseFood => entry.Category == "Еда" && CreatorV010Policy.ClassifyChicken(entry.Reference) == ChickenKind.None,
            StageCleanupKind.LooseChickens => CreatorV010Policy.ClassifyChicken(entry.Reference) != ChickenKind.None,
            _ => false,
        };
    }

    private void CollectPlotMembers(LandPlot.Id plotType, HashSet<IntPtr> into)
    {
        var plots = _app.Context?.GameModel?.landPlots;
        if (plots == null) return;
        _trackedTypes ??= new Il2CppSystem.Collections.Generic.List<IdentifiableType>();
        _trackedMembers ??= new Il2CppSystem.Collections.Generic.List<Identifiable>();
        foreach (var pair in plots)
        {
            var model = pair.Value;
            if (model == null || model.typeId != plotType) continue;
            var root = model.gameObj;
            if (root == null || root.WasCollected || !root.activeInHierarchy) continue;
            var plot = root.GetComponentInChildren<LandPlot>(true);
            var trackers = plot != null && !plot.WasCollected ? plot._trackers : null;
            if (trackers == null) continue;
            for (int t = 0; t < trackers.Length; t++)
            {
                var tracker = trackers[t];
                if (tracker == null || tracker.WasCollected) continue;
                _trackedTypes.Clear();
                tracker.GetTrackedIdentifiableTypes(_trackedTypes);
                for (int k = 0; k < _trackedTypes.Count; k++)
                {
                    var type = _trackedTypes[k];
                    if (type == null) continue;
                    _trackedMembers.Clear();
                    tracker.GetTrackedItemsOfType(type, _trackedMembers);
                    for (int m = 0; m < _trackedMembers.Count; m++)
                    {
                        var ident = _trackedMembers[m];
                        if (ident == null || ident.WasCollected) continue;
                        var go = ident.gameObject;
                        if (go != null && !go.WasCollected) into.Add(go.Pointer);
                    }
                }
            }
        }
    }

    // ── 5. Lighting & Time-Lock Filming Presets ───────────────────────────────────────────
    internal void ApplyLightingPreset(int index)
    {
        if (!_app.Ready || _app.Map.Busy) throw new InvalidOperationException("Дождитесь загрузки мира.");
        if (index < 0 || index >= CreatorV010Policy.LightingPresets.Length) return;
        var preset = CreatorV010Policy.LightingPresets[index];
        _app.World.SetHour(preset.Hour);
        _app.World.SetFreezeTime(true);
        if (ClearWeatherOnLighting && _app.World.WeatherZone != null)
        {
            try { _app.World.ClearWeather(); } catch { }
        }
        Status = "Свет: " + preset.Title + " · время зафиксировано";
        _app.Notify(Status);
    }

    internal void UnlockTime()
    {
        if (!_app.Ready) return;
        _app.World.SetFreezeTime(false);
        Status = "Ход времени восстановлен";
    }

    internal void Tick()
    {
        if (_frozen.Count == 0) return;
        if (Time.unscaledTime >= _nextPrune)
        {
            _nextPrune = Time.unscaledTime + 1.5f;
            PruneRetired();
        }
    }

    internal void Reset()
    {
        UnfreezeAll(false);
        _protectedActors.Clear();
        _nextPrune = 0f;
        Status = "Режиссёр сцены готов";
    }
}
