using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2Cpp;
using Il2CppMonomiPark.SlimeRancher.Player;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Persistent Vacpack Loadout Presets & Quick Slot Manager.
// Saves named vacpack slot sets in UserData\CreatorToolkit\vac-loadouts.json (atomic write),
// applies them with per-slot native rollback & compatibility checks, plus 1-click Top-Up All and Clear All.
internal sealed class CreatorVacLoadoutTools
{
    internal static CreatorVacLoadoutTools Instance { get; private set; }
    internal static void Init(ToolkitMod app) => Instance = new CreatorVacLoadoutTools(app);

    private readonly ToolkitMod _app;
    private VacLoadoutStore _store = new();
    private bool _loaded;
    private bool _writable = true;

    internal IReadOnlyList<VacLoadoutRecord> Loadouts
    {
        get { EnsureLoaded(); return _store.Loadouts; }
    }
    internal string Status { get; private set; } = "Пресеты вакпака готовы";

    private CreatorVacLoadoutTools(ToolkitMod app) => _app = app;

    private string FilePath => Path.Combine(_app.DataDirectory, "vac-loadouts.json");

    internal void EnsureLoaded()
    {
        if (_loaded || string.IsNullOrEmpty(_app.DataDirectory)) return;
        _loaded = true;
        _store = new VacLoadoutStore();
        _writable = true;
        try
        {
            if (File.Exists(FilePath))
            {
                if (new FileInfo(FilePath).Length > CreatorV010Policy.MaxJsonBytes)
                    throw new InvalidDataException("Файл пресетов вакпака слишком велик.");
                _store = VacLoadoutStore.Read(File.ReadAllText(FilePath));
            }
            Status = "Пресеты вакпака: " + _store.Loadouts.Count + " / " + CreatorV010Policy.MaxVacLoadouts;
        }
        catch (Exception e)
        {
            _writable = false;
            Status = "Файл пресетов вакпака не принят: " + e.Message;
        }
    }

    private void Commit()
    {
        if (!_writable) throw new InvalidOperationException("Файл пресетов повреждён; перезапись заблокирована.");
        Directory.CreateDirectory(_app.DataDirectory);
        string temp = FilePath + ".tmp." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, _store.Json());
            File.Move(temp, FilePath, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
        Status = "Пресеты вакпака: " + _store.Loadouts.Count + " / " + CreatorV010Policy.MaxVacLoadouts + " · сохранены";
    }

    internal VacLoadoutRecord SaveCurrent(string name)
    {
        EnsureLoaded();
        if (!_app.Ready) throw new InvalidOperationException("Сначала загрузите мир.");
        if (_store.Loadouts.Count >= CreatorV010Policy.MaxVacLoadouts)
            throw new InvalidOperationException("Лимит — " + CreatorV010Policy.MaxVacLoadouts + " пресетов вакпака. Удалите лишний.");
        var ammo = _app.Context?.PlayerState?.Ammo;
        if (ammo?.Slots == null) throw new InvalidOperationException("Вакпак ещё не инициализирован.");

        var slots = new List<VacSlotRecord>();
        for (int i = 0; i < ammo.Slots.Length && i < CreatorV010Policy.MaxVacSlotsPerLoadout; i++)
        {
            var slot = ammo.Slots[i];
            if (slot == null || !slot.IsUnlocked || slot.Count <= 0 || slot.Id == null) continue;
            string refId = slot.Id.ReferenceId ?? slot.Id.name;
            if (string.IsNullOrEmpty(refId)) continue;
            string display = _app.Actors.Catalog.FirstOrDefault(e => e != null && !e.IsPrototype && !e.IsRadiant && e.Reference == refId)?.Name ?? slot.Id.name ?? refId;
            slots.Add(new VacSlotRecord
            {
                Index = i,
                ReferenceId = refId,
                Name = CreatorV010Policy.CleanName(display, refId),
                Count = Math.Clamp(slot.Count, 1, 100000),
            });
        }
        if (slots.Count == 0)
            throw new InvalidOperationException("Вакпак пуст — положите предметы хотя бы в один слот.");

        var record = new VacLoadoutRecord
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = CreatorV010Policy.CleanName(name, "Набор " + (_store.Loadouts.Count + 1)),
            Slots = slots,
            Created = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
        _store.Loadouts.Add(record);
        try { Commit(); } catch { _store.Loadouts.Remove(record); throw; }
        _app.Notify("Сохранён пресет вакпака «" + record.Name + "» (слотов: " + slots.Count + ").");
        return record;
    }

    internal void Delete(string id)
    {
        EnsureLoaded();
        int idx = _store.Loadouts.FindIndex(l => l.Id == id);
        if (idx < 0) return;
        var prev = _store.Loadouts[idx];
        _store.Loadouts.RemoveAt(idx);
        try { Commit(); } catch { _store.Loadouts.Insert(idx, prev); throw; }
        _app.Notify("Удалён пресет вакпака «" + prev.Name + "».");
    }

    internal void RequestApply(string id)
    {
        EnsureLoaded();
        var loadout = _store.Loadouts.Find(l => l.Id == id);
        if (loadout == null) { _app.Notify("Пресет вакпака не найден."); return; }
        _app.Confirm("Применить пресет вакпака?",
            "Слоты вакпака будут заменены содержимым пресета «" + loadout.Name + "» (" + loadout.Slots.Count +
            " заполненных слотов). Изменение сохранится игрой.",
            () => ApplyLoadout(id));
    }

    internal void ApplyLoadout(string id)
    {
        EnsureLoaded();
        if (!_app.Ready || _app.Map.Busy || _app.Audit.MainAutosaveHeld)
            throw new InvalidOperationException("Мир не готов к изменению инвентаря.");
        var loadout = _store.Loadouts.Find(l => l.Id == id);
        if (loadout == null) throw new InvalidOperationException("Пресет вакпака не найден.");
        var ammo = _app.Context?.PlayerState?.Ammo;
        if (ammo?.Slots == null) throw new InvalidOperationException("Вакпак ещё не инициализирован.");
        var lookup = LookupDirector.GetIfReady()?._identifiableTypeByRefId;

        int applied = 0, skipped = 0;
        var desired = new Dictionary<int, VacSlotRecord>();
        foreach (var s in loadout.Slots) desired[s.Index] = s;

        for (int i = 0; i < ammo.Slots.Length; i++)
        {
            var slot = ammo.Slots[i];
            if (slot == null || !slot.IsUnlocked) continue;
            if (!desired.TryGetValue(i, out var item))
            {
                if (slot.Count > 0) ammo.Clear(i);
                continue;
            }
            IdentifiableType type = null;
            if (lookup != null) lookup.TryGetValue(item.ReferenceId, out type);
            if (type == null)
            {
                var entry = _app.Actors.Catalog.FirstOrDefault(e => e != null && !e.IsPrototype && !e.IsRadiant && e.Reference == item.ReferenceId);
                type = entry?.Type;
            }
            if (type == null || slot.Definition == null || !slot.Definition.IsAllowed(type))
            {
                skipped++;
                continue;
            }
            var beforeMeta = slot.Metadata;
            var beforeApp = slot.Appearance;
            int beforeCount = slot.Count;
            int maxTarget = Math.Max(ModInterop.FillTarget(slot), slot.MaxCount);
            int targetCount = Math.Clamp(item.Count, 1, Math.Max(1, maxTarget));
            try
            {
                ammo.Clear(i);
                if (!ammo.MaybeAddResource(type, i, targetCount, true))
                    throw new InvalidOperationException("Слот не принял ресурс.");
                slot.Count = targetCount;
                applied++;
            }
            catch
            {
                slot.SetFromMetadata(beforeMeta);
                slot.Appearance = beforeApp;
                slot.Count = beforeCount;
                skipped++;
            }
        }
        Status = "Пресет «" + loadout.Name + "»: заполнено слотов " + applied + (skipped > 0 ? " · пропущено " + skipped : "");
        _app.Notify(Status);
    }

    internal int TopUpAllSlots()
    {
        if (!_app.Ready || _app.Map.Busy || _app.Audit.MainAutosaveHeld)
            throw new InvalidOperationException("Мир не готов к изменению инвентаря.");
        var ammo = _app.Context?.PlayerState?.Ammo;
        if (ammo?.Slots == null) throw new InvalidOperationException("Вакпак ещё не инициализирован.");
        int updated = 0;
        for (int i = 0; i < ammo.Slots.Length; i++)
        {
            var slot = ammo.Slots[i];
            if (slot == null || !slot.IsUnlocked || slot.Count <= 0 || slot.Id == null) continue;
            int target = ModInterop.FillTarget(slot);
            if (slot.Count >= target) continue;
            slot.Count = target;
            updated++;
        }
        Status = updated > 0 ? "Пополнено непустых слотов: " + updated : "Все непустые слоты уже заполнены";
        _app.Notify(Status);
        return updated;
    }

    internal void RequestClearAll()
    {
        if (!_app.Ready) { _app.Notify("Сначала загрузите мир."); return; }
        _app.Confirm("Очистить весь вакпак?",
            "Содержимое всех открытых слотов вакпака будет удалено. Изменение сохранится игрой.",
            () => ClearAllSlots());
    }

    internal int ClearAllSlots()
    {
        if (!_app.Ready || _app.Map.Busy || _app.Audit.MainAutosaveHeld)
            throw new InvalidOperationException("Мир не готов к изменению инвентаря.");
        var ammo = _app.Context?.PlayerState?.Ammo;
        if (ammo?.Slots == null) throw new InvalidOperationException("Вакпак ещё не инициализирован.");
        int cleared = 0;
        for (int i = 0; i < ammo.Slots.Length; i++)
        {
            var slot = ammo.Slots[i];
            if (slot == null || !slot.IsUnlocked || slot.Count <= 0) continue;
            ammo.Clear(i);
            cleared++;
        }
        Status = cleared > 0 ? "Очищено слотов вакпака: " + cleared : "Вакпак уже пуст";
        _app.Notify(Status);
        return cleared;
    }

    internal void Reset()
    {
        Status = "Пресеты вакпака готовы";
    }
}
