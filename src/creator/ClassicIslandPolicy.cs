using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace CreatorToolkit;

// Pure policy for ClassicSlimes v1.4.0+ Classic Island integration:
// JSON snapshot parsing, canonical localization keys, spatial proximity / biome lookup,
// world-to-UV affine mapping, and procedural topographic contour rasterization for the minimap.
// Zero Unity, MelonLoader or IL2CPP dependencies — unit-tested offline.
internal static class ClassicIslandPolicy
{
    internal const string DefaultHostSceneGroup = "ConservatoryFields";
    internal const string MapNodeStatePrefix = "ci-node:";
    internal const string MapNodeIdPrefix = "ci-mapnode-";
    internal const float ProximityMargin = 60f;
    internal const float ConservatoryPortalCompassMaxRange = 320f;
    internal const int MaxGridSize = 256;
    internal const int MaxDestinations = 32;
    internal const int MaxMapNodes = 16;
    internal const int MapTextureSize = 384;

    internal sealed class MapNode
    {
        internal string Id = "";
        internal string NameRu = "";
        internal string NameEn = "";
        internal string Sector = "";
        internal float X, Y, Z;
        internal bool Unlocked;
    }

    internal sealed class Destination
    {
        internal string Id = "";
        internal string KeyRu = "";
        internal string KeyEn = "";
        internal string SubRu = "";
        internal string SubEn = "";
        internal float X, Y, Z, Yaw, Radius;
        internal bool IsPortal;
        internal float AccentR = 0.22f, AccentG = 0.88f, AccentB = 0.78f;
    }

    internal sealed class Snapshot
    {
        internal int Version = 1;
        internal bool Enabled;
        internal bool Built;
        internal string HostSceneGroup = DefaultHostSceneGroup;
        internal float OriginX, OriginY, OriginZ;
        internal float IslandRadius;
        internal float PortalX, PortalY, PortalZ;
        internal float PortalLandingX, PortalLandingY, PortalLandingZ;
        internal float PortalYaw;
        internal string ActiveBiome = "";
        internal readonly List<Destination> Destinations = new();
        internal readonly List<MapNode> MapNodes = new();
        internal int GridSize;
        internal float MinY = -20f;
        internal float MaxY = 56f;
        internal float[] Heights = Array.Empty<float>();

        internal bool HasGrid =>
            GridSize >= 4 && GridSize <= MaxGridSize &&
            Heights != null && Heights.Length >= GridSize * GridSize &&
            float.IsFinite(IslandRadius) && IslandRadius > 1f;

        internal bool HasOrigin =>
            float.IsFinite(OriginX) && float.IsFinite(OriginZ) &&
            float.IsFinite(IslandRadius) && IslandRadius > 1f;
    }

    internal static int MapNodeOrder(string id) => (id ?? "").ToLowerInvariant() switch
    {
        "node_south" or "south" => 0,
        "node_north" or "north" => 1,
        _ => 10,
    };

    internal static string CanonicalMapNodeTitleRu(string id) => (id ?? "").ToLowerInvariant() switch
    {
        "node_south" or "south" => "Узел карты: Остров Классики (Юг)",
        "node_north" or "north" => "Узел карты: Остров Классики (Север)",
        _ => "",
    };

    internal static string MapNodeTitleKeyFor(MapNode n, bool russian)
    {
        if (n == null) return "Узел карты: Остров Классики";
        string canonical = CanonicalMapNodeTitleRu(n.Id);
        if (canonical.Length > 0) return canonical;
        string pick = russian ? n.NameRu : n.NameEn;
        if (string.IsNullOrWhiteSpace(pick)) pick = russian ? n.NameEn : n.NameRu;
        return string.IsNullOrWhiteSpace(pick) ? "Узел карты: Остров Классики" : pick.Trim();
    }

    internal static bool IsMapNodeStateKey(string stateKey) =>
        !string.IsNullOrEmpty(stateKey) && stateKey.StartsWith(MapNodeStatePrefix, StringComparison.Ordinal);

    internal static string MapNodeIdFromStateKey(string stateKey) =>
        IsMapNodeStateKey(stateKey) ? stateKey.Substring(MapNodeStatePrefix.Length) : "";

    internal static string FallbackDestForNode(string nodeId) =>
        (nodeId ?? "").IndexOf("north", StringComparison.OrdinalIgnoreCase) >= 0 ? "mosaic" : "cove";

    internal static MapNode FindMapNode(Snapshot snap, string id)
    {
        if (snap == null || string.IsNullOrWhiteSpace(id)) return null;
        string want = id.Trim();
        for (int i = 0; i < snap.MapNodes.Count; i++)
            if (string.Equals(snap.MapNodes[i].Id, want, StringComparison.OrdinalIgnoreCase))
                return snap.MapNodes[i];
        return null;
    }

    internal static int CountUnlockedNodes(Snapshot snap)
    {
        if (snap == null) return 0;
        int n = 0;
        for (int i = 0; i < snap.MapNodes.Count; i++)
            if (snap.MapNodes[i].Unlocked) n++;
        return n;
    }

    internal static int DestinationOrder(string id) => (id ?? "").ToLowerInvariant() switch
    {
        "portal" => 0,
        "cove" => 1,
        "rad" => 2,
        "quantum" => 3,
        "mosaic" => 4,
        "quicksilver" => 5,
        "glitch" => 6,
        _ => 10,
    };

    // Canonical Russian keys present in all 9 Loc tables so known Classic Island destinations
    // translate cleanly across RU/EN/FR/DE/ES/ZH/JA/KO/PT with zero Cyrillic leaks.
    internal static string CanonicalTitleRu(string id) => (id ?? "").ToLowerInvariant() switch
    {
        "portal" => "Древний портал (Оранжерея)",
        "cove" => "Бухта Прибытия",
        "rad" => "Изумрудная Рад-Низина",
        "quantum" => "Терраса Квантовых Руин",
        "mosaic" => "Хрустальная Вершина Мозаики",
        "quicksilver" => "Каньонный Трек Ртути",
        "glitch" => "Аномальный Грот Глитча",
        _ => "",
    };

    internal static string CanonicalSubRu(string id) => (id ?? "").ToLowerInvariant() switch
    {
        "portal" => "Входной портал на Остров Классики в Оранжерее",
        "cove" => "Обратный портал и солнечная бухта",
        "rad" => "Радиоактивные слаймы и грядки Ока-оки",
        "quantum" => "Квантовые слаймы и рощи фазовых лимонов",
        "mosaic" => "Мозаичные слаймы и серебряный пастернак",
        "quicksilver" => "Ртутные слаймы и ворота ускорения",
        "glitch" => "Глючные слаймы и базальтовый разлом",
        _ => "",
    };

    internal static string ShortBadge(string id) => (id ?? "").ToLowerInvariant() switch
    {
        "portal" => "P",
        "cove" => "C",
        "rad" => "R",
        "quantum" => "Q",
        "mosaic" => "M",
        "quicksilver" => "S",
        "glitch" => "G",
        _ => "•",
    };

    internal static (float R, float G, float B) DefaultAccent(string id) => (id ?? "").ToLowerInvariant() switch
    {
        "portal" => (0.20f, 0.88f, 0.78f),
        "cove" => (0.95f, 0.78f, 0.42f),
        "rad" => (0.24f, 0.88f, 0.38f),
        "quantum" => (0.96f, 0.76f, 0.24f),
        "mosaic" => (0.84f, 0.46f, 0.96f),
        "quicksilver" => (0.34f, 0.82f, 0.98f),
        "glitch" => (0.98f, 0.30f, 0.68f),
        _ => (0.22f, 0.88f, 0.78f),
    };

    // Chooses a localization-ready Russian key for known destinations (translated by Loc.T for all 9 languages)
    // and falls back to ClassicSlimes' own KeyRu / KeyEn for any future custom biome.
    internal static string TitleKeyFor(Destination d, bool russian)
    {
        if (d == null) return "";
        string canonical = CanonicalTitleRu(d.Id);
        if (canonical.Length > 0) return canonical;
        string pick = russian ? d.KeyRu : d.KeyEn;
        if (string.IsNullOrWhiteSpace(pick)) pick = russian ? d.KeyEn : d.KeyRu;
        return string.IsNullOrWhiteSpace(pick) ? d.Id : pick.Trim();
    }

    internal static string SubKeyFor(Destination d, bool russian)
    {
        if (d == null) return "";
        string canonical = CanonicalSubRu(d.Id);
        if (canonical.Length > 0) return canonical;
        string pick = russian ? d.SubRu : d.SubEn;
        if (string.IsNullOrWhiteSpace(pick)) pick = russian ? d.SubEn : d.SubRu;
        return string.IsNullOrWhiteSpace(pick) ? "" : pick.Trim();
    }

    internal static bool IsNearIsland(float px, float pz, float ox, float oz, float radius, float margin = ProximityMargin)
    {
        if (!float.IsFinite(px) || !float.IsFinite(pz) || !float.IsFinite(ox) || !float.IsFinite(oz) ||
            !float.IsFinite(radius) || !(radius > 1f) || !float.IsFinite(margin) || margin < 0f)
            return false;
        double dx = (double)px - ox;
        double dz = (double)pz - oz;
        double limit = (double)radius + margin;
        return dx * dx + dz * dz <= limit * limit;
    }

    internal static bool IsNearIsland(Snapshot snap, float px, float pz, float margin = ProximityMargin) =>
        snap != null && snap.HasOrigin && IsNearIsland(px, pz, snap.OriginX, snap.OriginZ, snap.IslandRadius, margin);

    internal static Destination FindById(Snapshot snap, string id)
    {
        if (snap == null || string.IsNullOrWhiteSpace(id)) return null;
        string want = id.Trim();
        for (int i = 0; i < snap.Destinations.Count; i++)
            if (string.Equals(snap.Destinations[i].Id, want, StringComparison.OrdinalIgnoreCase))
                return snap.Destinations[i];
        return null;
    }

    // Resolves Beatrix's active Classic Island biome while within WorldRadius + 60 m.
    // Prefers explicit activeBiomeId when non-empty; falls back spatially on-island (and to snap.ActiveBiome only if activeBiomeId is null).
    internal static Destination ResolveBiome(Snapshot snap, float px, float pz, string activeBiomeId = null)
    {
        if (snap == null || snap.Destinations.Count == 0) return null;
        if (!IsNearIsland(snap, px, pz)) return null;
        string id = activeBiomeId != null ? activeBiomeId : snap.ActiveBiome;
        if (!string.IsNullOrWhiteSpace(id))
        {
            var named = FindById(snap, id);
            if (named != null && !named.IsPortal) return named;
        }
        Destination bestInside = null;
        double bestInsideDist = double.MaxValue;
        Destination bestAny = null;
        double bestAnyDist = double.MaxValue;
        for (int i = 0; i < snap.Destinations.Count; i++)
        {
            var d = snap.Destinations[i];
            if (d == null || d.IsPortal || string.Equals(d.Id, "portal", StringComparison.OrdinalIgnoreCase)) continue;
            double dx = (double)px - d.X, dz = (double)pz - d.Z;
            double dist2 = dx * dx + dz * dz;
            if (d.Radius > 1f && dist2 <= (double)d.Radius * d.Radius && dist2 < bestInsideDist)
            {
                bestInsideDist = dist2;
                bestInside = d;
            }
            if (dist2 < bestAnyDist)
            {
                bestAnyDist = dist2;
                bestAny = d;
            }
        }
        return bestInside ?? bestAny;
    }

    internal static Snapshot ParseDestinationsJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > 2 * 1024 * 1024) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var snap = new Snapshot();
            if (root.ValueKind == JsonValueKind.Array)
            {
                snap.Enabled = true;
                snap.Built = true;
                ParseDestinationsArray(root, snap.Destinations);
                SortDestinations(snap.Destinations);
                return snap.Destinations.Count > 0 ? snap : null;
            }
            if (root.ValueKind != JsonValueKind.Object) return null;

            snap.Version = ReadInt(root, 1, "version");
            snap.Enabled = ReadBool(root, true, "enabled", "isIslandEnabled", "island_enabled");
            snap.Built = ReadBool(root, true, "built", "isIslandBuilt", "island_built");
            snap.HostSceneGroup = ReadString(root, DefaultHostSceneGroup, "hostSceneGroup", "host_scene_group");
            if (string.IsNullOrWhiteSpace(snap.HostSceneGroup)) snap.HostSceneGroup = DefaultHostSceneGroup;

            snap.IslandRadius = ReadFloat(root, 0f, "island_radius", "islandRadius", "world_radius", "worldRadius");
            if (!TryReadVec3(root, out snap.OriginX, out snap.OriginY, out snap.OriginZ, "world_origin", "worldOrigin", "origin"))
            {
                snap.OriginX = ReadFloat(root, 0f, "originX", "origin_x");
                snap.OriginY = ReadFloat(root, 0f, "originY", "origin_y");
                snap.OriginZ = ReadFloat(root, 0f, "originZ", "origin_z");
            }
            TryReadVec3(root, out snap.PortalX, out snap.PortalY, out snap.PortalZ, "portal_pos", "portalPos", "conservatory_portal_pos");
            TryReadVec3(root, out snap.PortalLandingX, out snap.PortalLandingY, out snap.PortalLandingZ, "portal_landing", "portalLanding", "conservatory_portal_landing");
            snap.PortalYaw = ReadFloat(root, 0f, "portal_yaw", "portalYaw");
            snap.ActiveBiome = ReadString(root, "", "active_biome", "activeBiome");

            if (TryGetProperty(root, out var destEl, "destinations", "biomes", "points") && destEl.ValueKind == JsonValueKind.Array)
                ParseDestinationsArray(destEl, snap.Destinations);
            SortDestinations(snap.Destinations);

            if (TryGetProperty(root, out var nodesEl, "map_nodes", "mapNodes", "nodes") && nodesEl.ValueKind == JsonValueKind.Array)
                ParseMapNodesArray(nodesEl, snap.MapNodes);
            SortMapNodes(snap.MapNodes);

            snap.GridSize = ReadInt(root, 0, "minimap_grid", "minimapGrid", "grid_size", "gridSize");
            snap.MinY = ReadFloat(root, -20f, "minimap_min_y", "minimapMinY", "min_y", "minY");
            snap.MaxY = ReadFloat(root, 56f, "minimap_max_y", "minimapMaxY", "max_y", "maxY");
            if (!(snap.MaxY > snap.MinY)) { snap.MinY = -20f; snap.MaxY = 56f; }

            if (TryGetProperty(root, out var heightsEl, "minimap_heights", "minimapHeights", "heights") && heightsEl.ValueKind == JsonValueKind.Array)
            {
                int len = heightsEl.GetArrayLength();
                int inferred = snap.GridSize > 0 ? snap.GridSize : (int)Math.Round(Math.Sqrt(len));
                if (inferred >= 4 && inferred <= MaxGridSize && len >= inferred * inferred)
                {
                    int total = inferred * inferred;
                    var arr = new float[total];
                    int i = 0;
                    foreach (var item in heightsEl.EnumerateArray())
                    {
                        if (i >= total) break;
                        float h = item.ValueKind == JsonValueKind.Number && item.TryGetSingle(out float v) && float.IsFinite(v) ? v : -20f;
                        arr[i++] = h;
                    }
                    if (i == total)
                    {
                        snap.GridSize = inferred;
                        snap.Heights = arr;
                    }
                }
            }
            return snap;
        }
        catch
        {
            return null;
        }
    }

    private static void ParseDestinationsArray(JsonElement array, List<Destination> target)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in array.EnumerateArray())
        {
            if (target.Count >= MaxDestinations) break;
            if (item.ValueKind != JsonValueKind.Object) continue;
            string id = ReadString(item, "", "id", "key").Trim();
            if (id.Length == 0 || !seen.Add(id)) continue;
            float x = ReadFloat(item, float.NaN, "x");
            float y = ReadFloat(item, 0f, "y");
            float z = ReadFloat(item, float.NaN, "z");
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) continue;
            var defAccent = DefaultAccent(id);
            float r = defAccent.R, g = defAccent.G, b = defAccent.B;
            if (!TryReadAccent(item, out r, out g, out b)) { r = defAccent.R; g = defAccent.G; b = defAccent.B; }
            var dest = new Destination
            {
                Id = id,
                KeyRu = ReadString(item, "", "keyRu", "key_ru", "titleRu", "title_ru", "nameRu"),
                KeyEn = ReadString(item, "", "keyEn", "key_en", "titleEn", "title_en", "nameEn", "name"),
                SubRu = ReadString(item, "", "subRu", "sub_ru"),
                SubEn = ReadString(item, "", "subEn", "sub_en"),
                X = x,
                Y = y,
                Z = z,
                Yaw = ReadFloat(item, 0f, "yaw"),
                Radius = Math.Max(0f, ReadFloat(item, 48f, "radius")),
                IsPortal = ReadBool(item, string.Equals(id, "portal", StringComparison.OrdinalIgnoreCase), "isPortal", "is_portal"),
                AccentR = r,
                AccentG = g,
                AccentB = b,
            };
            target.Add(dest);
        }
    }

    private static void SortDestinations(List<Destination> list)
    {
        list.Sort((a, b) =>
        {
            int oa = DestinationOrder(a.Id), ob = DestinationOrder(b.Id);
            return oa != ob ? oa.CompareTo(ob) : string.CompareOrdinal(a.Id, b.Id);
        });
    }

    private static void ParseMapNodesArray(JsonElement array, List<MapNode> target)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in array.EnumerateArray())
        {
            if (target.Count >= MaxMapNodes) break;
            if (item.ValueKind != JsonValueKind.Object) continue;
            string id = ReadString(item, "", "id", "key").Trim();
            if (id.Length == 0 || !seen.Add(id)) continue;
            float x = ReadFloat(item, float.NaN, "x");
            float y = ReadFloat(item, 0f, "y");
            float z = ReadFloat(item, float.NaN, "z");
            if ((!float.IsFinite(x) || !float.IsFinite(z)) &&
                TryReadVec3(item, out float vx, out float vy, out float vz, "pos", "position"))
            { x = vx; y = vy; z = vz; }
            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) continue;
            target.Add(new MapNode
            {
                Id = id,
                NameRu = ReadString(item, "", "nameRu", "name_ru", "keyRu", "key_ru", "titleRu", "title_ru"),
                NameEn = ReadString(item, "", "nameEn", "name_en", "keyEn", "key_en", "titleEn", "title_en", "name"),
                Sector = ReadString(item, "", "sector", "biome"),
                X = x,
                Y = y,
                Z = z,
                Unlocked = ReadBool(item, false, "unlocked", "isUnlocked", "is_unlocked", "activated"),
            });
        }
    }

    private static void SortMapNodes(List<MapNode> list)
    {
        list.Sort((a, b) =>
        {
            int oa = MapNodeOrder(a.Id), ob = MapNodeOrder(b.Id);
            return oa != ob ? oa.CompareTo(ob) : string.CompareOrdinal(a.Id, b.Id);
        });
    }

    // World (x, z) -> island map UV (u, v) in [0, 1]^2 matching M27MiniMapPolicy.ComposeLayers.
    internal static M27MiniMapPolicy.Affine IslandAffine(float originX, float originZ, float islandRadius)
    {
        if (!float.IsFinite(originX) || !float.IsFinite(originZ) || !float.IsFinite(islandRadius) || !(islandRadius > 1f))
            return default;
        double inv = 1.0 / (2.0 * islandRadius);
        return new M27MiniMapPolicy.Affine(
            inv, 0.0, 0.5 - originX * inv,
            0.0, inv, 0.5 - originZ * inv);
    }

    internal static M27MiniMapPolicy.Affine IslandAffine(Snapshot snap) =>
        snap == null ? default : IslandAffine(snap.OriginX, snap.OriginZ, snap.IslandRadius);

    // Bilinear height sample at normalized island UV (u, v) in [0, 1]^2 (v=0 South/-Z, v=1 North/+Z).
    internal static float SampleHeightUv(Snapshot snap, double u, double v)
    {
        if (snap == null || !snap.HasGrid) return -10f;
        int n = snap.GridSize;
        double fx = Math.Clamp(u, 0.0, 1.0) * (n - 1);
        double fz = Math.Clamp(v, 0.0, 1.0) * (n - 1);
        int x0 = Math.Min((int)Math.Floor(fx), n - 1);
        int z0 = Math.Min((int)Math.Floor(fz), n - 1);
        int x1 = Math.Min(x0 + 1, n - 1);
        int z1 = Math.Min(z0 + 1, n - 1);
        double tx = fx - x0, tz = fz - z0;
        var h = snap.Heights;
        double h00 = h[z0 * n + x0], h10 = h[z0 * n + x1];
        double h01 = h[z1 * n + x0], h11 = h[z1 * n + x1];
        double a = h00 + (h10 - h00) * tx;
        double b = h01 + (h11 - h01) * tx;
        return (float)(a + (b - a) * tz);
    }

    // Fallback synthetic elevation when a build omits minimap_heights (still renders an island silhouette).
    private static float SyntheticHeightWorld(Snapshot snap, double wx, double wz)
    {
        double dx0 = wx - snap.OriginX, dz0 = wz - snap.OriginZ;
        double rNorm = Math.Sqrt(dx0 * dx0 + dz0 * dz0) / Math.Max(1.0, snap.IslandRadius);
        double baseH = rNorm < 0.88 ? (1.0 - rNorm / 0.88) * 26.0 : -8.0;
        for (int i = 0; i < snap.Destinations.Count; i++)
        {
            var d = snap.Destinations[i];
            if (d.IsPortal) continue;
            double dx = wx - d.X, dz = wz - d.Z;
            double rad = Math.Max(45.0, d.Radius > 1f ? d.Radius : 65.0);
            double t = Math.Exp(-(dx * dx + dz * dz) / (rad * rad * 1.35));
            baseH = Math.Max(baseH, (d.Y - snap.OriginY) * t);
        }
        return (float)baseH;
    }

    // Rasterizes the Classic Island topographic elevation + coastline contour + biome tint map into
    // a north-up RGBA32 buffer (row 0 = South, row size-1 = North) ready for M27MiniMapPolicy.ComposeLayers
    // and direct preview rendering in the Classic Island tab.
    internal static uint[] RenderIslandMap(Snapshot snap, int size = MapTextureSize, bool radarStyle = false)
    {
        int s = Math.Clamp(size, 32, 512);
        var pixels = new uint[s * s];
        if (snap == null || !snap.HasOrigin)
        {
            uint fill = radarStyle ? M27MiniMapPolicy.Pack(20, 32, 40, 255) : M27MiniMapPolicy.Pack(16, 56, 74, 255);
            Array.Fill(pixels, fill);
            return pixels;
        }
        bool hasGrid = snap.HasGrid;
        double span = 2.0 * snap.IslandRadius;
        double minX = snap.OriginX - snap.IslandRadius;
        double minZ = snap.OriginZ - snap.IslandRadius;
        // Auto-detect whether minimap_heights are local-Y (0 = sea level) or world-Y (OriginY = sea level).
        float seaLevel = 0f;
        if (hasGrid && Math.Abs(snap.OriginY) > 1.5f)
        {
            var refDest = FindById(snap, "cove") ?? snap.Destinations.Find(d => !d.IsPortal);
            if (refDest != null)
            {
                double ru = (refDest.X - minX) / span, rv = (refDest.Z - minZ) / span;
                float sampled = SampleHeightUv(snap, ru, rv);
                float errWorld = MathF.Abs(sampled - refDest.Y);
                float errLocal = MathF.Abs(sampled - (refDest.Y - snap.OriginY));
                if (errWorld + 1.5f < errLocal) seaLevel = snap.OriginY;
            }
        }
        float relMaxY = Math.Max(20f, snap.MaxY - seaLevel);
        var hField = new float[s * s];
        for (int py = 0; py < s; py++)
        {
            double v = (py + 0.5) / s;
            double wz = minZ + v * span;
            for (int px = 0; px < s; px++)
            {
                double u = (px + 0.5) / s;
                hField[py * s + px] = hasGrid ? SampleHeightUv(snap, u, v) - seaLevel : SyntheticHeightWorld(snap, minX + u * span, wz);
            }
        }
        double metresPerPx = span / s;
        const float contourStep = 8f;
        for (int py = 0; py < s; py++)
        {
            double wz = minZ + (py + 0.5) / s * span;
            int ym = Math.Max(0, py - 1), yp = Math.Min(s - 1, py + 1);
            for (int px = 0; px < s; px++)
            {
                double wx = minX + (px + 0.5) / s * span;
                int xm = Math.Max(0, px - 1), xp = Math.Min(s - 1, px + 1);
                float h = hField[py * s + px];
                float hL = hField[py * s + xm], hR = hField[py * s + xp];
                float hD = hField[ym * s + px], hU = hField[yp * s + px];
                float gx = (float)((hR - hL) / (2.0 * metresPerPx));
                float gz = (float)((hU - hD) / (2.0 * metresPerPx));
                float slope = MathF.Sqrt(gx * gx + gz * gz);

                // Smooth sub-pixel anti-aliased shoreline contour (0.4 m) and 8 m topographic elevation rings.
                float gradPx = slope * (float)metresPerPx;
                float coastAA = Math.Clamp(1f - MathF.Abs(h - 0.4f) / MathF.Max(0.55f, gradPx * 1.15f), 0f, 1f);
                coastAA = coastAA * coastAA * (3f - 2f * coastAA);

                float contourAA = 0f;
                if (h >= 4.0f)
                {
                    float mod = h % contourStep;
                    float dContour = MathF.Min(mod, contourStep - mod);
                    float bandHalf = MathF.Max(0.28f, gradPx * 0.72f);
                    if (dContour < bandHalf)
                    {
                        float ct = 1f - dContour / bandHalf;
                        contourAA = ct * ct * (3f - 2f * ct);
                    }
                }

                float r, g, b;
                if (radarStyle)
                {
                    if (h <= 0.4f)
                    {
                        float shelf = Math.Clamp((h + 4.5f) / 4.9f, 0f, 1f);
                        r = Lerp(22f, 34f, shelf);
                        g = Lerp(34f, 58f, shelf);
                        b = Lerp(42f, 68f, shelf);
                    }
                    else
                    {
                        float elev = Math.Clamp(h / relMaxY, 0f, 1f);
                        r = Lerp(46f, 96f, elev);
                        g = Lerp(74f, 128f, elev);
                        b = Lerp(76f, 122f, elev);
                        float shade = Math.Clamp(0.90f + (-gx * 0.45f + gz * 0.45f) * 0.25f, 0.72f, 1.12f);
                        r *= shade; g *= shade; b *= shade;
                        if (contourAA > 0.01f) { r += 26f * contourAA; g += 40f * contourAA; b += 38f * contourAA; }
                    }
                    if (coastAA > 0.01f) { r = Lerp(r, 108f, coastAA); g = Lerp(g, 232f, coastAA); b = Lerp(b, 216f, coastAA); }
                }
                else
                {
                    if (h <= -2.5f)
                    {
                        float depth = Math.Clamp((h + 18f) / 15.5f, 0f, 1f);
                        r = Lerp(14f, 24f, depth);
                        g = Lerp(50f, 82f, depth);
                        b = Lerp(72f, 108f, depth);
                    }
                    else if (h <= 0.4f)
                    {
                        float t = Math.Clamp((h + 2.5f) / 2.9f, 0f, 1f);
                        r = Lerp(26f, 64f, t);
                        g = Lerp(92f, 174f, t);
                        b = Lerp(116f, 178f, t);
                    }
                    else
                    {
                        if (h < 5.5f)
                        {
                            float t = Math.Clamp((h - 0.4f) / 5.1f, 0f, 1f);
                            r = Lerp(232f, 146f, t);
                            g = Lerp(212f, 198f, t);
                            b = Lerp(154f, 114f, t);
                        }
                        else if (h < 18f)
                        {
                            float t = (h - 5.5f) / 12.5f;
                            r = Lerp(132f, 106f, t);
                            g = Lerp(196f, 174f, t);
                            b = Lerp(106f, 98f, t);
                        }
                        else if (h < 34f)
                        {
                            float t = (h - 18f) / 16f;
                            r = Lerp(126f, 188f, t);
                            g = Lerp(170f, 172f, t);
                            b = Lerp(108f, 142f, t);
                        }
                        else
                        {
                            float t = Math.Clamp((h - 34f) / Math.Max(10f, relMaxY - 34f), 0f, 1f);
                            r = Lerp(194f, 238f, t);
                            g = Lerp(182f, 224f, t);
                            b = Lerp(186f, 246f, t);
                        }

                        // Subtle biome accent tint so each valley/summit reads cleanly on the map.
                        float wSum = 0f, tr = 0f, tg = 0f, tb = 0f;
                        for (int i = 0; i < snap.Destinations.Count; i++)
                        {
                            var d = snap.Destinations[i];
                            if (d.IsPortal) continue;
                            double bdx = wx - d.X, bdz = wz - d.Z;
                            double br = Math.Max(42.0, d.Radius > 1f ? d.Radius * 1.15 : 68.0);
                            double d2 = (bdx * bdx + bdz * bdz) / (br * br);
                            if (d2 >= 1.0) continue;
                            float w = (float)((1.0 - d2) * (1.0 - d2));
                            tr += d.AccentR * 255f * w;
                            tg += d.AccentG * 255f * w;
                            tb += d.AccentB * 255f * w;
                            wSum += w;
                        }
                        if (wSum > 0.001f)
                        {
                            float blend = Math.Min(0.28f, wSum * 0.28f);
                            r = Lerp(r, tr / wSum, blend);
                            g = Lerp(g, tg / wSum, blend);
                            b = Lerp(b, tb / wSum, blend);
                        }

                        // Steep cliff rock shading + NW directional hillshade.
                        if (slope > 0.55f)
                        {
                            float rock = Math.Clamp((slope - 0.55f) / 0.85f, 0f, 0.55f);
                            r = Lerp(r, 112f, rock);
                            g = Lerp(g, 108f, rock);
                            b = Lerp(b, 104f, rock);
                        }
                        float shade = Math.Clamp(0.88f + (-gx * 0.55f + gz * 0.55f) * 0.24f, 0.64f, 1.16f);
                        r *= shade; g *= shade; b *= shade;
                        if (contourAA > 0.01f) { float cf = 1f - 0.20f * contourAA; r *= cf; g *= cf; b *= cf; }
                    }
                    if (coastAA > 0.01f) { float ca = coastAA * 0.78f; r = Lerp(r, 214f, ca); g = Lerp(g, 248f, ca); b = Lerp(b, 242f, ca); }
                }

                pixels[py * s + px] = M27MiniMapPolicy.Pack((int)MathF.Round(r), (int)MathF.Round(g), (int)MathF.Round(b), 255);
            }
        }
        return pixels;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static bool TryGetProperty(JsonElement obj, out JsonElement value, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
            if (obj.TryGetProperty(names[i], out value))
                return true;
        value = default;
        return false;
    }

    private static string ReadString(JsonElement obj, string fallback, params string[] names)
    {
        if (TryGetProperty(obj, out var el, names) && el.ValueKind == JsonValueKind.String)
            return el.GetString() ?? fallback;
        return fallback;
    }

    private static bool ReadBool(JsonElement obj, bool fallback, params string[] names)
    {
        if (TryGetProperty(obj, out var el, names))
        {
            if (el.ValueKind == JsonValueKind.True) return true;
            if (el.ValueKind == JsonValueKind.False) return false;
        }
        return fallback;
    }

    private static int ReadInt(JsonElement obj, int fallback, params string[] names)
    {
        if (TryGetProperty(obj, out var el, names) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v))
            return v;
        return fallback;
    }

    private static float ReadFloat(JsonElement obj, float fallback, params string[] names)
    {
        if (TryGetProperty(obj, out var el, names) && el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out float v) && float.IsFinite(v))
            return v;
        return fallback;
    }

    private static bool TryReadVec3(JsonElement obj, out float x, out float y, out float z, params string[] names)
    {
        x = y = z = 0f;
        if (!TryGetProperty(obj, out var el, names)) return false;
        if (el.ValueKind == JsonValueKind.Array && el.GetArrayLength() >= 3)
        {
            float ax = el[0].ValueKind == JsonValueKind.Number && el[0].TryGetSingle(out float vx) ? vx : float.NaN;
            float ay = el[1].ValueKind == JsonValueKind.Number && el[1].TryGetSingle(out float vy) ? vy : float.NaN;
            float az = el[2].ValueKind == JsonValueKind.Number && el[2].TryGetSingle(out float vz) ? vz : float.NaN;
            if (float.IsFinite(ax) && float.IsFinite(ay) && float.IsFinite(az)) { x = ax; y = ay; z = az; return true; }
        }
        else if (el.ValueKind == JsonValueKind.Object)
        {
            float ax = ReadFloat(el, float.NaN, "x");
            float ay = ReadFloat(el, 0f, "y");
            float az = ReadFloat(el, float.NaN, "z");
            if (float.IsFinite(ax) && float.IsFinite(ay) && float.IsFinite(az)) { x = ax; y = ay; z = az; return true; }
        }
        return false;
    }

    private static bool TryReadAccent(JsonElement obj, out float r, out float g, out float b)
    {
        r = g = b = 0f;
        if (!TryGetProperty(obj, out var el, "accent", "color")) return false;
        if (el.ValueKind == JsonValueKind.Array && el.GetArrayLength() >= 3)
        {
            if (el[0].TryGetSingle(out float ar) && el[1].TryGetSingle(out float ag) && el[2].TryGetSingle(out float ab) &&
                float.IsFinite(ar) && float.IsFinite(ag) && float.IsFinite(ab))
            {
                if (ar > 1f || ag > 1f || ab > 1f) { ar /= 255f; ag /= 255f; ab /= 255f; }
                r = Math.Clamp(ar, 0f, 1f); g = Math.Clamp(ag, 0f, 1f); b = Math.Clamp(ab, 0f, 1f);
                return true;
            }
        }
        else if (el.ValueKind == JsonValueKind.String)
        {
            string hex = (el.GetString() ?? "").Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
            if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
            {
                r = ((rgb >> 16) & 255) / 255f;
                g = ((rgb >> 8) & 255) / 255f;
                b = (rgb & 255) / 255f;
                return true;
            }
        }
        return false;
    }
}
