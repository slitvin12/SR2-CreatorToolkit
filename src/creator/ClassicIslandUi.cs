using System;
using UnityEngine;

namespace CreatorToolkit;

// 0.10.1 ClassicSlimes v1.4.0+ Classic Island quick-travel UI:
//  - Full interactive Classic Island section under «Карта → Остров Классики» (also opened via «Мир → Остров Классики…»):
//    live topographic elevation contour map with interactive biome pins + 7 quick-travel cards (Conservatory Ancient Portal
//    and all 6 Classic Island biomes), active biome readout, live distance/direction, and co-op + Map.Busy safety gates.
//  - Compact quick-travel card embedded into «Карта → Атлас» right panel when no vanilla marker is selected.
//  - Completely hidden with 0 warnings/exceptions when ClassicSlimes < 1.4.0 or ClassicIsland is disabled.
internal sealed partial class ToolkitUi
{
    private Vector2 _classicIslandScroll;
    private string _classicIslandHover = "";

    private void ResetClassicIslandUi()
    {
        _classicIslandScroll = Vector2.zero;
        _classicIslandHover = "";
    }

    internal void ShowClassicIslandForTest()
    {
        ShowTabForTest(6);
        _explorerSection = ClassicIslandBridge.IsAvailable ? 4 : 0;
        ClearInteraction();
    }

    private void QueueClassicIslandTeleport(ClassicIslandPolicy.Destination dest)
    {
        if (dest == null) return;
        string id = dest.Id;
        string title = ClassicIslandBridge.TitleOf(dest);
        _app.Queue("classic island teleport", () => ClassicIslandBridge.RequestTeleport(_app, id, title));
    }

    private string ClassicIslandLocationReadout()
    {
        var map = _app.Map;
        if (map != null && map.HasPlayerPosition && ClassicIslandBridge.TryGetActiveBiomeTitle(map.PlayerPosition, out string biome))
            return Loc.T("Сейчас на Острове") + ": " + biome;
        if (ClassicIslandBridge.IsIslandBuilt)
            return Loc.T("Остров построен · портал открыт в Оранжерее");
        return Loc.T("Древний портал активен в Оранжерее");
    }

    private string ClassicIslandDistanceLabel(ClassicIslandPolicy.Destination dest)
    {
        var map = _app.Map;
        if (dest == null || map == null || !map.HasPlayerPosition) return "";
        if (!string.Equals(CurrentGroupName(), ClassicIslandBridge.HostSceneGroup, StringComparison.OrdinalIgnoreCase))
            return "";
        float dx = dest.X - map.PlayerPosition.x, dz = dest.Z - map.PlayerPosition.z;
        float dist = Mathf.Sqrt(dx * dx + dz * dz);
        if (!float.IsFinite(dist)) return "";
        string arrow = ArrowTo(dest.X, dest.Z);
        return (MapTools.DistanceText(dist) + (arrow.Length > 0 ? " " + arrow : "")).TrimEnd();
    }

    // Compact quick-travel block shown inside «Карта → Атлас» right panel when no vanilla marker is selected.
    private void DrawAtlasClassicIslandCard(Rect rect)
    {
        var dests = ClassicIslandBridge.Destinations;
        if (dests.Count == 0) return;
        var map = _app.Map;
        bool enabled = GUI.enabled;
        float x = rect.x + 18, w = rect.width - 36;
        float top = rect.y + 58;
        Fill(new Rect(x, top - 8, w, 1), new Color(.55f, .47f, .38f, .22f));
        L.Label(new Rect(x, top, w - 120, 24), "ОСТРОВ КЛАССИКИ", _atlasCaps);
        if (TextLink(new Rect(rect.xMax - 134, top - 4, 116, 28), "Карта →", _atlasRight))
        { _explorerSection = 4; ClearInteraction(); return; }
        L.Label(new Rect(x, top + 24, w, 20), RawContent(Ellipsize(ClassicIslandLocationReadout(), w, _atlasRowSub)), _atlasRowSub);

        float listY = top + 52;
        float avail = rect.yMax - listY - 14;
        int count = dests.Count;
        float gap = 6f;
        float rowH = Mathf.Clamp(Mathf.Floor((avail - gap * Math.Max(0, count - 1)) / Math.Max(1, count)), 36f, 46f);
        bool busy = map != null && map.Busy;
        for (int i = 0; i < count; i++)
        {
            var dest = dests[i];
            float y = listY + i * (rowH + gap);
            if (y + rowH > rect.yMax - 8) break;
            Rect row = new(x, y, w, rowH);
            GUI.enabled = enabled && !busy;
            bool clicked = Button(row, GUIContent.none, dest.IsPortal ? _accentButton : _button);
            Color accent = ClassicIslandBridge.AccentOf(dest);
            Dot(new Rect(row.x + 12, row.y + (rowH - 14f) * .5f - 2f, 14f, 14f), Color.white);
            Dot(new Rect(row.x + 14, row.y + (rowH - 10f) * .5f - 2f, 10f, 10f), accent);
            string title = ClassicIslandBridge.TitleOf(dest);
            string dist = ClassicIslandDistanceLabel(dest);
            float distW = dist.Length > 0 ? Mathf.Min(92f, AtlasTextWidth(dist, _small) + 8f) : 0f;
            L.Label(new Rect(row.x + 34, row.y - 2f, row.width - 44f - distW, rowH), RawContent(Ellipsize(title, row.width - 44f - distW, _explorerRowLabel)), _explorerRowLabel);
            if (distW > 0f) L.Label(new Rect(row.xMax - distW - 8f, row.y - 2f, distW, rowH), RawContent(dist), _atlasRight);
            if (clicked) QueueClassicIslandTeleport(dest);
        }
        GUI.enabled = enabled;
    }

    // Full «Карта → Остров Классики» explorer section (also opened from «Мир → Остров Классики…»).
    private void ClassicIslandPage(float width, float height)
    {
        var map = _app.Map;
        map.SamplePlayer();
        bool enabled = GUI.enabled;
        bool busy = map.Busy;
        float top = PageTop;
        float bodyH = height - top;
        float leftW = 432f, rightX = leftW + 18f, rightW = width - rightX;

        // Left card: interactive Classic Island contour map + live biome status.
        L.Box(new Rect(0, top, leftW, bodyH), GUIContent.none, _card);
        L.Label(new Rect(18, top + 12, leftW - 36, 30), "Остров Классики", _mapBarTitle);
        L.Label(new Rect(18, top + 42, leftW - 36, 22), RawContent(Ellipsize(ClassicIslandLocationReadout(), leftW - 36, _atlasRowSub)), _atlasRowSub);

        float mapSide = Mathf.Min(leftW - 36f, bodyH - 134f);
        Rect mapRect = new(Mathf.Round((leftW - mapSide) * .5f), top + 72f, mapSide, mapSide);
        DrawClassicIslandPreviewMap(mapRect, enabled && !busy);

        string tip = _classicIslandHover.Length > 0
            ? _classicIslandHover
            : Loc.T(DetailedHelp ? "Нажмите на маркер биома на карте или кнопку справа для безопасного телепорта." : "Выберите точку справа или на карте острова.");
        L.Label(new Rect(18, mapRect.yMax + 8f, leftW - 36, bodyH - (mapRect.yMax - top) - 12f), RawContent(tip), _atlasDetail);

        // Right card: 7 1-click quick-travel destinations.
        L.Box(new Rect(rightX, top, rightW, bodyH), GUIContent.none, _card);
        var dests = ClassicIslandBridge.Destinations;
        L.Label(new Rect(rightX + 20, top + 12, rightW - 290, 30), "Быстрый телепорт", _mapBarTitle);
        string badgeText = dests.Count + " " + Loc.T("точек");
        float badgeW = PillWidth(badgeText);
        float badgeX = rightX + rightW - 20 - badgeW;
        Pill(new Rect(badgeX, top + 16, badgeW, 24), badgeText, _trackStyle.normal.background);
        int totalNodes = ClassicIslandBridge.TotalNodeCount;
        if (totalNodes > 0)
        {
            int unlockedNodes = ClassicIslandBridge.UnlockedNodeCount;
            string nodePill = Loc.T("Узлы: ") + unlockedNodes + "/" + totalNodes;
            float nodePillW = PillWidth(nodePill);
            Pill(new Rect(badgeX - 8f - nodePillW, top + 16, nodePillW, 24), nodePill,
                (unlockedNodes >= totalNodes ? _selectedButton : _trackStyle).normal.background);
        }

        const float rowH = 62f;
        Rect view = new(rightX + 10, top + 50, rightW - 20, bodyH - 60);
        float extent = dests.Count * rowH;
        _classicIslandScroll = BeginScroll(44, view, _classicIslandScroll, extent, rowH);
        try
        {
            float rw = view.width - (M26ListPolicy.Extent(extent) > view.height ? 48f : 4f);
            var activeBiome = map.HasPlayerPosition ? ClassicIslandBridge.ActiveBiomeAt(map.PlayerPosition) : null;
            for (int i = 0; i < dests.Count; i++)
            {
                var dest = dests[i];
                float y = i * rowH - _classicIslandScroll.y;
                if (y + rowH <= 0f || y >= view.height) continue;
                Rect row = new(2, y + 2, rw, rowH - 6);
                bool isCurrent = activeBiome != null && string.Equals(activeBiome.Id, dest.Id, StringComparison.OrdinalIgnoreCase);
                if (isCurrent)
                {
                    DrawRoundedSurface(row, _selectedButton.normal.background, 14f);
                    var tint = GUI.color; GUI.color = new Color(.88f, .98f, .95f, 1f);
                    try { DrawRoundedSurface(new Rect(row.x + 2, row.y + 2, row.width - 4, row.height - 4), _card.normal.background, 12f); }
                    finally { GUI.color = tint; }
                }
                else
                {
                    DrawRoundedSurface(row, _button.normal.background, 14f);
                }

                Color accent = ClassicIslandBridge.AccentOf(dest);
                Rect badge = new(row.x + 12, row.y + (row.height - 30f) * .5f, 30f, 30f);
                Dot(badge, Color.white);
                Dot(new Rect(badge.x + 3, badge.y + 3, 24f, 24f), accent);
                L.Label(badge, RawContent(ClassicIslandPolicy.ShortBadge(dest.Id)), _explorerPillTextWhite);

                float btnW = 148f;
                Rect tpBtn = new(row.xMax - btnW - 10f, row.y + (row.height - 36f) * .5f, btnW, 36f);
                string dist = ClassicIslandDistanceLabel(dest);
                float distW = dist.Length > 0 ? Mathf.Min(92f, AtlasTextWidth(dist, _atlasRight) + 10f) : 0f;
                float textX = row.x + 52f;
                float textW = Math.Max(60f, tpBtn.x - 10f - distW - textX);
                string title = ClassicIslandBridge.TitleOf(dest);
                string sub = ClassicIslandBridge.SubOf(dest);
                L.Label(new Rect(textX, row.y + 5f, textW, 24f), RawContent(Ellipsize(title, textW, _atlasRowTitle)), _atlasRowTitle);
                if (sub.Length > 0)
                    L.Label(new Rect(textX, row.y + 29f, textW, 20f), RawContent(Ellipsize(sub, textW, _atlasRowSub)), _atlasRowSub);
                if (distW > 0f)
                    L.Label(new Rect(tpBtn.x - 8f - distW, row.y, distW, row.height), RawContent(dist), _atlasRight);

                GUI.enabled = enabled && !busy;
                if (Button(tpBtn, "Телепорт", dest.IsPortal ? _accentButton : _button))
                    QueueClassicIslandTeleport(dest);
                GUI.enabled = enabled;
            }
        }
        finally { EndGroup(); }
        GUI.enabled = enabled;
    }

    private void DrawClassicIslandPreviewMap(Rect rect, bool allowClick)
    {
        var tex = ClassicIslandBridge.PreviewMapTexture();
        var snap = ClassicIslandBridge.Snapshot;
        _classicIslandHover = "";
        DrawRoundedSurface(new Rect(rect.x - 3, rect.y - 3, rect.width + 6, rect.height + 6), _trackStyle.normal.background, 16f);
        if (tex != null)
            GUI.DrawTexture(rect, tex);
        else
            Fill(rect, new Color(.08f, .24f, .30f, 1f));

        if (snap == null || !snap.HasOrigin) return;
        float span = 2f * snap.IslandRadius;
        Vector2 ToRect(float wx, float wz)
        {
            float u = Mathf.Clamp01((wx - (snap.OriginX - snap.IslandRadius)) / span);
            float v = Mathf.Clamp01((wz - (snap.OriginZ - snap.IslandRadius)) / span);
            return new Vector2(rect.x + u * rect.width, rect.yMax - v * rect.height);
        }

        // Compass rose «N» at top of map preview.
        Rect north = new(rect.center.x - 11f, rect.y + 6f, 22f, 22f);
        Dot(new Rect(north.x - 1, north.y - 1, 24, 24), Color.white);
        Dot(north, _pink);
        L.Label(north, RawContent("N"), _explorerPillTextWhite);

        // Biome pins on the contour map.
        var dests = snap.Destinations;
        for (int i = 0; i < dests.Count; i++)
        {
            var d = dests[i];
            if (d.IsPortal) continue;
            var at = ToRect(d.X, d.Z);
            Rect pin = new(at.x - 13f, at.y - 13f, 26f, 26f);
            bool hovered = CanHover(pin);
            Color accent = ClassicIslandBridge.AccentOf(d);
            if (hovered)
            {
                _classicIslandHover = ClassicIslandBridge.TitleOf(d) + " — " + Loc.T("нажмите для телепорта");
                Dot(new Rect(at.x - 17f, at.y - 17f, 34f, 34f), new Color(1f, 1f, 1f, .55f));
            }
            Dot(new Rect(at.x - 12f, at.y - 12f, 24f, 24f), Color.white);
            Dot(new Rect(at.x - 10f, at.y - 10f, 20f, 20f), accent);
            L.Label(new Rect(at.x - 10f, at.y - 10f, 20f, 20f), RawContent(ClassicIslandPolicy.ShortBadge(d.Id)), _explorerPillTextWhite);
            if (allowClick && Pressed(pin)) QueueClassicIslandTeleport(d);
        }

        // Map Nodes (South / North) with live 2 Hz-synced unlocked state (zero per-frame reflection).
        var nodes = snap.MapNodes;
        for (int i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            var at = ToRect(n.X, n.Z);
            Rect pin = new(at.x - 11f, at.y - 11f, 22f, 22f);
            bool hovered = CanHover(pin);
            bool unlocked = n.Unlocked;
            if (hovered)
            {
                _classicIslandHover = ClassicIslandBridge.MapNodeTitleOf(n) + " · " + Loc.T(unlocked ? "узел открыт" : "узел не открыт");
                Dot(new Rect(at.x - 15f, at.y - 15f, 30f, 30f), new Color(1f, 1f, 1f, .55f));
            }
            if (!unlocked)
            {
                float pulse = 0.55f + 0.35f * Mathf.Sin(Time.unscaledTime * 3.2f + i * 1.4f);
                Dot(new Rect(at.x - 13f, at.y - 13f, 26f, 26f), new Color(.26f, .92f, 1f, .42f * pulse));
            }
            Dot(new Rect(at.x - 10f, at.y - 10f, 20f, 20f), unlocked ? Color.white : new Color(.34f, .95f, 1f, 1f));
            Dot(new Rect(at.x - 8f, at.y - 8f, 16f, 16f), unlocked ? _accent : new Color(.08f, .34f, .56f, 1f));
            if (!CanonIcon(new Rect(at.x - 6.5f, at.y - 6.5f, 13f, 13f), CanonMapIconPolicy.Cell("Ноды карты", "", "")))
                L.Label(new Rect(at.x - 8f, at.y - 8f, 16f, 16f), RawContent(unlocked ? "✓" : "◆"), _explorerPillTextWhite);
            if (allowClick && Pressed(pin))
            {
                string nid = n.Id, ntitle = ClassicIslandBridge.MapNodeTitleOf(n);
                _app.Queue("classic island teleport", () => ClassicIslandBridge.TryTeleportToMapNode(_app, nid, ntitle));
            }
        }

        // Live player dot when Beatrix is on Classic Island.
        var map = _app.Map;
        if (map != null && map.HasPlayerPosition && ClassicIslandBridge.IsNearPlayer(map.PlayerPosition))
        {
            var p = ToRect(map.PlayerPosition.x, map.PlayerPosition.z);
            Dot(new Rect(p.x - 8f, p.y - 8f, 16f, 16f), Color.white);
            Dot(new Rect(p.x - 5.5f, p.y - 5.5f, 11f, 11f), _pink);
        }
    }
}
