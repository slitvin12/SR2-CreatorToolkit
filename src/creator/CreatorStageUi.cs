using System;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Scene Staging & Radius Actor Director UI (sub-page of «Съёмка» and «Мир»).
internal sealed partial class ToolkitUi
{
    private bool _stagePage;
    private static readonly string[] StageRadiusTitles = { "15 м", "30 м", "60 м", "100 м" };

    internal void ShowStageDirectorForTest()
    {
        ShowTabForTest(5);
        _timePage = _phenomenaPage = _capturePage = _posePage = false;
        _stagePage = true;
    }

    private void SceneDirectorPage(Rect area)
    {
        var stage = CreatorStageTools.Instance;
        if (stage == null) { _stagePage = false; return; }

        float w = area.width, col = (w - 24f) / 2f, x = col + 24f, lw = col - 36f;
        bool help = DetailedHelp;
        L.Label(new Rect(0, 0, w - 220f, 38), "Режиссёр сцены · актёры, очистка и свет", _heading);
        if (Button(new Rect(w - 200f, 0, 200f, 40), "Назад", _button)) { _stagePage = false; ClearInteraction(); return; }

        // Radius selector bar.
        L.Label(new Rect(0, 56, 176, 36), "Радиус сцены", _label);
        int rIdx = Array.IndexOf(CreatorV010Policy.StageRadii, stage.Radius);
        if (rIdx < 0) rIdx = 1;
        int nextR = NavigationChoice(new Rect(182, 54, 448, 38), StageRadiusTitles, rIdx);
        if (nextR >= 0 && nextR != rIdx) stage.SetRadius(CreatorV010Policy.StageRadii[nextR]);
        L.Label(new Rect(648, 56, w - 648, 36), "Заморожено акторов: " + stage.FrozenCount, _muted);

        // ── Left card: Local Actor Director ───────────────────────────────────────────────
        const float top = 104f;
        float midH = help ? 258f : 176f;
        L.Box(new Rect(0, top, col, midH), GUIContent.none, _card);
        L.Label(new Rect(18, top + 12, lw, 34), "Актёры и позирование", _heading);
        float half = (lw - 10f) / 2f;
        if (Button(new Rect(18, top + 56, half, 46), "Заморозить рядом", _accentButton))
            _app.Queue("stage freeze radius", () => stage.FreezeInRadius());
        bool prevEnabled = GUI.enabled;
        GUI.enabled = prevEnabled && stage.FrozenCount > 0;
        if (Button(new Rect(28 + half, top + 56, half, 46), "Разморозить всех", stage.FrozenCount > 0 ? _selectedButton : _button))
            _app.Queue("stage unfreeze", () => stage.UnfreezeAll(true));
        GUI.enabled = prevEnabled;

        if (Button(new Rect(18, top + 114, half, 46), "Повернуть к камере", _violetButton))
            _app.Queue("stage face camera", () => stage.FaceCameraInRadius());
        if (Button(new Rect(28 + half, top + 114, half, 46), "Успокоить слаймов", _button))
            _app.Queue("stage calm slimes", () => stage.CalmSlimesInRadius());

        Hint(new Rect(18, top + 170, lw, 78),
            "Заморозка останавливает ИИ и физику только в выбранном радиусе. «Успокоить» обнуляет голод, страх, злость и снимает дикость.", _atlasDetail);

        // ── Right card: Targeted Radius Cleanup ───────────────────────────────────────────
        L.Box(new Rect(x, top, col, midH), GUIContent.none, _card);
        L.Label(new Rect(x + 18, top + 12, lw, 34), "Точечная очистка", _heading);
        if (Button(new Rect(x + 18, top + 56, half, 46), "Удалить Варров", _accentButton))
            _app.Queue("stage clean tarrs", () => stage.CleanupInRadius(StageCleanupKind.Tarrs));
        if (Button(new Rect(x + 28 + half, top + 56, half, 46), "Свободные плорты", _button))
            _app.Queue("stage clean plorts", () => stage.CleanupInRadius(StageCleanupKind.LoosePlorts));
        if (Button(new Rect(x + 18, top + 114, half, 46), "Лишняя еда", _button))
            _app.Queue("stage clean food", () => stage.CleanupInRadius(StageCleanupKind.LooseFood));
        if (Button(new Rect(x + 28 + half, top + 114, half, 46), "Дикие курицы", _button))
            _app.Queue("stage clean chickens", () => stage.CleanupInRadius(StageCleanupKind.LooseChickens));

        Hint(new Rect(x + 18, top + 170, lw, 78),
            "Слаймы в загонах, птицы в курятниках и плоды на ветках защищены. Варры удаляются везде в радиусе.", _atlasDetail);

        // ── Bottom card: Filming Lighting & Time-Lock Presets ─────────────────────────────
        float ly = top + midH + 14f;
        float lightH = help ? 148f : 118f;
        L.Box(new Rect(0, ly, w, lightH), GUIContent.none, _card);
        L.Label(new Rect(18, ly + 12, 430, 34), "Свет и фиксация времени", _heading);
        if (Button(new Rect(460, ly + 10, 300, 38),
            stage.ClearWeatherOnLighting ? "Очищать погоду: ВКЛ" : "Очищать погоду: ВЫКЛ",
            stage.ClearWeatherOnLighting ? _selectedButton : _button))
            stage.SetClearWeatherOnLighting(!stage.ClearWeatherOnLighting);
        GUI.enabled = prevEnabled && _app.World.FreezeTime;
        if (Button(new Rect(774, ly + 10, w - 792, 38), "Снять паузу времени", _app.World.FreezeTime ? _selectedButton : _button))
            _app.Queue("stage unlock time", stage.UnlockTime);
        GUI.enabled = prevEnabled;

        float pw = (w - 36f - 30f) / 4f;
        for (int i = 0; i < CreatorV010Policy.LightingPresets.Length; i++)
        {
            int idx = i;
            if (Button(new Rect(18 + i * (pw + 10f), ly + 58f, pw, 46f), CreatorV010Policy.LightingPresets[i].Title, _goldButton))
                _app.Queue("stage lighting preset", () => stage.ApplyLightingPreset(idx));
        }
        Hint(new Rect(18, ly + 112f, w - 36f, 28f), "Устанавливает точный час, замораживает время и по выбору очищает погоду в один клик.", _small);

        L.Label(new Rect(0, ly + lightH + 10f, w, 32f), stage.Status, _muted);
    }
}
