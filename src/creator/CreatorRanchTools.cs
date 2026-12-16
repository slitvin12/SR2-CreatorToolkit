using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher;
using Il2CppMonomiPark.SlimeRancher.Player;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Smart Ranch & Plort Logistics:
// 1) Radius loose-plort collector (Refinery / Plort Market / Ranch Silos) with strict conservation.
// 2) Smart Coop Population Cap (optimal hen/roostro ratio, elder trimming, optional auto-mode).
// 3) Instant Garden Ripen helper for loaded ranch gardens.
// Accessed via static Instance so SlimeFPS / SlimeMap compile cleanly without ToolkitMod field changes.
internal sealed class CreatorRanchTools
{
    internal static CreatorRanchTools Instance { get; private set; }
    internal static void Init(ToolkitMod app) => Instance = new CreatorRanchTools(app);

    private readonly ToolkitMod _app;
    private readonly HashSet<IntPtr> _protectedActors = new();
    private readonly List<GameObject> _batchScratch = new();
    private readonly List<GameObject> _elders = new();
    private readonly List<GameObject> _hens = new();
    private readonly List<GameObject> _roostros = new();
    private readonly List<GameObject> _chicks = new();
    private readonly List<SiloStorage> _silos = new();
    private Il2CppSystem.Collections.Generic.List<IdentifiableType> _trackedTypes;
    private Il2CppSystem.Collections.Generic.List<Identifiable> _trackedMembers;

    private IntPtr _session;
    private float _nextAutoCoop;

    internal float PlortRadius { get; private set; } = 50f;
    internal RanchPlortTarget PlortTarget { get; private set; } = RanchPlortTarget.Refinery;
    internal bool SkipCorralPlorts { get; private set; } = true;

    internal int MaxHensPerCoop { get; private set; } = 8;
    internal int MaxRoostrosPerCoop { get; private set; } = 2;
    internal bool TrimElders { get; private set; } = true;
    internal bool AutoCoopCap { get; private set; }

    internal int TotalPlortsCollected { get; private set; }
    internal int TotalCoopTrimmed { get; private set; }
    internal int TotalGardensRipened { get; private set; }

    internal string PlortStatus { get; private set; } = "Сбор плортов готов";
    internal string CoopStatus { get; private set; } = "Контроль курятников выключен";
    internal string GardenStatus { get; private set; } = "Сады готовы к созреванию";

    private CreatorRanchTools(ToolkitMod app) => _app = app;

    internal void SetPlortRadius(float radius) => PlortRadius = CreatorV010Policy.ClampRanchRadius(radius);
    internal void SetPlortTarget(RanchPlortTarget target) => PlortTarget = target;
    internal void SetSkipCorralPlorts(bool skip) => SkipCorralPlorts = skip;
    internal void SetMaxHensPerCoop(int cap) => MaxHensPerCoop = CreatorV010Policy.ClampHenCap(cap);
    internal void SetMaxRoostrosPerCoop(int cap) => MaxRoostrosPerCoop = CreatorV010Policy.ClampRoostroCap(cap);
    internal void SetTrimElders(bool trim) => TrimElders = trim;

    private void RequireReady()
    {
        if (!_app.Ready || _app.Map.Busy || _app.Audit.MainAutosaveHeld)
            throw new InvalidOperationException("Дождитесь загрузки мира и завершения перехода.");
    }

    private Vector3 PlayerPosition()
    {
        var motor = _app.Player?.Controller?.Motor;
        if (motor == null) throw new InvalidOperationException("Позиция игрока ещё не готова.");
        return motor.TransientPosition;
    }

    private void CollectPlotActors(LandPlot.Id plotType, HashSet<IntPtr> into)
    {
        into.Clear();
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

    // ── 1. Radius Loose-Plort Collector ───────────────────────────────────────────────────
    internal int CollectLoosePlorts()
    {
        RequireReady();
        if (_app.Coop?.Role == CoopRole.Client)
            throw new InvalidOperationException("Кооп: сбор плортов доступен только хосту или в одиночной игре.");
        var origin = PlayerPosition();
        var index = _app.Context?.GameModel?.identifiablesByIdent;
        if (index == null) throw new InvalidOperationException("Нативный индекс предметов ещё не готов.");

        if (SkipCorralPlorts) CollectPlotActors(LandPlot.Id.CORRAL, _protectedActors);
        else _protectedActors.Clear();

        var byType = new Dictionary<IntPtr, (IdentifiableType Type, List<GameObject> Objects)>();
        int found = 0;
        var seenTypes = new HashSet<IntPtr>();
        foreach (var entry in _app.Actors.Catalog)
        {
            if (found >= CreatorV010Policy.MaxPlortsPerSweep) break;
            if (entry == null || entry.IsPrototype || entry.IsRadiant || entry.Type == null || !entry.Type.IsPlort) continue;
            if (!seenTypes.Add(entry.Type.Pointer)) continue;
            if (!index.TryGetValue(entry.Type, out var models) || models == null) continue;
            for (int i = 0; i < models.Count && found < CreatorV010Policy.MaxPlortsPerSweep; i++)
            {
                var go = models[i]?.GetGameObject();
                if (go == null || go.WasCollected || !go.activeInHierarchy) continue;
                if (!go.scene.IsValid() || !go.scene.isLoaded) continue;
                if (_protectedActors.Contains(go.Pointer)) continue;
                if (!ExplorerPolicy.Within((go.transform.position - origin).sqrMagnitude, PlortRadius)) continue;
                var vac = go.GetComponent<Vacuumable>();
                if (vac != null && (vac.IsHeld() || vac.IsCaptive())) continue;
                if (!byType.TryGetValue(entry.Type.Pointer, out var bucket))
                {
                    bucket = (entry.Type, new List<GameObject>());
                    byType[entry.Type.Pointer] = bucket;
                }
                bucket.Objects.Add(go);
                found++;
            }
        }
        _protectedActors.Clear();

        if (found == 0)
        {
            PlortStatus = "Подходящих свободных плортов в радиусе " + ((int)PlortRadius) + " м не найдено";
            _app.Notify(PlortStatus);
            return 0;
        }

        int collected = PlortTarget switch
        {
            RanchPlortTarget.Refinery => DepositToRefinery(byType, found),
            RanchPlortTarget.Market => SellToMarket(byType, found),
            _ => PushToSilos(byType, found, origin),
        };
        TotalPlortsCollected += collected;
        return collected;
    }

    private int DepositToRefinery(Dictionary<IntPtr, (IdentifiableType Type, List<GameObject> Objects)> byType, int found)
    {
        var director = _app.Context?.GadgetDirector;
        if (director == null || director.WasCollected || director.RefineryTypeGroup == null)
            throw new InvalidOperationException("Нативное хранилище Преобразователя недоступно.");
        int moved = 0, skipped = 0;
        using (InfiniteBuildHooks.RealCounts())
        {
            foreach (var bucket in byType.Values)
            {
                var type = bucket.Type;
                if (!director.RefineryTypeGroup.IsMember(type)) { skipped += bucket.Objects.Count; continue; }
                int space = director.GetRefinerySpaceAvailable(type);
                int take = Math.Min(bucket.Objects.Count, Math.Max(0, space));
                if (take <= 0) { skipped += bucket.Objects.Count; continue; }
                int before = director.GetItemCount(type);
                director.AddItem(type, take, false);
                int after = director.GetItemCount(type);
                int accepted = Math.Clamp(after - before, 0, take);
                for (int i = 0; i < accepted; i++)
                {
                    var go = bucket.Objects[i];
                    if (go != null && !go.WasCollected)
                        Destroyer.DestroyActor(go, "CreatorToolkit ranch plort refinery");
                }
                moved += accepted;
                skipped += bucket.Objects.Count - accepted;
            }
        }
        PlortStatus = moved > 0
            ? "Преобразователь: передано плортов " + moved + (skipped > 0 ? " · пропущено " + skipped : "")
            : "Преобразователь полон или плорты не подходят (найдено " + found + ")";
        _app.Notify(PlortStatus);
        return moved;
    }

    private int SellToMarket(Dictionary<IntPtr, (IdentifiableType Type, List<GameObject> Objects)> byType, int found)
    {
        var econ = _app.Context?.PlortEconomyDirector;
        if (econ == null || econ.WasCollected)
            throw new InvalidOperationException("Плорт-маркет недоступен в текущей сцене.");
        if (econ.IsMarketShutdown())
        {
            PlortStatus = "Плорт-маркет временно закрыт — плорты не тронуты";
            _app.Notify(PlortStatus);
            return 0;
        }
        int beforeMoney = _app.Actors.Currency();
        int sold = 0, skipped = 0;
        foreach (var bucket in byType.Values)
        {
            var type = bucket.Type;
            int price = 0, delta = 0;
            bool priced = false;
            try { priced = econ.TryGetMarketValues(type, out price, out delta) && price > 0; } catch { priced = false; }
            if (!priced) { skipped += bucket.Objects.Count; continue; }

            _batchScratch.Clear();
            foreach (var go in bucket.Objects)
                if (go != null && !go.WasCollected && go.activeInHierarchy) _batchScratch.Add(go);
            if (_batchScratch.Count == 0) continue;

            bool ok = econ.TrySell(type, _batchScratch.Count, false, false, null);
            if (!ok) { skipped += _batchScratch.Count; continue; }
            for (int i = 0; i < _batchScratch.Count; i++)
            {
                var go = _batchScratch[i];
                if (go != null && !go.WasCollected)
                    Destroyer.DestroyActor(go, "CreatorToolkit ranch plort market");
            }
            sold += _batchScratch.Count;
        }
        _batchScratch.Clear();
        int earned = Math.Max(0, _app.Actors.Currency() - beforeMoney);
        PlortStatus = sold > 0
            ? "Плорт-маркет: продано " + sold + " · +" + earned.ToString("N0") + " нью-баксов" + (skipped > 0 ? " · пропущено " + skipped : "")
            : "На рынке не удалось продать найденные плорты (" + found + ")";
        _app.Notify(PlortStatus);
        return sold;
    }

    private int PushToSilos(Dictionary<IntPtr, (IdentifiableType Type, List<GameObject> Objects)> byType, int found, Vector3 origin)
    {
        _silos.Clear();
        var plots = _app.Context?.GameModel?.landPlots;
        if (plots != null)
        {
            foreach (var pair in plots)
            {
                var model = pair.Value;
                if (model == null || model.typeId != LandPlot.Id.SILO) continue;
                var root = model.gameObj;
                if (root == null || root.WasCollected || !root.activeInHierarchy) continue;
                var storages = root.GetComponentsInChildren<SiloStorage>(true);
                if (storages == null) continue;
                for (int i = 0; i < storages.Length; i++)
                {
                    var s = storages[i];
                    if (s != null && !s.WasCollected && s.isActiveAndEnabled && s.IsActive()) _silos.Add(s);
                }
            }
        }
        if (_silos.Count == 0)
        {
            PlortStatus = "Активные силосы ранчо не найдены — плорты не тронуты";
            _app.Notify(PlortStatus);
            return 0;
        }
        _silos.Sort((a, b) => (a.transform.position - origin).sqrMagnitude.CompareTo((b.transform.position - origin).sqrMagnitude));

        int stored = 0, skipped = 0;
        foreach (var bucket in byType.Values)
        {
            var type = bucket.Type;
            for (int i = 0; i < bucket.Objects.Count; i++)
            {
                var go = bucket.Objects[i];
                if (go == null || go.WasCollected || !go.activeInHierarchy) continue;
                if (TryStoreOneInSilos(type))
                {
                    Destroyer.DestroyActor(go, "CreatorToolkit ranch plort silo");
                    stored++;
                }
                else skipped++;
            }
        }
        _silos.Clear();
        PlortStatus = stored > 0
            ? "Силосы: сложено плортов " + stored + (skipped > 0 ? " · нет места для " + skipped : "")
            : "В силосах нет подходящих свободных слотов (найдено " + found + ")";
        _app.Notify(PlortStatus);
        return stored;
    }

    private bool TryStoreOneInSilos(IdentifiableType type)
    {
        // Pass 1: stack onto an existing matching slot with space.
        // Pass 2: place into an empty unlocked compatible slot.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int s = 0; s < _silos.Count; s++)
            {
                var silo = _silos[s];
                if (silo == null || silo.WasCollected || !silo.IsActive()) continue;
                var ammo = silo.GetRelevantAmmo();
                var slots = ammo?.Slots;
                if (slots == null) continue;
                for (int idx = 0; idx < slots.Length; idx++)
                {
                    var slot = slots[idx];
                    if (slot == null || !slot.IsUnlocked || slot.Definition == null) continue;
                    int before = silo.GetSlotCount(idx);
                    int max = silo.GetSlotMaxCount(idx);
                    if (max <= 0 || before >= max) continue;
                    if (pass == 0)
                    {
                        if (before <= 0 || slot.Id == null || slot.Id.Pointer != type.Pointer) continue;
                    }
                    else
                    {
                        if (before > 0 || !slot.Definition.IsAllowed(type)) continue;
                    }
                    if (silo.MaybeAddAsResource(type, idx, 1, false) && silo.GetSlotCount(idx) == before + 1)
                        return true;
                }
            }
        }
        return false;
    }

    // ── 2. Smart Coop Population Cap ──────────────────────────────────────────────────────
    internal void RequestAutoCoop(bool enable)
    {
        if (!enable) { SetAutoCoop(false); return; }
        _app.Confirm("Включить авто-контроль курятников?",
            "Каждые 5 секунд прогруженные курятники ранчо будут автоматически прореживаться до заданных лимитов (" +
            MaxHensPerCoop + " кур / " + MaxRoostrosPerCoop + " петухов" +
            (TrimElders ? ", старые удаляются" : "") + "). Лишние птицы удаляются без возврата. При смене мира функция выключается.",
            () => SetAutoCoop(true));
    }

    internal void SetAutoCoop(bool enabled)
    {
        if (enabled) RequireReady();
        AutoCoopCap = enabled;
        _session = enabled ? _app.Session : IntPtr.Zero;
        _nextAutoCoop = 0f;
        CoopStatus = enabled ? "Авто-контроль курятников: ВКЛ" : "Контроль курятников выключен";
        if (enabled) _app.Notify("Авто-контроль курятников включён.");
    }

    internal int ThinCoopsNow(bool notify = true)
    {
        RequireReady();
        if (_app.Coop?.Role == CoopRole.Client)
            throw new InvalidOperationException("Кооп: контроль курятников доступен только хосту или в одиночной игре.");
        var plots = _app.Context?.GameModel?.landPlots;
        if (plots == null) return 0;

        _trackedTypes ??= new Il2CppSystem.Collections.Generic.List<IdentifiableType>();
        _trackedMembers ??= new Il2CppSystem.Collections.Generic.List<Identifiable>();
        int coops = 0, removed = 0;

        foreach (var pair in plots)
        {
            var model = pair.Value;
            if (model == null || model.typeId != LandPlot.Id.COOP) continue;
            var root = model.gameObj;
            if (root == null || root.WasCollected || !root.activeInHierarchy) continue;
            var plot = root.GetComponentInChildren<LandPlot>(true);
            var trackers = plot != null && !plot.WasCollected ? plot._trackers : null;
            if (trackers == null) continue;
            coops++;

            _elders.Clear(); _hens.Clear(); _roostros.Clear(); _chicks.Clear();
            var seen = new HashSet<IntPtr>();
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
                    var kind = CreatorV010Policy.ClassifyChicken(type.ReferenceId ?? type.name);
                    if (kind == ChickenKind.None) continue;
                    _trackedMembers.Clear();
                    tracker.GetTrackedItemsOfType(type, _trackedMembers);
                    for (int m = 0; m < _trackedMembers.Count; m++)
                    {
                        var ident = _trackedMembers[m];
                        if (ident == null || ident.WasCollected) continue;
                        var go = ident.gameObject;
                        if (go == null || go.WasCollected || !go.activeInHierarchy || !seen.Add(go.Pointer)) continue;
                        var vac = go.GetComponent<Vacuumable>();
                        if (vac != null && vac.IsHeld()) continue;
                        switch (kind)
                        {
                            case ChickenKind.Elder: _elders.Add(go); break;
                            case ChickenKind.Hen: _hens.Add(go); break;
                            case ChickenKind.Roostro: _roostros.Add(go); break;
                            case ChickenKind.Chick: _chicks.Add(go); break;
                        }
                    }
                }
            }

            CreatorV010Policy.ComputeCoopTrim(_elders.Count, _hens.Count, _roostros.Count, _chicks.Count,
                MaxHensPerCoop, MaxRoostrosPerCoop, TrimElders,
                out int rmElders, out int rmHens, out int rmRoostros, out int rmChicks);

            removed += DestroyTail(_elders, rmElders);
            removed += DestroyTail(_hens, rmHens);
            removed += DestroyTail(_roostros, rmRoostros);
            removed += DestroyTail(_chicks, rmChicks);
        }
        _elders.Clear(); _hens.Clear(); _roostros.Clear(); _chicks.Clear();

        TotalCoopTrimmed += removed;
        CoopStatus = coops == 0
            ? "Прогруженных курятников не найдено"
            : "Курятников: " + coops + " · убрано лишних птиц: " + removed + " (всего " + TotalCoopTrimmed + ")";
        if (notify) _app.Notify(CoopStatus);
        return removed;
    }

    private static int DestroyTail(List<GameObject> list, int count)
    {
        int removed = 0;
        for (int i = list.Count - 1; i >= 0 && removed < count; i--)
        {
            var go = list[i];
            if (go == null || go.WasCollected) continue;
            Destroyer.DestroyActor(go, "CreatorToolkit coop population cap");
            removed++;
        }
        return removed;
    }

    // ── 3. Instant Garden Ripen ───────────────────────────────────────────────────────────
    internal int RipenGardensNow()
    {
        RequireReady();
        if (_app.Coop?.Role == CoopRole.Client)
            throw new InvalidOperationException("Кооп: созревание садов доступно только хосту или в одиночной игре.");
        var plots = _app.Context?.GameModel?.landPlots;
        var timeDir = _app.Context?.TimeDirector;
        if (plots == null || timeDir == null) throw new InvalidOperationException("Реестр садов или время недоступны.");

        double worldTime = timeDir.WorldTime();
        float hour = _app.World.Hour();
        int gardens = 0, ripened = 0, sprouted = 0;

        foreach (var pair in plots)
        {
            if (gardens >= CreatorV010Policy.MaxGardensPerSweep) break;
            var model = pair.Value;
            if (model == null || model.typeId != LandPlot.Id.GARDEN) continue;
            var root = model.gameObj;
            if (root == null || root.WasCollected || !root.activeInHierarchy) continue;
            var spawners = root.GetComponentsInChildren<SpawnResource>(true);
            if (spawners == null || spawners.Length == 0) continue;
            gardens++;

            for (int s = 0; s < spawners.Length; s++)
            {
                var sp = spawners[s];
                if (sp == null || sp.WasCollected || !sp.gameObject.activeInHierarchy) continue;
                try
                {
                    if (sp._model != null && sp._model.storedWater < 2f) sp._model.storedWater = 2f;
                }
                catch { }

                int occupied = RipenSpawnerJoints(sp, ref ripened);
                if (occupied == 0 && sp._model != null)
                {
                    try
                    {
                        if (sp._model.nextSpawnTime > worldTime) sp._model.nextSpawnTime = worldTime - 0.1;
                        sp.UpdateToTime(worldTime, 1.0, hour);
                        int drained = 0;
                        while (sp.SpawnQueue != null && sp.SpawnQueue.Count > 0 && drained < 16)
                        {
                            sp.Spawn(sp.SpawnQueue.Dequeue());
                            drained++;
                        }
                        if (drained > 0) sprouted++;
                        RipenSpawnerJoints(sp, ref ripened);
                    }
                    catch (Exception e) { _app.Fail("garden sprout", e); }
                }
            }
        }

        TotalGardensRipened += gardens;
        GardenStatus = gardens == 0
            ? "Прогруженных засаженных садов не найдено"
            : "Садов: " + gardens + " · созрело плодов: " + ripened + (sprouted > 0 ? " · новых всходов: " + sprouted : "");
        _app.Notify(GardenStatus);
        return ripened;
    }

    private static int RipenSpawnerJoints(SpawnResource sp, ref int ripened)
    {
        int occupied = 0;
        var joints = sp.SpawnJoints;
        if (joints == null) return 0;
        for (int j = 0; j < joints.Length; j++)
        {
            var joint = joints[j];
            if (joint == null || joint.WasCollected) continue;
            var body = joint.connectedBody;
            if (body == null || body.WasCollected) continue;
            occupied++;
            var cycle = body.GetComponent<ResourceCycle>();
            if (cycle == null || cycle.WasCollected) continue;
            if (cycle.GetState() == ResourceCycle.State.UNRIPE)
            {
                cycle.ImmediatelyRipen(0f);
                ripened++;
            }
        }
        return occupied;
    }

    internal void Tick()
    {
        if (!AutoCoopCap) return;
        if (_session != _app.Session) { Reset(); return; }
        if (_app.Coop?.Role == CoopRole.Client) { SetAutoCoop(false); return; }
        if (!_app.Ready || _app.Map.Busy || _app.MenuOpen || _app.Map.NativeMapOpen || Time.timeScale <= 0f) return;
        float now = Time.unscaledTime;
        if (now < _nextAutoCoop) return;
        _nextAutoCoop = now + CreatorV010Policy.CoopAutoIntervalSeconds;
        try { ThinCoopsNow(false); }
        catch (Exception e)
        {
            AutoCoopCap = false;
            CoopStatus = "Авто-контроль курятников остановлен: " + e.Message;
            throw;
        }
    }

    internal void Reset()
    {
        AutoCoopCap = false;
        _session = IntPtr.Zero;
        _nextAutoCoop = 0f;
        _protectedActors.Clear();
        _batchScratch.Clear();
        _elders.Clear(); _hens.Clear(); _roostros.Clear(); _chicks.Clear();
        _silos.Clear();
        PlortStatus = "Сбор плортов готов";
        CoopStatus = "Контроль курятников выключен";
        GardenStatus = "Сады готовы к созреванию";
    }
}
