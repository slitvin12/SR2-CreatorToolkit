using System;
using UnityEngine;

namespace CreatorToolkit;

// Creator Toolkit v0.10.0 — Smart Ranch & Plort Logistics UI (inside «Удобство → Фермерский помощник…»).
internal sealed partial class ToolkitUi
{
    private int _farmTab; // 0 = native corral devices (FarmPage), 1 = logistics, coops & gardens
    private static readonly string[] FarmTabTitles = { "Загоны и автокорм", "Логистика и сады" };
    private static readonly string[] RanchRadiusTitles = { "25 м", "50 м", "80 м", "120 м" };
    private static readonly string[] RanchTargetTitles = { "Преобразователь", "Плорт-маркет", "Силосы" };
    private static readonly string[] CoopHenTitles = { "4", "8", "12", "16" };
    private static readonly string[] CoopRoostroTitles = { "1", "2", "4" };

    private void ResetV010FarmUi()
    {
        _farmTab = 0;
    }

    internal void ShowRanchLogisticsForTest()
    {
        ShowTabForTest(7);
        _farmPage = true;
        _farmTab = 1;
    }

    private void RanchLogisticsPage(float width, float top)
    {
        var ranch = CreatorRanchTools.Instance;
        if (ranch == null) return;
        bool help = DetailedHelp;
        float col = (width - 24f) / 2f, x = col + 24f, lw = col - 36f;
        const float cardH = 330f;

        // ── Left card: Radius Loose-Plort Collector ───────────────────────────────────────
        L.Box(new Rect(0, top, col, cardH), GUIContent.none, _card);
        L.Label(new Rect(18, top + 12, lw, 34), "Сбор свободных плортов", _heading);
        L.Label(new Rect(18, top + 54, 92, 34), "Радиус", _muted);
        int rIdx = Array.IndexOf(CreatorV010Policy.RanchRadii, ranch.PlortRadius);
        if (rIdx < 0) rIdx = 1;
        int nextR = NavigationChoice(new Rect(116, top + 52, lw - 98, 36), RanchRadiusTitles, rIdx);
        if (nextR >= 0 && nextR != rIdx) ranch.SetPlortRadius(CreatorV010Policy.RanchRadii[nextR]);

        // Weighted 3-pill target row across full card inner width so «Преобразователь» never clips in any language.
        int tIdx = (int)ranch.PlortTarget;
        float tw0 = Mathf.Round((lw - 12f) * 0.40f), tw1 = Mathf.Round((lw - 12f) * 0.34f), tw2 = lw - 12f - tw0 - tw1;
        if (Button(new Rect(18, top + 98, tw0, 38), RanchTargetTitles[0], tIdx == 0 ? _selectedButton : _button))
            ranch.SetPlortTarget(RanchPlortTarget.Refinery);
        if (Button(new Rect(18 + tw0 + 6f, top + 98, tw1, 38), RanchTargetTitles[1], tIdx == 1 ? _selectedButton : _button))
            ranch.SetPlortTarget(RanchPlortTarget.Market);
        if (Button(new Rect(18 + tw0 + tw1 + 12f, top + 98, tw2, 38), RanchTargetTitles[2], tIdx == 2 ? _selectedButton : _button))
            ranch.SetPlortTarget(RanchPlortTarget.Silo);

        if (Button(new Rect(18, top + 146, lw, 40),
            ranch.SkipCorralPlorts ? "Пропускать плорты в загонах: ВКЛ" : "Пропускать плорты в загонах: ВЫКЛ",
            ranch.SkipCorralPlorts ? _selectedButton : _button))
            ranch.SetSkipCorralPlorts(!ranch.SkipCorralPlorts);

        if (Button(new Rect(18, top + 196, lw, 46), "Собрать плорты сейчас", _accentButton))
            _app.Queue("ranch collect plorts", () => ranch.CollectLoosePlorts());

        L.Label(new Rect(18, top + 252, lw, 68), ranch.PlortStatus, _wrap);

        // ── Right card: Smart Coop Population Cap ─────────────────────────────────────────
        L.Box(new Rect(x, top, col, cardH), GUIContent.none, _card);
        L.Label(new Rect(x + 18, top + 12, lw, 34), "Умный курятник", _heading);

        L.Label(new Rect(x + 18, top + 54, 146, 34), "Макс. кур", _muted);
        int hIdx = Array.IndexOf(CreatorV010Policy.CoopHenCaps, ranch.MaxHensPerCoop);
        if (hIdx < 0) hIdx = 1;
        int nextH = NavigationChoice(new Rect(x + 168, top + 52, lw - 150, 36), CoopHenTitles, hIdx);
        if (nextH >= 0 && nextH != hIdx) ranch.SetMaxHensPerCoop(CreatorV010Policy.CoopHenCaps[nextH]);

        L.Label(new Rect(x + 18, top + 100, 146, 34), "Макс. петухов", _muted);
        int cIdx = Array.IndexOf(CreatorV010Policy.CoopRoostroCaps, ranch.MaxRoostrosPerCoop);
        if (cIdx < 0) cIdx = 1;
        int nextC = NavigationChoice(new Rect(x + 168, top + 98, lw - 150, 36), CoopRoostroTitles, cIdx);
        if (nextC >= 0 && nextC != cIdx) ranch.SetMaxRoostrosPerCoop(CreatorV010Policy.CoopRoostroCaps[nextC]);

        if (Button(new Rect(x + 18, top + 146, lw, 40),
            ranch.TrimElders ? "Удалять старых птиц: ВКЛ" : "Удалять старых птиц: ВЫКЛ",
            ranch.TrimElders ? _selectedButton : _button))
            ranch.SetTrimElders(!ranch.TrimElders);

        float half = (lw - 10f) / 2f;
        if (Button(new Rect(x + 18, top + 196, half, 46), "Проредить сейчас", _accentButton))
            _app.Queue("ranch thin coops", () => ranch.ThinCoopsNow(true));
        if (Button(new Rect(x + 28 + half, top + 196, half, 46),
            ranch.AutoCoopCap ? "Авто-контроль: ВКЛ" : "Авто-контроль: ВЫКЛ",
            ranch.AutoCoopCap ? _selectedButton : _button))
            ranch.RequestAutoCoop(!ranch.AutoCoopCap);

        L.Label(new Rect(x + 18, top + 252, lw, 68), ranch.CoopStatus, _wrap);

        // ── Bottom wide card: Instant Garden Ripen ────────────────────────────────────────
        float gy = top + cardH + 14f;
        float gh = help ? 140f : 104f;
        L.Box(new Rect(0, gy, width, gh), GUIContent.none, _card);
        L.Label(new Rect(18, gy + 12, width - 360f, 34), "Сады и мгновенное созревание", _heading);
        L.Label(new Rect(18, gy + 48, width - 360f, 44), ranch.GardenStatus, _wrap);
        Hint(new Rect(18, gy + 94, width - 360f, 36), "Поливает почву, доращивает всходы и делает плоды спелыми в прогруженных садах.", _small);
        if (Button(new Rect(width - 322f, gy + (gh - 52f) * 0.5f, 304f, 52f), "Созреть все сады", _accentButton))
            _app.Queue("ranch ripen gardens", () => ranch.RipenGardensNow());

        Hint(new Rect(0, gy + gh + 8f, width, 30f), "Продажа в Плорт-маркет начисляет реальные нью-баксы и обновляет табло цен.", _small);
    }
}
