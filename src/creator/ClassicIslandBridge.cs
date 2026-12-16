using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CreatorToolkit;

// Zero-dependency reflection bridge to ClassicSlimes v1.4.0+ ClassicIsland.
// Static class (Split-Mod safe: works identically in CreatorToolkit, SlimeMap and SlimeFPS with zero
// ToolkitMod instance fields). Completely silent and inert when ClassicSlimes is absent, < 1.4.0,
// or has ClassicIsland disabled in config.
internal static class ClassicIslandBridge
{
    private const float ResolveInterval = 5f;
    private const float PollInterval = 0.5f;
    private const float JsonInterval = 3.0f;
    private const int MaxResolveAttempts = 8;
    private static readonly object[] _singleArg = new object[1];

    private static Assembly _asm;
    private static Type _islandType, _mapType;
    private static bool _resolveDone;
    private static int _resolveAttempts;
    private static float _nextResolve, _nextPoll, _nextJson;

    private static PropertyInfo _pEnabled, _pBuilt, _pOrigin, _pRadius, _pPortalPos, _pPortalLanding, _pPortalYaw, _pActiveBiome;
    private static MethodInfo _mIsPlayerOnIsland, _mGetDestinationsJson, _mTeleportPlayerTo, _mIsNodeUnlocked;
    private static bool _apiBound;
    private static bool _loggedPresence;

    private static ClassicIslandPolicy.Snapshot _snapshot;
    private static string _lastJson = "";
    private static uint[] _mapTerrainPixels, _mapRadarPixels;
    private static M27MiniMapPolicy.Affine _mapAffine;
    private static Texture2D _previewTexture;
    private static bool _previewBuilt;

    // Circularly cropped minimap disc cache (same coordinate model as MiniMapTerrainTools).
    private static Texture2D _discTexture;
    private static uint[] _discBuffer;
    private static int _discSize;
    private static float _discCenterX, _discCenterZ, _discRange, _discComposedAt;
    private static bool _discRadarMode, _discValid;
    private static uint _mapGeneration;
    private static uint _discGeneration;

    internal static bool Present => _asm != null;
    internal static bool ApiSupported => _apiBound;
    internal static bool IsIslandEnabled { get; private set; }
    internal static bool IsIslandBuilt { get; private set; }
    internal static Vector3 WorldOrigin { get; private set; }
    internal static float WorldRadius { get; private set; }
    internal static Vector3 ConservatoryPortalPosition { get; private set; }
    internal static Vector3 ConservatoryPortalSafeLanding { get; private set; }
    internal static float ConservatoryPortalLandingYaw { get; private set; }
    internal static string ActiveBiomeId { get; private set; } = "";
    internal static bool IsPlayerOnIslandFlag { get; private set; }

    internal static ClassicIslandPolicy.Snapshot Snapshot => _snapshot;
    internal static string HostSceneGroup => _snapshot?.HostSceneGroup ?? ClassicIslandPolicy.DefaultHostSceneGroup;

    // True only when ClassicSlimes v1.4.0+ ClassicIsland API is bound AND enabled in config
    // AND has destinations parsed (built or portal/destination data ready).
    internal static bool IsAvailable =>
        _apiBound && IsIslandEnabled && _snapshot != null && _snapshot.Destinations.Count > 0;

    internal static IReadOnlyList<ClassicIslandPolicy.Destination> Destinations =>
        _snapshot != null ? _snapshot.Destinations : Array.Empty<ClassicIslandPolicy.Destination>();
    internal static IReadOnlyList<ClassicIslandPolicy.MapNode> MapNodes =>
        _snapshot != null ? _snapshot.MapNodes : Array.Empty<ClassicIslandPolicy.MapNode>();
    internal static int NodesVersion { get; private set; }
    internal static int TotalNodeCount => _snapshot?.MapNodes.Count ?? 0;
    internal static int UnlockedNodeCount => ClassicIslandPolicy.CountUnlockedNodes(_snapshot);

    internal static void Tick()
    {
        float now;
        try { now = Time.unscaledTime; } catch { return; }
        if (!_resolveDone) Resolve(now);
        if (!_apiBound) return;
        if (now < _nextPoll) return;
        _nextPoll = now + PollInterval;
        PollState(now);
    }

    internal static void Reset()
    {
        ActiveBiomeId = "";
        IsPlayerOnIslandFlag = false;
        IsIslandBuilt = false;
        _nextPoll = 0f;
        _nextJson = 0f;
        _lastJson = "";
        _snapshot = null;
        _mapTerrainPixels = _mapRadarPixels = null;
        _discValid = false;
        _previewBuilt = false;
        NodesVersion++;
        DestroyTextures();
    }

    internal static void Dispose()
    {
        Reset();
    }

    private static void DestroyTextures()
    {
        try { if (_previewTexture != null && !_previewTexture.WasCollected) UnityEngine.Object.Destroy(_previewTexture); } catch { }
        try { if (_discTexture != null && !_discTexture.WasCollected) UnityEngine.Object.Destroy(_discTexture); } catch { }
        _previewTexture = null;
        _discTexture = null;
        _discBuffer = null;
        _discSize = 0;
        _previewBuilt = false;
        _discValid = false;
    }

    private static void Resolve(float now)
    {
        if (now < _nextResolve) return;
        _nextResolve = now + ResolveInterval;
        try
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (a.IsDynamic) continue;
                    string name = a.GetName().Name;
                    if (string.Equals(name, "ClassicSlimes", StringComparison.OrdinalIgnoreCase))
                    {
                        _asm = a;
                        break;
                    }
                }
                catch { }
            }
        }
        catch { }

        if (_asm == null)
        {
            if (++_resolveAttempts >= MaxResolveAttempts) _resolveDone = true;
            return;
        }
        _resolveDone = true;

        try
        {
            _islandType = _asm.GetType("ClassicSlimes.ClassicIsland");
            if (_islandType == null) return;
            const BindingFlags S = BindingFlags.Public | BindingFlags.Static;
            _pEnabled = _islandType.GetProperty("IsIslandEnabled", S);
            _pBuilt = _islandType.GetProperty("IsIslandBuilt", S);
            _pOrigin = _islandType.GetProperty("WorldOrigin", S);
            _pRadius = _islandType.GetProperty("WorldRadius", S);
            _pPortalPos = _islandType.GetProperty("ConservatoryPortalPosition", S);
            _pPortalLanding = _islandType.GetProperty("ConservatoryPortalSafeLanding", S);
            _pPortalYaw = _islandType.GetProperty("ConservatoryPortalLandingYaw", S);
            _pActiveBiome = _islandType.GetProperty("ActiveBiomeId", S);
            _mIsPlayerOnIsland = _islandType.GetMethod("IsPlayerOnIsland", S, null, Type.EmptyTypes, null);
            _mGetDestinationsJson = _islandType.GetMethod("GetDestinationsJson", S, null, Type.EmptyTypes, null);
            _mTeleportPlayerTo = _islandType.GetMethod("TeleportPlayerTo", S, null, new[] { typeof(string) }, null);
            _mapType = _asm.GetType("ClassicSlimes.ClassicIslandMap");
            _mIsNodeUnlocked = _mapType?.GetMethod("IsNodeUnlocked", S, null, new[] { typeof(string) }, null);

            _apiBound = _pEnabled != null && _mGetDestinationsJson != null && _mTeleportPlayerTo != null;
            if (_apiBound && !_loggedPresence)
            {
                _loggedPresence = true;
                try { ToolkitMod.I?.LoggerInstance.Msg("ClassicIsland bridge: bound to ClassicSlimes " + (_asm.GetName().Version?.ToString() ?? "") + "."); } catch { }
            }
        }
        catch
        {
            // Older ClassicSlimes (< 1.4.0) or incompatible API: stay silently inert (0 warnings).
            _apiBound = false;
        }
    }

    private static void PollState(float now)
    {
        try
        {
            bool enabled = ReadBool(_pEnabled);
            bool built = ReadBool(_pBuilt);
            bool builtChanged = built != IsIslandBuilt || enabled != IsIslandEnabled;
            IsIslandEnabled = enabled;
            IsIslandBuilt = built;
            if (!enabled)
            {
                ActiveBiomeId = "";
                IsPlayerOnIslandFlag = false;
                return;
            }
            if (_pOrigin != null && _pOrigin.GetValue(null) is Vector3 o) WorldOrigin = o;
            if (_pRadius != null && _pRadius.GetValue(null) is float r && float.IsFinite(r) && r > 1f) WorldRadius = r;
            if (_pPortalPos != null && _pPortalPos.GetValue(null) is Vector3 pp) ConservatoryPortalPosition = pp;
            if (_pPortalLanding != null && _pPortalLanding.GetValue(null) is Vector3 pl) ConservatoryPortalSafeLanding = pl;
            if (_pPortalYaw != null && _pPortalYaw.GetValue(null) is float py && float.IsFinite(py)) ConservatoryPortalLandingYaw = py;
            if (_pActiveBiome != null) ActiveBiomeId = (_pActiveBiome.GetValue(null) as string) ?? "";
            if (_mIsPlayerOnIsland != null)
            {
                try { IsPlayerOnIslandFlag = _mIsPlayerOnIsland.Invoke(null, null) is true; } catch { IsPlayerOnIslandFlag = false; }
            }

            // Fast 2 Hz live unlock poll against ClassicIslandMap.IsNodeUnlocked so Atlas/M-map/Compass/Preview
            // update within <= 0.5s when Beatrix activates a Map Node with [E].
            bool nodeFlipped = false;
            if (_mIsNodeUnlocked != null && _snapshot != null && _snapshot.MapNodes.Count > 0)
            {
                for (int i = 0; i < _snapshot.MapNodes.Count; i++)
                {
                    var node = _snapshot.MapNodes[i];
                    try
                    {
                        _singleArg[0] = node.Id;
                        bool live = _mIsNodeUnlocked.Invoke(null, _singleArg) is true;
                        if (live != node.Unlocked) { node.Unlocked = live; nodeFlipped = true; }
                    }
                    catch { }
                }
                _singleArg[0] = null;
                if (nodeFlipped) NodesVersion++;
            }

            bool allNodesUnlocked = _snapshot != null && _snapshot.MapNodes.Count > 0 && UnlockedNodeCount >= _snapshot.MapNodes.Count;
            if (builtChanged || nodeFlipped || _snapshot == null || now >= _nextJson)
            {
                _nextJson = now + (built && _snapshot != null && _snapshot.HasGrid && allNodesUnlocked ? 10f : JsonInterval);
                RefreshDestinationsJson();
            }
        }
        catch
        {
            // Fail silently; never spam warnings or crash gameplay.
        }
    }

    private static void RefreshDestinationsJson()
    {
        if (_mGetDestinationsJson == null) return;
        string json;
        try { json = _mGetDestinationsJson.Invoke(null, null) as string; }
        catch { return; }
        if (string.IsNullOrWhiteSpace(json)) return;
        if (string.Equals(json, _lastJson, StringComparison.Ordinal) && _snapshot != null) return;
        var parsed = ClassicIslandPolicy.ParseDestinationsJson(json);
        if (parsed == null) return;

        // Fill in live property fallbacks if JSON omitted origin/radius/portal.
        if (!parsed.HasOrigin && WorldRadius > 1f)
        {
            parsed.OriginX = WorldOrigin.x;
            parsed.OriginY = WorldOrigin.y;
            parsed.OriginZ = WorldOrigin.z;
            parsed.IslandRadius = WorldRadius;
        }
        else if (parsed.HasOrigin)
        {
            WorldOrigin = new Vector3(parsed.OriginX, parsed.OriginY, parsed.OriginZ);
            WorldRadius = parsed.IslandRadius;
        }

        if (parsed.PortalX == 0f && parsed.PortalZ == 0f && ConservatoryPortalPosition != Vector3.zero)
        {
            parsed.PortalX = ConservatoryPortalPosition.x;
            parsed.PortalY = ConservatoryPortalPosition.y;
            parsed.PortalZ = ConservatoryPortalPosition.z;
        }
        else if (parsed.PortalX != 0f || parsed.PortalZ != 0f)
        {
            ConservatoryPortalPosition = new Vector3(parsed.PortalX, parsed.PortalY, parsed.PortalZ);
        }

        bool geomChanged = _snapshot == null ||
            _snapshot.HasGrid != parsed.HasGrid ||
            _snapshot.GridSize != parsed.GridSize ||
            Math.Abs(_snapshot.OriginX - parsed.OriginX) > 0.5f ||
            Math.Abs(_snapshot.OriginY - parsed.OriginY) > 0.5f ||
            Math.Abs(_snapshot.OriginZ - parsed.OriginZ) > 0.5f ||
            Math.Abs(_snapshot.IslandRadius - parsed.IslandRadius) > 0.5f ||
            _snapshot.Destinations.Count != parsed.Destinations.Count;

        bool nodesChanged = NodesDiffer(_snapshot?.MapNodes, parsed.MapNodes);
        _lastJson = json;
        _snapshot = parsed;
        if (nodesChanged) NodesVersion++;
        if (geomChanged || _mapTerrainPixels == null)
        {
            _mapTerrainPixels = ClassicIslandPolicy.RenderIslandMap(parsed, ClassicIslandPolicy.MapTextureSize, false);
            _mapRadarPixels = ClassicIslandPolicy.RenderIslandMap(parsed, ClassicIslandPolicy.MapTextureSize, true);
            _mapAffine = ClassicIslandPolicy.IslandAffine(parsed);
            _mapGeneration++;
            _previewBuilt = false;
            _discValid = false;
        }
    }

    private static bool NodesDiffer(List<ClassicIslandPolicy.MapNode> a, List<ClassicIslandPolicy.MapNode> b)
    {
        int na = a?.Count ?? 0, nb = b?.Count ?? 0;
        if (na != nb) return true;
        for (int i = 0; i < na; i++)
        {
            var x = a[i]; var y = b[i];
            if (!string.Equals(x.Id, y.Id, StringComparison.OrdinalIgnoreCase) ||
                x.Unlocked != y.Unlocked ||
                Math.Abs(x.X - y.X) > 0.25f || Math.Abs(x.Y - y.Y) > 0.25f || Math.Abs(x.Z - y.Z) > 0.25f)
                return true;
        }
        return false;
    }

    internal static bool IsNodeUnlocked(string nodeId)
    {
        if (string.IsNullOrWhiteSpace(nodeId)) return false;
        // Prefer the 2 Hz PollState-synced snapshot so OnGUI/MapProgress never hit reflection per frame.
        var node = ClassicIslandPolicy.FindMapNode(_snapshot, nodeId);
        if (node != null) return node.Unlocked;
        if (_mIsNodeUnlocked != null)
        {
            try
            {
                _singleArg[0] = nodeId;
                return _mIsNodeUnlocked.Invoke(null, _singleArg) is true;
            }
            catch { }
            finally { _singleArg[0] = null; }
        }
        return false;
    }

    internal static string MapNodeTitleOf(ClassicIslandPolicy.MapNode node) =>
        node == null ? Loc.T("Узел карты: Остров Классики") : Loc.T(ClassicIslandPolicy.MapNodeTitleKeyFor(node, !Loc.English));

    internal static bool TryTeleportToMapNode(ToolkitMod app, string nodeId, string displayTitle)
    {
        if (app == null || !app.Ready || string.IsNullOrWhiteSpace(nodeId)) return false;
        if (app.Map?.Busy == true)
        {
            app.Notify(Loc.T("Дождитесь завершения текущего телепорта."));
            return true;
        }
        if (!IsAvailable || _mTeleportPlayerTo == null) return false;
        try
        {
            if (app.Player != null && app.Player.Flight) app.Player.SetFlight(false);
            app.Map?.CloseNative();
            app.CloseMenu();
            bool ok = _mTeleportPlayerTo.Invoke(null, new object[] { nodeId }) is true;
            if (!ok)
            {
                string fallback = ClassicIslandPolicy.FallbackDestForNode(nodeId);
                ok = _mTeleportPlayerTo.Invoke(null, new object[] { fallback }) is true;
            }
            if (ok)
            {
                _nextPoll = 0f;
                string label = string.IsNullOrWhiteSpace(displayTitle) ? nodeId : displayTitle;
                app.Notify(Loc.T("Остров Классики: телепорт → ") + label);
                return true;
            }
        }
        catch { }
        return false;
    }

    private static bool ReadBool(PropertyInfo prop)
    {
        if (prop == null) return false;
        try { return prop.GetValue(null) is true; } catch { return false; }
    }

    internal static bool IsNearPlayer(Vector3 pos)
    {
        if (!IsAvailable) return false;
        if (IsPlayerOnIslandFlag) return true;
        return ClassicIslandPolicy.IsNearIsland(_snapshot, pos.x, pos.z);
    }

    internal static ClassicIslandPolicy.Destination ActiveBiomeAt(Vector3 pos)
    {
        if (!IsAvailable) return null;
        return ClassicIslandPolicy.ResolveBiome(_snapshot, pos.x, pos.z, ActiveBiomeId);
    }

    internal static string TitleOf(ClassicIslandPolicy.Destination dest) =>
        dest == null ? "" : Loc.T(ClassicIslandPolicy.TitleKeyFor(dest, !Loc.English));

    internal static string SubOf(ClassicIslandPolicy.Destination dest) =>
        dest == null ? "" : Loc.T(ClassicIslandPolicy.SubKeyFor(dest, !Loc.English));

    internal static Color AccentOf(ClassicIslandPolicy.Destination dest) =>
        dest == null ? new Color(0.20f, 0.88f, 0.78f, 1f) : new Color(dest.AccentR, dest.AccentG, dest.AccentB, 1f);

    internal static bool TryGetActiveBiomeTitle(Vector3 pos, out string title)
    {
        title = null;
        var biome = ActiveBiomeAt(pos);
        if (biome == null) return false;
        title = TitleOf(biome);
        return !string.IsNullOrEmpty(title);
    }

    // Executes ClassicIsland.TeleportPlayerTo(destinationId) safely through Creator Toolkit's
    // queued action / co-op / Map.Busy safety gates.
    internal static bool RequestTeleport(ToolkitMod app, string destinationId, string displayTitle)
    {
        if (app == null || !app.Ready) return false;
        if (app.Map?.Busy == true)
        {
            app.Notify(Loc.T("Дождитесь завершения текущего телепорта."));
            return false;
        }
        if (!IsAvailable || _mTeleportPlayerTo == null || string.IsNullOrWhiteSpace(destinationId))
        {
            app.Notify(Loc.T("Остров Классики сейчас недоступен."));
            return false;
        }
        try
        {
            if (app.Player != null && app.Player.Flight) app.Player.SetFlight(false);
            app.Map?.CloseNative();
            app.CloseMenu();
            bool ok = _mTeleportPlayerTo.Invoke(null, new object[] { destinationId }) is true;
            if (ok)
            {
                _nextPoll = 0f;
                string label = string.IsNullOrWhiteSpace(displayTitle) ? destinationId : displayTitle;
                app.Notify(Loc.T("Остров Классики: телепорт → ") + label);
            }
            else
            {
                app.Notify(Loc.T("Остров Классики: не удалось выполнить телепорт."));
            }
            return ok;
        }
        catch (Exception e)
        {
            var inner = e.InnerException ?? e;
            app.Notify(Loc.T("Остров Классики: ошибка телепорта (") + inner.GetType().Name + ").");
            return false;
        }
    }

    // Full north-up island contour Texture2D for the Classic Island quick-travel map panel.
    internal static unsafe Texture2D PreviewMapTexture()
    {
        if (!IsAvailable || _mapTerrainPixels == null) return null;
        if (_previewBuilt && _previewTexture != null && !_previewTexture.WasCollected) return _previewTexture;
        const int size = ClassicIslandPolicy.MapTextureSize;
        if (_previewTexture == null || _previewTexture.WasCollected)
        {
            _previewTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "CreatorToolkit.ClassicIslandPreview",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
        }
        fixed (uint* data = _mapTerrainPixels)
            _previewTexture.LoadRawTextureData((IntPtr)data, size * size * 4);
        _previewTexture.Apply(false);
        _previewBuilt = true;
        return _previewTexture;
    }

    // Circularly cropped north-up minimap disc centered on the player at the current minimap range.
    // Rebuilt only when the player moves >= MinMoveTexels, zoom changes, or mode/generation changes.
    internal static unsafe bool TryGetMiniMapDisc(Vector3 player, float range, float radiusPx, bool radarMode,
        out Texture2D texture, out float centerX, out float centerZ, out float composedRange)
    {
        texture = null; centerX = player.x; centerZ = player.z; composedRange = range;
        if (!IsAvailable || !_mapAffine.Valid) return false;
        var sourcePixels = radarMode ? _mapRadarPixels : _mapTerrainPixels;
        if (sourcePixels == null) return false;
        float markerRadius = Mathf.Max(20f, radiusPx - 14f);
        float terrainRadius = Mathf.Max(28f, radiusPx - 6f);
        int targetSize = M27MiniMapPolicy.CompositeSize(terrainRadius);
        double mpt = M27MiniMapPolicy.MetresPerTexel(range, markerRadius, terrainRadius, targetSize);
        if (!(mpt > 0)) return false;

        float now = Time.unscaledTime;
        bool rebuild = !_discValid ||
            _discTexture == null || _discTexture.WasCollected ||
            _discSize != targetSize ||
            _discRadarMode != radarMode ||
            _discGeneration != _mapGeneration ||
            M29MiniMapZoom.Stale(_discRange, range) ||
            M27MiniMapPolicy.NeedsCompose(_discValid, _discCenterX, _discCenterZ, player.x, player.z, mpt, now, _discComposedAt);

        if (rebuild)
        {
            if (_discBuffer == null || _discBuffer.Length != targetSize * targetSize)
                _discBuffer = new uint[targetSize * targetSize];
            uint bg = radarMode ? M27MiniMapPolicy.Pack(20, 32, 40, 255) : MiniMapTerrainTools.Background;
            var layer = new M27MiniMapPolicy.Source(sourcePixels, ClassicIslandPolicy.MapTextureSize, ClassicIslandPolicy.MapTextureSize, _mapAffine);
            M27MiniMapPolicy.ComposeLayers(new[] { layer }, player.x, player.z, mpt, _discBuffer, targetSize, bg, 1f);

            if (_discTexture == null || _discTexture.WasCollected || _discSize != targetSize)
            {
                try { if (_discTexture != null && !_discTexture.WasCollected) UnityEngine.Object.Destroy(_discTexture); } catch { }
                _discTexture = new Texture2D(targetSize, targetSize, TextureFormat.RGBA32, false)
                {
                    name = "CreatorToolkit.ClassicIslandMiniMap",
                    hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                _discSize = targetSize;
            }
            fixed (uint* data = _discBuffer)
                _discTexture.LoadRawTextureData((IntPtr)data, targetSize * targetSize * 4);
            _discTexture.Apply(false);
            _discCenterX = player.x;
            _discCenterZ = player.z;
            _discRange = range;
            _discRadarMode = radarMode;
            _discGeneration = _mapGeneration;
            _discComposedAt = now;
            _discValid = true;
        }

        texture = _discTexture;
        centerX = _discCenterX;
        centerZ = _discCenterZ;
        composedRange = _discRange;
        return texture != null;
    }

    internal static string Diagnostics()
    {
        if (_asm == null) return "ClassicIsland: absent\n";
        if (!_apiBound) return "ClassicIsland: present (<1.4.0 or no API)\n";
        return "ClassicIsland: enabled=" + IsIslandEnabled + " built=" + IsIslandBuilt +
               " dests=" + (_snapshot?.Destinations.Count ?? 0) +
               " nodes=" + UnlockedNodeCount + "/" + TotalNodeCount +
               " grid=" + (_snapshot?.GridSize ?? 0) +
               " onIsland=" + IsPlayerOnIslandFlag +
               " biome=" + (string.IsNullOrEmpty(ActiveBiomeId) ? "-" : ActiveBiomeId) +
               " origin=" + WorldOrigin.ToString("F1") + " r=" + WorldRadius.ToString("F0") + "\n";
    }
}
