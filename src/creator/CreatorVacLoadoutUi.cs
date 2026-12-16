using System;
using System.Text;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Persistent Vacpack Loadout Presets UI (sub-page of «Ресурсы»).
internal sealed partial class ToolkitUi
{
    private bool _loadoutPage;
    private string _loadoutName = "";
    private Vector2 _loadoutScroll;

    internal void ShowVacLoadoutsForTest()
    {
        ShowTabForTest(2);
        _loadoutPage = true;
    }

    private void VacLoadoutPage(Rect area)
    {
        var loadouts = CreatorVacLoadoutTools.Instance;
        if (loadouts == null) { _loadoutPage = false; return; }
        loadouts.EnsureLoaded();

        float w = area.width;
        L.Label(new Rect(0, 0, w - 220f, 38), "Пресеты вакпака · " + loadouts.Loadouts.Count + " / " + CreatorV010Policy.MaxVacLoadouts, _heading);
        if (Button(new Rect(w - 200f, 0, 200f, 40), "Назад", _button)) { _loadoutPage = false; ClearInteraction(); return; }

        _loadoutName = TextBox("loadout-name", new Rect(0, 52, w - 586f, 38), _loadoutName, CreatorV010Policy.MaxNameLength, "Название пресета…");
        bool prev = GUI.enabled;
        GUI.enabled = prev && loadouts.Loadouts.Count < CreatorV010Policy.MaxVacLoadouts;
        if (Button(new Rect(w - 572f, 50, 214f, 42), "Сохранить текущий", _accentButton))
        {
            string name = _loadoutName;
            _app.Queue("vac loadout save", () => loadouts.SaveCurrent(name));
            _loadoutName = "";
        }
        GUI.enabled = prev;
        if (Button(new Rect(w - 346f, 50, 182f, 42), "Пополнить все", _button))
            _app.Queue("vac topup all", () => loadouts.TopUpAllSlots());
        if (Button(new Rect(w - 152f, 50, 152f, 42), "Очистить…", _button))
            loadouts.RequestClearAll();

        const float listTop = 104f, listH = 436f, rowH = 74f;
        L.Box(new Rect(0, listTop, w, listH), GUIContent.none, _card);
        var list = loadouts.Loadouts;
        Rect view = new(12, listTop + 10, w - 24, listH - 20);
        _loadoutScroll = BeginScroll(82, view, _loadoutScroll, list.Count * rowH, rowH);
        try
        {
            if (list.Count == 0)
            {
                L.Label(new Rect(14, 14, view.width - 70, 90),
                    "Сохранённых пресетов нет. Заполните нужные слоты вакпака и нажмите «Сохранить текущий».", _muted);
            }
            else
            {
                float rowW = view.width - 54f;
                var sb = new StringBuilder(160);
                for (int i = 0; i < list.Count; i++)
                {
                    float y = i * rowH - _loadoutScroll.y;
                    if (y + rowH <= 0 || y >= view.height) continue;
                    var item = list[i];
                    L.Box(new Rect(0, y, rowW, rowH - 8), GUIContent.none, _card);
                    L.Label(new Rect(14, y + 6, rowW - 254, 28), item.Name, _label);
                    sb.Clear();
                    for (int s = 0; s < item.Slots.Count; s++)
                    {
                        if (s > 0) sb.Append("  ·  ");
                        var sl = item.Slots[s];
                        sb.Append(sl.Index + 1).Append(": ").Append(sl.Name).Append(" ×").Append(sl.Count);
                    }
                    L.Label(new Rect(14, y + 36, rowW - 254, 24), Ellipsize(sb.ToString(), rowW - 260, _small), _small);
                    string id = item.Id;
                    if (Button(new Rect(rowW - 234, y + 12, 170, 42), "Применить…", _accentButton))
                        loadouts.RequestApply(id);
                    if (Button(new Rect(rowW - 56, y + 12, 44, 42), "×", _button))
                        _app.Queue("vac loadout delete", () => loadouts.Delete(id));
                }
            }
        }
        finally { EndGroup(); }

        L.Label(new Rect(0, listTop + listH + 10f, w, 34f), loadouts.Status, _muted);
    }
}
