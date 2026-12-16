using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CreatorToolkit;

// 0.10.1 offline regression: ClassicSlimes v1.4.0 Classic Island & Ancient Portal native support.
// Covers JSON parsing, reflection fallback, proximity & biome lookup, minimap world-to-UV mapping,
// elevation/coastline contour rasterization, 9-language localization parity, split-mod static safety,
// co-op/busy gates, and zero compile-time ClassicSlimes dependency.
internal static class ClassicIslandRegression
{
    internal static void Run(Action<bool, string> check, string root)
    {
        void C(bool ok, string name) => check(ok, "classic island / " + name);
        string dir = Path.Combine(root, "src", "creator");
        string R(string name) => File.ReadAllText(Path.Combine(dir, name)).Replace("\r\n", "\n");

        // 1. Malformed / null / empty JSON fails cleanly with zero exceptions.
        C(ClassicIslandPolicy.ParseDestinationsJson(null) == null &&
          ClassicIslandPolicy.ParseDestinationsJson("") == null &&
          ClassicIslandPolicy.ParseDestinationsJson("   ") == null &&
          ClassicIslandPolicy.ParseDestinationsJson("{broken") == null &&
          ClassicIslandPolicy.ParseDestinationsJson("123") == null &&
          ClassicIslandPolicy.ParseDestinationsJson("[]") == null,
          "null, empty, malformed and empty-array JSON return null without throwing");

        // 2. Exact ClassicSlimes v1.4.0 contract parsing (grid + 7 destinations).
        const int g = 8;
        var heights = new List<string>(g * g);
        for (int iz = 0; iz < g; iz++)
        {
            for (int ix = 0; ix < g; ix++)
            {
                double nx = (ix / (double)(g - 1)) * 2.0 - 1.0;
                double nz = (iz / (double)(g - 1)) * 2.0 - 1.0;
                double r = Math.Sqrt(nx * nx + nz * nz);
                double h = r < 0.78 ? (1.0 - r / 0.78) * 48.0 : -12.0;
                heights.Add(h.ToString("0.00", CultureInfo.InvariantCulture));
            }
        }
        string sampleJson = $$"""
        {
          "version": 1,
          "enabled": true,
          "built": true,
          "hostSceneGroup": "ConservatoryFields",
          "island_radius": 320.0,
          "world_origin": [1450.0, 0.0, -220.0],
          "portal_pos": [595.0, 21.5, 310.0],
          "portal_landing": [588.0, 21.5, 314.0],
          "portal_yaw": 122.0,
          "active_biome": "mosaic",
          "destinations": [
            {"id":"glitch","keyRu":"Аномальный Грот Глитча","keyEn":"Glitch Anomaly Gorge","subRu":"Глючные","subEn":"Glitch","x":1330.0,"y":18.0,"z":-110.0,"yaw":45.0,"radius":95.0,"isPortal":false,"accent":[0.98,0.3,0.68]},
            {"id":"portal","keyRu":"Древний портал (Оранжерея)","keyEn":"Conservatory Ancient Portal","subRu":"Портал","subEn":"Portal","x":595.0,"y":21.5,"z":310.0,"yaw":122.0,"radius":12.0,"isPortal":true,"accent":[0.2,0.88,0.78]},
            {"id":"cove","keyRu":"Бухта Прибытия","keyEn":"Arrival Cove","subRu":"Бухта","subEn":"Cove","x":1450.0,"y":6.0,"z":-420.0,"yaw":0.0,"radius":90.0,"isPortal":false,"accent":[0.95,0.78,0.42]},
            {"id":"rad","keyRu":"Изумрудная Рад-Низина","keyEn":"Emerald Rad Hollow","subRu":"Рад","subEn":"Rad","x":1310.0,"y":12.0,"z":-310.0,"yaw":270.0,"radius":100.0,"isPortal":false,"accent":[0.24,0.88,0.38]},
            {"id":"quantum","keyRu":"Терраса Квантовых Руин","keyEn":"Quantum Ruins Terrace","subRu":"Квантовые","subEn":"Quantum","x":1590.0,"y":22.0,"z":-300.0,"yaw":90.0,"radius":110.0,"isPortal":false,"accent":[0.96,0.76,0.24]},
            {"id":"mosaic","keyRu":"Хрустальная Вершина Мозаики","keyEn":"Mosaic Crystal Summit","subRu":"Мозаика","subEn":"Mosaic","x":1450.0,"y":48.0,"z":-80.0,"yaw":180.0,"radius":100.0,"isPortal":false,"accent":[0.84,0.46,0.96]},
            {"id":"quicksilver","keyRu":"Каньонный Трек Ртути","keyEn":"Quicksilver Canyon Circuit","subRu":"Ртутный","subEn":"Quicksilver","x":1580.0,"y":14.0,"z":-120.0,"yaw":210.0,"radius":115.0,"isPortal":false,"accent":[0.34,0.82,0.98]},
            {"id":"cove","keyRu":"Duplicate","keyEn":"Duplicate","x":0,"y":0,"z":0}
          ],
          "map_nodes": [
            {"id":"node_north","nameRu":"Узел карты: Север","nameEn":"Map Node: North","x":1560.0,"y":43.2,"z":-147.5,"unlocked":false,"sector":"north"},
            {"id":"node_south","nameRu":"Узел карты: Юг","nameEn":"Map Node: South","x":1560.0,"y":1.5,"z":-340.0,"unlocked":true,"sector":"south"},
            {"id":"node_south","nameRu":"Dup","nameEn":"Dup","x":0,"y":0,"z":0,"unlocked":false}
          ],
          "minimap_grid": {{g}},
          "minimap_min_y": -20.0,
          "minimap_max_y": 56.0,
          "minimap_heights": [{{string.Join(",", heights)}}]
        }
        """;

        var snap = ClassicIslandPolicy.ParseDestinationsJson(sampleJson);
        C(snap != null && snap.Enabled && snap.Built && snap.HostSceneGroup == "ConservatoryFields" &&
          MathF.Abs(snap.OriginX - 1450f) < 0.01f && MathF.Abs(snap.OriginZ - (-220f)) < 0.01f &&
          MathF.Abs(snap.IslandRadius - 320f) < 0.01f && MathF.Abs(snap.PortalX - 595f) < 0.01f &&
          snap.HasGrid && snap.GridSize == g && snap.Heights.Length == g * g,
          "full ClassicSlimes v1.4.0 JSON payload parses origin, radius, portal, active biome and height grid");

        C(snap != null && snap.Destinations.Select(d => d.Id).SequenceEqual(
            new[] { "portal", "cove", "rad", "quantum", "mosaic", "quicksilver", "glitch" }),
          "destinations deduplicate cleanly and sort in canonical portal + 6 biomes order");

        C(snap != null && snap.MapNodes.Select(n => n.Id).SequenceEqual(new[] { "node_south", "node_north" }) &&
          snap.MapNodes[0].Unlocked && !snap.MapNodes[1].Unlocked &&
          ClassicIslandPolicy.CountUnlockedNodes(snap) == 1 &&
          ClassicIslandPolicy.IsMapNodeStateKey("ci-node:node_south") &&
          ClassicIslandPolicy.MapNodeIdFromStateKey("ci-node:node_south") == "node_south" &&
          ClassicIslandPolicy.FallbackDestForNode("node_north") == "mosaic" &&
          ClassicIslandPolicy.FallbackDestForNode("node_south") == "cove",
          "Classic Island map_nodes deduplicate, sort South/North, track unlocked state, and expose clean state keys");

        // Array-only legacy/fallback JSON support.
        var arrSnap = ClassicIslandPolicy.ParseDestinationsJson(
            "[{\"id\":\"cove\",\"keyRu\":\"Бухта Прибытия\",\"keyEn\":\"Arrival Cove\",\"x\":1450,\"y\":5,\"z\":-400,\"color\":\"#f2c76b\"}]");
        C(arrSnap != null && arrSnap.Destinations.Count == 1 && arrSnap.Destinations[0].Id == "cove" &&
          arrSnap.Destinations[0].AccentR > 0.9f,
          "bare JSON array and hex accent fallback parse cleanly");

        // 3. Spatial proximity & active biome resolution.
        C(ClassicIslandPolicy.IsNearIsland(snap, 1450f, -220f) &&
          ClassicIslandPolicy.IsNearIsland(snap, 1450f + 379f, -220f) &&
          !ClassicIslandPolicy.IsNearIsland(snap, 1450f + 381f, -220f) &&
          !ClassicIslandPolicy.IsNearIsland(snap, 595f, 310f) &&
          !ClassicIslandPolicy.IsNearIsland(snap, float.NaN, -220f),
          "island proximity honors WorldRadius + 60 m and rejects Conservatory and NaN");

        var explicitBiome = ClassicIslandPolicy.ResolveBiome(snap, 1450f, -420f, "rad");
        var spatialBiome = ClassicIslandPolicy.ResolveBiome(snap, 1590f, -300f, "");
        var offIsland = ClassicIslandPolicy.ResolveBiome(
            new ClassicIslandPolicy.Snapshot { OriginX = 1450f, OriginZ = -220f, IslandRadius = 320f, ActiveBiome = "" },
            595f, 310f, "");
        C(explicitBiome?.Id == "rad" && spatialBiome?.Id == "quantum" && offIsland == null,
          "biome resolution prefers explicit ActiveBiomeId, falls back spatially on-island, and returns null off-island");

        // 4. Minimap world-to-UV affine mapping, height sampling, contour rasterization & circular disc crop.
        var affine = ClassicIslandPolicy.IslandAffine(snap);
        C(affine.Valid &&
          Math.Abs(affine.U(1450.0 - 320.0, -220.0)) < 1e-6 &&
          Math.Abs(affine.U(1450.0 + 320.0, -220.0) - 1.0) < 1e-6 &&
          Math.Abs(affine.U(1450.0, -220.0) - 0.5) < 1e-6 &&
          Math.Abs(affine.V(1450.0, -220.0 - 320.0)) < 1e-6 &&
          Math.Abs(affine.V(1450.0, -220.0 + 320.0) - 1.0) < 1e-6,
          "island affine maps WorldOrigin +/- WorldRadius to exact [0, 1] UVs");

        float centerH = ClassicIslandPolicy.SampleHeightUv(snap, 0.5, 0.5);
        float edgeH = ClassicIslandPolicy.SampleHeightUv(snap, 0.0, 0.0);
        C(centerH > 35f && edgeH < 0f,
          "bilinear height sampling reads high summit center and underwater ocean margin");

        var terrainPixels = ClassicIslandPolicy.RenderIslandMap(snap, 64, false);
        var radarPixels = ClassicIslandPolicy.RenderIslandMap(snap, 64, true);
        uint cornerPix = terrainPixels[0];
        uint centerPix = terrainPixels[32 * 64 + 32];
        C(terrainPixels.Length == 64 * 64 && radarPixels.Length == 64 * 64 &&
          cornerPix != centerPix && (cornerPix >> 24) == 255 && (centerPix >> 24) == 255,
          "island contour rasterizer produces distinct ocean and elevated land pixels in terrain and radar styles");

        var noGridSnap = ClassicIslandPolicy.ParseDestinationsJson(
            "{\"enabled\":true,\"built\":true,\"island_radius\":320,\"world_origin\":[1450,0,-220],\"destinations\":[{\"id\":\"mosaic\",\"x\":1450,\"y\":45,\"z\":-220,\"radius\":90}]}");
        var synthPixels = ClassicIslandPolicy.RenderIslandMap(noGridSnap, 32, false);
        C(synthPixels.Length == 32 * 32 && synthPixels[0] != synthPixels[16 * 32 + 16],
          "grid-less fallback still renders a visible island elevation silhouette");

        var disc = new uint[64 * 64];
        var layer = new M27MiniMapPolicy.Source(terrainPixels, 64, 64, affine);
        M27MiniMapPolicy.ComposeLayers(new[] { layer }, 1450.0, -220.0, 4.0, disc, 64, M27MiniMapPolicy.Pack(13, 31, 36, 255), 1f);
        C((disc[0] >> 24) == 0 && (disc[32 * 64 + 32] >> 24) > 200,
          "Classic Island map composes cleanly into circularly masked minimap disc via M27MiniMapPolicy");

        // 5. 9-language localization parity & zero Cyrillic leaks across all 8 Loc*.tsv tables.
        string[] locFiles =
        {
            "LocEnglish.tsv", "LocFrench.tsv", "LocGerman.tsv", "LocSpanish.tsv",
            "LocChinese.tsv", "LocJapanese.tsv", "LocKorean.tsv", "LocPortuguese.tsv"
        };
        string[] requiredKeys =
        {
            "Остров Классики", "Остров Классики…", "ОСТРОВ КЛАССИКИ",
            "Древний портал (Оранжерея)", "Бухта Прибытия", "Изумрудная Рад-Низина",
            "Терраса Квантовых Руин", "Хрустальная Вершина Мозаики", "Каньонный Трек Ртути", "Аномальный Грот Глитча",
            "Входной портал на Остров Классики в Оранжерее", "Обратный портал и солнечная бухта",
            "Радиоактивные слаймы и грядки Ока-оки", "Квантовые слаймы и рощи фазовых лимонов",
            "Мозаичные слаймы и серебряный пастернак", "Ртутные слаймы и ворота ускорения", "Глючные слаймы и базальтовый разлом",
            "Сейчас на Острове", "Остров построен · портал открыт в Оранжерее", "Древний портал активен в Оранжерее",
            "Карта →", "Быстрый телепорт", "точек", "нажмите для телепорта",
            "Нажмите на маркер биома на карте или кнопку справа для безопасного телепорта.",
            "Выберите точку справа или на карте острова.", "Остров Классики · открыть быстрый телепорт",
            "Дождитесь завершения текущего телепорта.", "Остров Классики сейчас недоступен.",
            "Остров Классики: телепорт → ", "Остров Классики: не удалось выполнить телепорт.", "Остров Классики: ошибка телепорта (",
            "Узел карты: Остров Классики (Юг)", "Узел карты: Остров Классики (Север)", "Узел карты: Остров Классики",
            "Узел карты Острова Классики · откройте клавишей E на острове, чтобы снять туман на карте (M).",
            "Узлы: ", "узел открыт", "узел не открыт"
        };
        var requiredSet = new HashSet<string>(requiredKeys, StringComparer.Ordinal);
        var cyrillic = new Regex("[\u0400-\u04FF]");
        List<string> enKeys = null;
        bool allParity = true, allKeysPresent = true, zeroClassicCyrillic = true;
        foreach (string fname in locFiles)
        {
            var rows = R(fname).Split('\n').Where(l => l.Length > 0 && l[0] != '#').ToList();
            var keys = new List<string>(rows.Count);
            var keySet = new HashSet<string>(StringComparer.Ordinal);
            foreach (string row in rows)
            {
                int tab = row.IndexOf('\t');
                if (tab <= 0) { allParity = false; continue; }
                string k = row.Substring(0, tab), v = row.Substring(tab + 1);
                keys.Add(k);
                keySet.Add(k);
                if (requiredSet.Contains(k) && (string.IsNullOrEmpty(v) || cyrillic.IsMatch(v)))
                    zeroClassicCyrillic = false;
            }
            if (enKeys == null) enKeys = keys;
            else if (!keys.SequenceEqual(enKeys)) allParity = false;
            foreach (string rk in requiredKeys)
                if (!keySet.Contains(rk)) allKeysPresent = false;
        }
        C(allParity && allKeysPresent && zeroClassicCyrillic,
          "all 8 non-Russian Loc*.tsv tables share exact key sequence, contain all 39 Classic Island keys, and have 0 Cyrillic leaks");

        // 6. Split-mod safety, reflection-only contract, co-op gates & UI/Minimap/Compass wiring.
        string bridge = R("ClassicIslandBridge.cs");
        string ui = R("ClassicIslandUi.cs");
        string mini = R("MiniMapUi.cs");
        string compass = R("M27CompassMarkers.cs");
        string atlas = R("AtlasUi.cs");
        string explorer = R("ExplorerUi.cs");
        string tkUi = R("ToolkitUi.cs");
        string tkMod = R("ToolkitMod.cs");
        string conv = R("ConvenienceTools.cs");
        string mapTools = R("MapTools.cs");
        string mapProgress = R("MapProgress.cs");

        C(bridge.Contains("internal static class ClassicIslandBridge") &&
          !tkMod.Contains("ClassicIslandBridge ") &&
          bridge.Contains("\"ClassicSlimes.ClassicIsland\"") &&
          bridge.Contains("\"ClassicSlimes.ClassicIslandMap\"") &&
          bridge.Contains("\"GetDestinationsJson\"") &&
          bridge.Contains("\"TeleportPlayerTo\"") &&
          bridge.Contains("\"IsNodeUnlocked\""),
          "ClassicIslandBridge is static (split-mod safe) and binds ClassicIsland + optional ClassicIslandMap via reflection");

        string csprojCt = R("CreatorToolkit.csproj");
        string csprojMap = File.ReadAllText(Path.Combine(root, "src", "slimemap", "SlimeMap.csproj"));
        string csprojFps = File.ReadAllText(Path.Combine(root, "src", "slimefps", "SlimeFPS.csproj"));
        C(!csprojCt.Contains("ClassicSlimes", StringComparison.OrdinalIgnoreCase) &&
          !csprojMap.Contains("ClassicSlimes", StringComparison.OrdinalIgnoreCase) &&
          !csprojFps.Contains("ClassicSlimes", StringComparison.OrdinalIgnoreCase),
          "none of CreatorToolkit, SlimeMap or SlimeFPS has a compile-time ClassicSlimes dependency");

        C(MultiplayerPolicy.Classify("classic island teleport") == CoopKind.Cheat &&
          MultiplayerPolicy.Known("classic island teleport") &&
          MultiplayerPolicy.Classify("classic island from map") == CoopKind.Free &&
          MultiplayerPolicy.Known("classic island from map"),
          "Classic Island teleport is co-op cheat-gated and UI navigation is free");

        C(ui.Contains("Queue(\"classic island teleport\"") &&
          !ui.Contains("ClassicIslandBridge.IsNodeUnlocked(") &&
          !bridge.Contains("app.Notify(\"") &&
          bridge.Contains("app.Notify(Loc.T(\"Остров Классики: телепорт → \")") &&
          bridge.Contains("Math.Abs(_snapshot.OriginY - parsed.OriginY)") &&
          bridge.Contains("app.Map?.Busy == true") &&
          mapTools.Contains("ClassicIslandBridge.Tick();") &&
          mapTools.Contains("ClassicIslandBridge.Reset();") &&
          mapTools.Contains("SyncClassicIslandMapNodes();") &&
          mapTools.Contains("ClassicIslandBridge.TryTeleportToMapNode(") &&
          mapProgress.Contains("ClassicIslandPolicy.IsMapNodeStateKey(") &&
          mini.Contains("ClassicIslandBridge.TryGetMiniMapDisc(") &&
          mini.Contains("DrawMiniMapClassicIslandPins(") &&
          compass.Contains("OfferClassicIsland(group,origin,range);") &&
          atlas.Contains("DrawAtlasClassicIslandCard(rect);") &&
          explorer.Contains("ClassicIslandPage(width,height);") &&
          tkUi.Contains("\"Остров Классики…\"") &&
          conv.Contains("ClassicIslandBridge.TryGetActiveBiomeTitle("),
          "MapTools, MapProgress, Minimap, Compass, Atlas, Explorer, World, and Info HUD all wire ClassicIslandBridge + Map Nodes cleanly with localized Notify and zero OnGUI reflection");
    }
}
