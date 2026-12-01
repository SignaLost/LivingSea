using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using LivingSea.Common;
using LivingSea.Compatibility;
using LivingSea.Modules;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Core;

/// <summary>
///     Writes everything known about the water around the camera to a file of its own, BepInEx/LivingSea-snapshot.log,
///     when asked with "livingsea debug [what you see]", so whatever shows on screen can be looked into afterwards:
///     the view, the sea, the weather, the settings of Living Sea and of the mods that draw water or weather, what
///     is seen along a grid of lines from the camera, every water tile and still surface with the depths its look
///     is shaded by, every far tile, every other water surface and puddle, the materials they are drawn with, and
///     the things that changed the look of the water since the last snapshot, each with its time to the millisecond.
///     Those are kept in memory until a snapshot is asked for, so nothing is written to a file otherwise.
///     The file of the previous start is kept as LivingSea-snapshot.prev.log.
/// </summary>
internal static class WaterSnapshot
{
    /// <summary>Farthest a line from the camera is followed, in meters.</summary>
    private const float Farthest = 1500f;

    private static readonly int DepthProperty = Shader.PropertyToID("_depth");
    private static readonly int WaterLevelProperty = Shader.PropertyToID("_WaterLevel");
    private static readonly int LodProperty = Shader.PropertyToID("_IsLod");

    /// <summary>Mods whose settings shape how the water, the weather or the ground look, by a part of their name.</summary>
    private static readonly string[] Watched = { "weatheroverhaul", "valheimvisuals", "farlands", "steadyframe", "divein", "valheimcommunitypatch", "seasons", "seasonality" };

    private static readonly float[][] Lines =
    {
        new[] { 0.5f, 0.5f }, new[] { 0.5f, 0.4f }, new[] { 0.5f, 0.25f }, new[] { 0.5f, 0.1f },
        new[] { 0.1f, 0.4f }, new[] { 0.3f, 0.4f }, new[] { 0.7f, 0.4f }, new[] { 0.9f, 0.4f },
        new[] { 0.1f, 0.25f }, new[] { 0.3f, 0.25f }, new[] { 0.7f, 0.25f }, new[] { 0.9f, 0.25f },
        new[] { 0.1f, 0.1f }, new[] { 0.3f, 0.1f }, new[] { 0.7f, 0.1f }, new[] { 0.9f, 0.1f }
    };

    private static readonly Dictionary<string, string> ModSettings = new Dictionary<string, string>();
    private static readonly Dictionary<long, WaterVolume> TileByZone = new Dictionary<long, WaterVolume>();
    private static readonly Dictionary<long, MeshRenderer> FarByZone = new Dictionary<long, MeshRenderer>();
    private static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    /// <summary>Most events kept between snapshots; the oldest go first.</summary>
    private const int EventsKept = 200;

    private static readonly int ReachProperty = Shader.PropertyToID("_VisibleMaxDistance");
    private static readonly int GlobalWindProperty = Shader.PropertyToID("_UseGlobalWind");
    private static readonly int RefractionScaleProperty = Shader.PropertyToID("_RefractionScale");
    private static readonly int RefractionMaxProperty = Shader.PropertyToID("_RefractionMax");
    private static readonly Queue<string> Events = new Queue<string>();

    private static StreamWriter _file;
    private static bool _failed;
    private static int _count;
    private static float _entered;
    private static string _lastEvent;
    private static float _lastEventAt;
    private static float _zoneSize = 64f;
    private static List<Renderer> _renderers;

    /// <summary>The file's name in the BepInEx folder.</summary>
    internal const string FileName = "LivingSea-snapshot.log";

    /// <summary>Where the snapshots are written.</summary>
    internal static string FilePath => System.IO.Path.Combine(Paths.BepInExRootPath, FileName);

    /// <summary>A zone's name as the game counts zones, from a point in it.</summary>
    internal static string ZoneName(Vector3 point)
    {
        return SeaRing.ZoneOf(point.x, _zoneSize) + "," + SeaRing.ZoneOf(point.z, _zoneSize);
    }

    /// <summary>Notes something that changed the look of the water, with the time to the millisecond, for the next snapshot.</summary>
    internal static void Event(string text)
    {
        float now = Time.unscaledTime;

        if (text == _lastEvent && now - _lastEventAt < 2f)
        {
            return;
        }

        _lastEvent = text;
        _lastEventAt = now;

        if (Events.Count >= EventsKept)
        {
            Events.Dequeue();
        }

        Events.Enqueue(Stamp() + " " + text);
    }

    /// <summary>Starts afresh when a world is entered or left.</summary>
    internal static void Reset()
    {
        _entered = Time.unscaledTime;
        _lastEvent = null;
        Events.Clear();

        if (ZNet.instance)
        {
            Event("entered a world");
        }
    }

    /// <summary>Writes a snapshot now, for the console command, with what the player says they see.</summary>
    internal static string Take(string why)
    {
        Camera camera = Utils.GetMainCamera();

        if (!ZNet.instance || !camera || !Player.m_localPlayer)
        {
            return "Living Sea: a snapshot can only be taken in a world.";
        }

        Snapshot(why);

        return _failed ? "Living Sea: the snapshot could not be written to " + FilePath + "." : "Living Sea: snapshot " + _count + " written to " + FilePath + ".";
    }

    private static void Snapshot(string why)
    {
        Camera camera = Utils.GetMainCamera();
        Transform player = Player.m_localPlayer.transform;
        StringBuilder text = new StringBuilder(64 * 1024);

        _count++;
        _zoneSize = ZoneSystem.instance ? ZoneSystem.instance.m_zoneSize : 64f;

        Index();

        // One search of the scene for the whole snapshot: each is costly.
        _renderers = Renderers();

        text.Append("=== snapshot ").Append(_count).Append(", ").Append(Stamp()).Append(", ").Append(why).Append(" ===\n");

        Part(text, "when", When);
        Part(text, "view", () => View(camera, player));
        Part(text, "sea", () => SeaLine(camera.transform.position));
        Part(text, "sea, more", SeaMore);
        Part(text, "weather", Weather);
        Part(text, "Living Sea settings", Settings);
        Part(text, "passes the camera runs", () => Passes(camera));
        Part(text, "hollows", HollowsLine);
        Part(text, "far waves", FarLine);
        Part(text, "map of the world's water", WorldLine);
        Part(text, "sea under still water", () =>
        {
            string nearest = DryHollows.SeaUnderStill(player.position, out int count);

            return count == 0 ? "none" : count + " points of the sea's surface above the ground there; nearest at " + nearest;
        });

        Section(text, "other mods' settings, where changed since the last snapshot", () => Mods(text));
        Section(text, "materials", () => Materials(text));
        Section(text, "what is seen along lines from the camera (x, y across the screen from the bottom left)", () => Seen(text, camera, player));
        Section(text, "the game's water tiles, nearest first", () => Tiles(text, camera));
        Section(text, "far tiles, nearest first", () => FarTiles(text, camera));
        Section(text, "other water surfaces and puddles", () => Others(text));
        Section(text, "what changed the look of the water since the last snapshot", () => Changes(text));

        text.Append("=== end of snapshot ").Append(_count).Append(" ===");
        _renderers = null;
        Write(text.ToString());
    }

    /// <summary>Writes one line of a snapshot, or why it could not be worked out, so one failure leaves the rest.</summary>
    private static void Part(StringBuilder text, string name, Func<string> part)
    {
        string value;

        try
        {
            value = part();
        }
        catch (Exception e)
        {
            value = "could not be worked out: " + e.GetType().Name + ": " + e.Message;
        }

        text.Append(name).Append(": ").Append(value).Append('\n');
    }

    private static void Section(StringBuilder text, string name, Action part)
    {
        text.Append("--- ").Append(name).Append('\n');

        try
        {
            part();
        }
        catch (Exception e)
        {
            text.Append("could not be worked out: ").Append(e.GetType().Name).Append(": ").Append(e.Message).Append('\n');
        }
    }

    private static string When()
    {
        EnvMan env = EnvMan.instance;
        double seconds = ZNet.instance.GetTimeSeconds();

        if (!env)
        {
            return string.Format(Plain, "world clock {0:0} s", seconds);
        }

        float day = env.GetDayFraction();
        int minutes = (int)(day * 24f * 60f);

        return string.Format(Plain, "day {0}, {1:00}:{2:00} in the game (day fraction {3:0.000}); world clock {4:0} s; {5:0} s since entering this world",
            env.GetDay(), minutes / 60, minutes % 60, day, seconds, Time.unscaledTime - _entered);
    }

    private static string View(Camera camera, Transform player)
    {
        Vector3 at = camera.transform.position;
        Vector3 way = camera.transform.forward;
        double yaw = Math.Atan2(way.x, way.z) * 180.0 / Math.PI;
        double pitch = Math.Asin(Math.Max(-1f, Math.Min(1f, way.y))) * 180.0 / Math.PI;
        float water = WaterAt(at, out string from);
        Vector3 feet = player.position;
        int near = ZNet.instance.GetSyncedSimulationDistance().NearSimulationDistance;

        return string.Format(Plain,
            "camera at x {0:0.00}, y {1:0.00}, z {2:0.00}, facing {3:0} degrees from north and {4:0} degrees {5}, field of view {6:0}, aspect {7:0.00}, drawn to {8:0} m; " +
            "the camera is {9} the water ({10:0.00}, {11}); player at x {12:0.00}, y {13:0.00}, z {14:0.00}; near simulation distance {15} zones, so the game's waves reach {16:0} m",
            at.x, at.y, at.z, yaw < 0 ? yaw + 360 : yaw, Math.Abs(pitch), pitch < 0 ? "down" : "up", camera.fieldOfView, camera.aspect, camera.farClipPlane,
            at.y < water ? "under" : "above", water, from, feet.x, feet.y, feet.z, near, near * _zoneSize);
    }

    private static string SeaMore()
    {
        StringBuilder text = new StringBuilder();
        WaterVolume any = null;

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile && tile.m_waterSurface)
            {
                any = tile;
                break;
            }
        }

        text.AppendFormat(Plain, "drawn sea surface at {0:0.00}, {1:+0.00;-0.00} from the game's; still water rests at {2:0.00} and rises {3:0.00} in a flood; rocking {4:+0.00;-0.00}; moon tides {5}, moon {6:0.00}; forced: {7}",
            WaterMover.SurfaceHeight, WaterMover.Moved, TideState.Still, TideState.FloodRise, TideState.Rocking, TideState.MoonTides ? "on" : "off", TideState.Moon, Forced());

        if (any)
        {
            Material material = any.m_waterSurface.sharedMaterial;
            Shader shader = material ? material.shader : null;

            text.AppendFormat(Plain, "; water drawn by {0} with its level of detail held to {1} (250 has tessellation, 200 not), all shaders held to {2}",
                shader ? shader.name : "nothing", shader ? shader.maximumLOD.ToString(Plain) : "?", Shader.globalMaximumLOD);
        }

        text.Append("; water drawn: ").Append(OwnWater.Describe());
        text.Append("; sun shadows on the water: ").Append(SunShadows.Describe());

        text.Append("; the terrain shader's sand ").Append(TerrainShader.SandFixed ? "is held at the game's level" : "is not rewritten");
        text.Append(", its damp look ").Append(TerrainShader.SpotLevels ? "also takes a level from the ground's mesh" : "takes the material's level only");
        text.Append("; ").Append(ValheimVisualsCompat.Caustics(Camera.main ? Camera.main.transform.position : Vector3.zero));

        return text.ToString();
    }

    private static string Weather()
    {
        StringBuilder text = new StringBuilder();
        EnvMan env = EnvMan.instance;

        if (env)
        {
            EnvSetup current = env.GetCurrentEnvironment();
            Vector3 wind = env.GetWindDir();

            text.AppendFormat(Plain, "the game's weather {0}{1}, {2}; wind toward x {3:0.00}, z {4:0.00} at {5:0.00}; ",
                current != null ? current.m_name : "none", string.IsNullOrEmpty(env.m_debugEnv) ? "" : " (forced " + env.m_debugEnv + ")",
                EnvMan.IsWet() ? "wet" : "dry", wind.x, wind.z, env.GetWindIntensity());
        }

        text.AppendFormat(Plain, "Living Sea's weather on the land {0}, on the ocean {1}, boss {2}; WeatherOverhaul is given the water level {3:0.00}, its sea cloud shadow {4}",
            Named(WeatherTide.LocalWeather), Named(WeatherTide.OceanWeather), Named(BossTide.Weather), ZoneSystem.instance.m_waterLevel, WeatherOverhaulCompat.SeaShadow());

        return text.ToString();
    }

    private static string Forced()
    {
        return SeaDebug.Describe();
    }

    private static string Settings()
    {
        return Cfg.File == null ? "not read yet" : Entries(Cfg.File);
    }

    private static string Entries(ConfigFile config)
    {
        List<string> entries = new List<string>();

        foreach (KeyValuePair<ConfigDefinition, ConfigEntryBase> pair in config)
        {
            entries.Add(pair.Key.Section + "/" + pair.Key.Key + " = " + Convert.ToString(pair.Value.BoxedValue, Plain));
        }

        entries.Sort(StringComparer.Ordinal);

        return string.Join("; ", entries.ToArray());
    }

    private static void Mods(StringBuilder text)
    {
        int written = 0;

        foreach (KeyValuePair<string, BepInEx.PluginInfo> pair in Chainloader.PluginInfos)
        {
            BepInEx.PluginInfo info = pair.Value;
            string name = info.Metadata.Name.Replace(" ", "").ToLowerInvariant();
            bool watched = false;

            foreach (string part in Watched)
            {
                watched |= name.Contains(part);
            }

            if (!watched || !info.Instance)
            {
                continue;
            }

            string settings;

            try
            {
                settings = Entries(info.Instance.Config);
            }
            catch (Exception e)
            {
                settings = "could not be read: " + e.Message;
            }

            if (ModSettings.TryGetValue(pair.Key, out string before) && before == settings)
            {
                continue;
            }

            ModSettings[pair.Key] = settings;
            text.Append(info.Metadata.Name).Append(' ').Append(info.Metadata.Version).Append(": ").Append(settings).Append('\n');
            written++;
        }

        if (written == 0)
        {
            text.Append("unchanged\n");
        }
    }

    /// <summary>Writes every property of one game tile's material, and how each other kind of water surface's differs from it.</summary>
    private static void Materials(StringBuilder text)
    {
        Camera camera = Utils.GetMainCamera();
        Vector3 eye = camera.transform.position;
        WaterVolume nearest = null;
        float best = float.MaxValue;

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile && tile.m_waterSurface && Distance(tile.transform.position, eye) < best)
            {
                best = Distance(tile.transform.position, eye);
                nearest = tile;
            }
        }

        if (!nearest)
        {
            text.Append("no sea tile of the game loaded\n");
            return;
        }

        Material game = nearest.m_waterSurface.sharedMaterial;
        Dictionary<string, string> basis = Properties(game);

        text.Append("game tile ").Append(ZoneName(nearest.transform.position)).Append(", all: ").Append(Join(basis)).Append('\n');

        MeshRenderer pond = null;
        best = float.MaxValue;

        foreach (MeshRenderer still in DryHollows.StillSurfaces())
        {
            if (still && Distance(still.transform.position, eye) < best)
            {
                best = Distance(still.transform.position, eye);
                pond = still;
            }
        }

        text.Append("nearest still surface: ").Append(pond ? ZoneName(pond.transform.position) + ", differs in: " + Differences(basis, pond.sharedMaterial) : "none").Append('\n');

        MeshRenderer far = null;
        best = float.MaxValue;

        foreach (KeyValuePair<long, MeshRenderer> copy in FarWaves.Copies())
        {
            if (Distance(copy.Value.transform.position, eye) < best)
            {
                best = Distance(copy.Value.transform.position, eye);
                far = copy.Value;
            }
        }

        text.Append("nearest far tile: ").Append(far ? ZoneName(far.transform.position) + ", differs in: " + Differences(basis, far.sharedMaterial) : "none").Append('\n');

        GameObject plane = GameObject.Find("_GameMain/_Environment/WaterPlane/watersurface");
        Renderer flat = plane ? plane.GetComponent<MeshRenderer>() : null;

        text.Append("the game's far sea: ").Append(flat ? "differs in: " + Differences(basis, flat.sharedMaterial) : "not found").Append('\n');
    }

    /// <summary>Follows lines from the camera across the screen to what they meet, and from the feet straight down.</summary>
    private static void Seen(StringBuilder text, Camera camera, Transform player)
    {
        Vector3 feet = player.position;
        string under;

        try
        {
            under = Point(feet, "straight down at the player", camera.transform.position, player);
        }
        catch (Exception e)
        {
            under = "could not be worked out: " + e.GetType().Name + ": " + e.Message;
        }

        text.Append("feet: ").Append(under).Append('\n');

        foreach (float[] spot in Lines)
        {
            string line;

            try
            {
                Ray ray = camera.ViewportPointToRay(new Vector3(spot[0], spot[1], 0f));

                line = Follow(ray.origin, ray.direction, out Vector3 met, out string kind)
                    ? Point(met, kind, camera.transform.position, player)
                    : "meets nothing within " + Farthest + " m (sky, or past the world's edge)";
            }
            catch (Exception e)
            {
                line = "could not be worked out: " + e.GetType().Name + ": " + e.Message;
            }

            text.AppendFormat(Plain, "{0:0.0}, {1:0.0}: ", spot[0], spot[1]).Append(line).Append('\n');
        }
    }

    /// <summary>Follows a line until it meets the ground or the water, whichever is higher there.</summary>
    private static bool Follow(Vector3 from, Vector3 way, out Vector3 met, out string kind)
    {
        met = from;
        kind = "";

        float before = 0f;
        float t = 0.5f;

        while (t <= Farthest)
        {
            Vector3 p = from + way * t;

            if (p.y <= Top(p))
            {
                float low = before;
                float high = t;

                for (int i = 0; i < 12; i++)
                {
                    float middle = (low + high) * 0.5f;
                    Vector3 q = from + way * middle;

                    if (q.y <= Top(q))
                    {
                        high = middle;
                    }
                    else
                    {
                        low = middle;
                    }
                }

                met = from + way * high;

                float ground = Ground(met, out _);
                float water = WaterAt(met, out _);

                kind = water >= ground ? "meets the water" : "meets the ground";

                return true;
            }

            before = t;
            t += Mathf.Max(0.5f, t * 0.02f);
        }

        return false;
    }

    private static float Top(Vector3 p)
    {
        return Mathf.Max(Ground(p, out _), WaterAt(p, out _));
    }

    /// <summary>The ground's height at a point: the loaded ground's, or the world's own where none is loaded.</summary>
    private static float Ground(Vector3 p, out string from)
    {
        Heightmap piece = Heightmap.FindHeightmap(p);

        if (piece && piece.GetWorldHeight(p, out float height))
        {
            from = "loaded ground";
            return height;
        }

        from = "world's own heights, not loaded";

        return WorldGenerator.instance != null ? WorldGenerator.instance.GetHeight(p.x, p.z) : float.NegativeInfinity;
    }

    /// <summary>The water's height at a point as the game answers it: its tile's, or the drawn sea's where it has no tile.</summary>
    private static float WaterAt(Vector3 p, out string from)
    {
        long zone = SeaRing.Key(SeaRing.ZoneOf(p.x, _zoneSize), SeaRing.ZoneOf(p.z, _zoneSize));

        if (TileByZone.TryGetValue(zone, out WaterVolume tile) && tile)
        {
            from = "its tile's answer";
            return tile.GetWaterSurface(p);
        }

        from = FarByZone.ContainsKey(zone) ? "a far tile, at the sea's level" : "no tile, the far sea's level";

        return WaterMover.SurfaceHeight;
    }

    /// <summary>Everything about one point: what is there, what the water there was worked out to be, and what is drawn over it.</summary>
    private static string Point(Vector3 p, string kind, Vector3 eye, Transform player)
    {
        StringBuilder text = new StringBuilder();
        float ground = Ground(p, out string groundFrom);
        float water = WaterAt(p, out string waterFrom);
        int zoneX = SeaRing.ZoneOf(p.x, _zoneSize);
        int zoneZ = SeaRing.ZoneOf(p.z, _zoneSize);
        long zone = SeaRing.Key(zoneX, zoneZ);

        text.AppendFormat(Plain, "{0} at x {1:0.0}, y {2:0.00}, z {3:0.0}, {4:0} m away, zone {5},{6}; ground {7:0.00} ({8}), water {9:0.00} ({10})",
            kind, p.x, p.y, p.z, Distance(p, eye), zoneX, zoneZ, ground, groundFrom, water, waterFrom);

        Heightmap piece = Heightmap.FindHeightmap(p);
        Material land = piece ? piece.m_materialInstance : null;

        if (land)
        {
            text.AppendFormat(Plain, "; ground drawn by {0}, its water level {1}", land.shader ? land.shader.name : "nothing",
                land.HasProperty(WaterLevelProperty) ? land.GetFloat(WaterLevelProperty).ToString("0.00", Plain) : "none");
            text.Append(", ").Append(WetGround.DescribeAt(piece, p));
        }

        if (TileByZone.TryGetValue(zone, out WaterVolume tile) && tile)
        {
            text.Append("; game tile: floating depths ").Append(Four(tile.m_normalizedDepth));

            if (tile.m_waterSurface)
            {
                float[] drawn = tile.m_waterSurface.sharedMaterial ? tile.m_waterSurface.sharedMaterial.GetFloatArray(DepthProperty) : null;

                text.Append(", tint and wave depths on its surface ").Append(Four(drawn)).Append(Blend(drawn, zoneX, zoneZ, p));
            }

            DryHollows.TileInfo shape = DryHollows.Info(tile);

            if (shape != null && shape.PondMaterial)
            {
                float[] still = shape.PondMaterial.GetFloatArray(DepthProperty);

                text.Append(", on its still surface ").Append(Four(still)).Append(Blend(still, zoneX, zoneZ, p)).Append(shape.PondActive ? " (shown)" : " (hidden)");
            }

            text.Append("; ").Append(DryHollows.DescribeAt(p));
        }
        else if (FarByZone.TryGetValue(zone, out MeshRenderer far) && far)
        {
            float[] drawn = far.sharedMaterial ? far.sharedMaterial.GetFloatArray(DepthProperty) : null;

            text.Append("; far tile: depths ").Append(Four(drawn)).Append(Blend(drawn, zoneX, zoneZ, p));
        }
        else
        {
            text.Append("; no tile here, only the game's flat far sea");
        }

        text.Append("; ").Append(WorldAt(p.x, p.z));

        string over = Covering(p, 4f, player);

        text.Append("; drawn over it: ").Append(over.Length == 0 ? "nothing see-through" : over);

        return text.ToString();
    }

    /// <summary>Every water volume the game has loaded: what it is, where its surfaces are drawn, and with what depths.</summary>
    private static void Tiles(StringBuilder text, Camera camera)
    {
        Vector3 eye = camera.transform.position;
        List<WaterVolume> tiles = new List<WaterVolume>();
        HashSet<WaterVolume> sea = new HashSet<WaterVolume>(WaterMover.SeaTilesNow);

        foreach (WaterVolume tile in WaterVolume.Instances)
        {
            if (tile)
            {
                tiles.Add(tile);
            }
        }

        tiles.Sort((a, b) => Distance(a.transform.position, eye).CompareTo(Distance(b.transform.position, eye)));

        foreach (WaterVolume tile in tiles)
        {
            Vector3 at = tile.transform.position;
            Renderer surface = tile.m_waterSurface;

            text.AppendFormat(Plain, "{0}, {1:0} m away, {2}: tile at y {3:0.00}", ZoneName(Middle(tile)), Distance(at, eye), sea.Contains(tile) ? "sea" : "not sea", at.y);

            if (surface)
            {
                Material material = surface.sharedMaterial;
                MeshFilter filter = surface.GetComponent<MeshFilter>();

                text.AppendFormat(Plain, "; surface at y {0:0.00}, {1}, {2}, from {3:0.00} to {4:0.00}, mesh {5} ({9} points); floating depths {6} (one depth {7:0.00}), on its material {8}; waves on the tile {10}",
                    surface.transform.position.y, surface.enabled && surface.gameObject.activeInHierarchy ? "on" : "off", surface.isVisible ? "in some camera's view" : "out of view",
                    surface.bounds.min.y, surface.bounds.max.y, filter && filter.sharedMesh ? filter.sharedMesh.name : "none",
                    Four(tile.m_normalizedDepth), tile.m_oneDepth, Four(material ? material.GetFloatArray(DepthProperty) : null),
                    filter && filter.sharedMesh ? filter.sharedMesh.vertexCount : 0, tile.m_useGlobalWind ? "on" : "off");
            }
            else
            {
                text.Append("; no surface");
            }

            DryHollows.TileInfo shape = DryHollows.Info(tile);

            if (shape == null)
            {
                text.Append("; all the game's water\n");
                continue;
            }

            text.AppendFormat(Plain, "; reshaped, cells: {0} sea, {1} still, {2} dried, {3} land", shape.Sea, shape.Still, shape.Dried, shape.Land);

            if (!float.IsNaN(shape.Low))
            {
                text.AppendFormat(Plain, ", its ponds hold {0:0.00} to {1:0.00}", shape.Low, shape.High);
            }

            text.AppendFormat(Plain, "; sea drawn for {0:0.00}, still for {1:0.00}{2}; sea surface uses {3} mesh",
                shape.SeaDrawn, shape.StillDrawn, shape.Moving ? ", still easing" : "", shape.OwnMesh ? "Living Sea's" : "the game's");

            if (shape.Pond)
            {
                Material still = shape.Pond.sharedMaterial;

                text.AppendFormat(Plain, "; still surface {0}, {1}, at y {2:0.00}, from {3:0.00} to {4:0.00}, depths {5}, differs from this tile's material in: {6}",
                    shape.PondActive ? "shown" : "hidden", shape.Pond.isVisible ? "in some camera's view" : "out of view", shape.Pond.transform.position.y,
                    shape.Pond.bounds.min.y, shape.Pond.bounds.max.y, Four(still ? still.GetFloatArray(DepthProperty) : null),
                    surface ? Differences(Properties(surface.sharedMaterial), still) : "no tile material");
            }
            else
            {
                text.Append("; no still surface");
            }

            text.Append('\n');
        }

        if (tiles.Count == 0)
        {
            text.Append("none loaded\n");
        }
    }

    private static void FarTiles(StringBuilder text, Camera camera)
    {
        Vector3 eye = camera.transform.position;
        List<KeyValuePair<long, MeshRenderer>> copies = FarWaves.Copies();

        copies.Sort((a, b) => Distance(a.Value.transform.position, eye).CompareTo(Distance(b.Value.transform.position, eye)));

        foreach (KeyValuePair<long, MeshRenderer> copy in copies)
        {
            MeshRenderer renderer = copy.Value;

            SeaRing.Unkey(copy.Key, out int x, out int z);
            text.AppendFormat(Plain, "{0},{1}, {2:0} m away: {3}, {4}, at y {5:0.00}, from {6:0.00} to {7:0.00}, depths {8}\n",
                x, z, Distance(renderer.transform.position, eye), renderer.gameObject.activeInHierarchy && renderer.enabled ? "on" : "off",
                renderer.isVisible ? "in some camera's view" : "out of view", renderer.transform.position.y, renderer.bounds.min.y, renderer.bounds.max.y,
                Four(renderer.sharedMaterial ? renderer.sharedMaterial.GetFloatArray(DepthProperty) : null));
        }

        if (copies.Count == 0)
        {
            text.Append("none\n");
        }
    }

    /// <summary>Lists water surfaces that are neither the game's tiles nor Living Sea's, and anything named a puddle.</summary>
    private static void Others(StringBuilder text)
    {
        HashSet<Renderer> known = new HashSet<Renderer>();

        foreach (WaterVolume tile in WaterVolume.Instances)
        {
            if (tile && tile.m_waterSurface)
            {
                known.Add(tile.m_waterSurface);
            }
        }

        foreach (MeshRenderer pond in DryHollows.StillSurfaces())
        {
            known.Add(pond);
        }

        foreach (KeyValuePair<long, MeshRenderer> copy in FarWaves.Copies())
        {
            known.Add(copy.Value);
        }

        int written = 0;

        foreach (Renderer drawn in _renderers ?? Renderers())
        {
            if (!drawn || known.Contains(drawn))
            {
                continue;
            }

            Material material = drawn.sharedMaterial;
            bool water = material && material.HasProperty(LodProperty);
            bool puddle = drawn.name.IndexOf("puddle", StringComparison.OrdinalIgnoreCase) >= 0 || (material && material.shader && material.shader.name.IndexOf("puddle", StringComparison.OrdinalIgnoreCase) >= 0);

            if (!water && !puddle)
            {
                continue;
            }

            text.AppendFormat(Plain, "'{0}' by {1} (queue {2}): {3}, {4}, at y {5:0.00}, reaching x {6:0} to {7:0}, y {8:0.00} to {9:0.00}, z {10:0} to {11:0}",
                Where(drawn.transform), material && material.shader ? material.shader.name : "nothing", material ? material.renderQueue : 0,
                drawn.enabled && drawn.gameObject.activeInHierarchy ? "on" : "off", drawn.isVisible ? "in some camera's view" : "out of view",
                drawn.transform.position.y, drawn.bounds.min.x, drawn.bounds.max.x, drawn.bounds.min.y, drawn.bounds.max.y, drawn.bounds.min.z, drawn.bounds.max.z);

            if (water)
            {
                text.Append("; its material: ").Append(Join(Properties(material)));
            }

            text.Append('\n');
            written++;
        }

        if (written == 0)
        {
            text.Append("none\n");
        }
    }

    /// <summary>Writes the events kept since the last snapshot, oldest first, and forgets them.</summary>
    private static void Changes(StringBuilder text)
    {
        if (Events.Count == 0)
        {
            text.Append("nothing\n");
            return;
        }

        foreach (string line in Events)
        {
            text.Append(line).Append('\n');
        }

        Events.Clear();
    }

    /// <summary>Where the sea is and what put it there, as seen from a point.</summary>
    internal static string SeaLine(Vector3 p)
    {
        WeatherPull w = TideState.Weather;

        return string.Format(Plain,
            "Sea {0:F2} m ({1:+0.00;-0.00} from the shoreline) at x {2:F0}, z {3:F0}, {4:F0} m from the center. " +
            "Tide {5:+0.00;-0.00}, after weather {6:+0.00;-0.00}, flood {7:+0.00;-0.00} m; rim {8:+0.00;-0.00}, " +
            "Ashlands {9:+0.00;-0.00}, wind {10:+0.00;-0.00}, breath {11:+0.00;-0.00}, boss {12:+0.00;-0.00} m; " +
            "Deep North hold {13:P0}, frozen {14:P0}. Land weather {15}, ocean {16}; clear {17:P0}, fog {18:P0}. " +
            "World: rim at {19:F0} m, stretch {20:F2}, {21}. {22} sea tiles, {23} plant patches.",
            TideState.Level, TideState.Level - TideState.VanillaSea, p.x, p.z, Mathf.Sqrt(p.x * p.x + p.z * p.z),
            TideState.Tide, TideState.Shaped, TideState.Flood, WorldTide.Edge, WorldTide.Ashlands, WorldTide.Wind,
            WorldTide.Breath, TideState.Boss, WorldTide.North, TideState.Frozen,
            Named(WeatherTide.LocalWeather), Named(WeatherTide.OceanWeather), w.Clear, w.Fog,
            WorldTide.Rim, ExpandWorldSizeCompat.Stretch,
            WorldGenCompat.CustomWorld ? "biomes from another generator" : "the game's own biomes",
            WaterMover.SeaTiles, WaterPlants.Patches);
    }

    /// <summary>What the search for hollows and ponds found last and what it has cost so far.</summary>
    internal static string HollowsLine()
    {
        return string.Format(Plain,
            "{0:0} m2 of water is left dry and {12:0} m2 stands still in {1} water tiles; of {2} bodies closed in by land {3} are dried and {13} are ponds or lakes standing at {14:0.00} to {15:0.00} m; kept {4} for their size, {5} for their depth, {6} for the swamp; looked {7} times, {8:0.0} ms on the game's thread ({9:0.00} at worst) and {10:0.0} ms beside it ({11:0.00} at worst).",
            DryHollows.DriedArea, DryHollows.TilesCut, DryHollows.Closed, DryHollows.Left, DryHollows.Large, DryHollows.Deep, DryHollows.InSwamp,
            DryHollows.Runs, Milliseconds(DryHollows.ThreadTicks), Milliseconds(DryHollows.ThreadWorst), Milliseconds(DryHollows.BesideTicks),
            Milliseconds(DryHollows.BesideWorst), DryHollows.StillArea, DryHollows.Held, DryHollows.StillLow, DryHollows.StillHigh);
    }

    /// <summary>How many far tiles are drawn and what working them out has cost so far.</summary>
    internal static string FarLine()
    {
        return string.Format(Plain,
            "{0} tiles of their own beside {1} of the game's, waves dying down from {2:0} m, flat sea from {3:0} m; worked out {4} times in {5:0.0} ms, {6:0.00} ms at worst; {7} heights read from the world; {8} tiles set again after the game started them.",
            FarWaves.Tiles, WaterMover.SeaTiles, FarWaves.FadeStart, FarWaves.Reach, FarWaves.Placements, Milliseconds(FarWaves.PlaceTicks),
            Milliseconds(FarWaves.PlaceWorst), FarWaves.HeightsRead, WaterMover.Redone);
    }

    /// <summary>What the map of the world's water covers and what it cost.</summary>
    internal static string WorldLine()
    {
        WorldWater.Map map = WorldSea.Map;

        if (map == null)
        {
            return WorldSea.Failed ? "the world's heights could not be read; lakes are told by the ground nearby" : "not ready yet";
        }

        if (map.Partial)
        {
            return string.Format(Plain, "nearby only so far: {0} x {0} cells read in {1:0.00} s; {2} bodies closed in, {3:0.00} km2",
                map.Side, WorldSea.ReadSeconds, map.ClosedBodies, map.ClosedCells * map.Spacing * map.Spacing / 1000000f);
        }

        float cell = map.Spacing * map.Spacing / 1000000f;

        return string.Format(Plain,
            "the world to {0:0} m at {1:0} m a cell is {2} x {2} cells, read{3} in {4:0.0} s and sorted in {5:0.00} s for an average sea of {6:0.00} m; {7:0.0} km2 of water is joined to the ocean and {8:0.0} km2 in {9} bodies is not, the largest {10:0.00} km2",
            map.Radius, map.Spacing, map.Side, WorldSea.FromFile ? " from the saved heights" : "", WorldSea.ReadSeconds, WorldSea.SortSeconds, map.Still,
            map.AttachedCells * cell, map.ClosedCells * cell, map.ClosedBodies, map.LargestClosed / 1000000f);
    }

    /// <summary>What the map of the world's water says of a point.</summary>
    private static string WorldAt(float x, float z)
    {
        WorldWater.Map map = WorldSea.Map;

        if (map == null)
        {
            return "world map not ready";
        }

        int cell = map.Cell(x, z);

        if (cell < 0)
        {
            return "world map: outside";
        }

        byte kind = map.Kind[cell];

        if (kind == WorldWater.Attached && map.Partial)
        {
            return "world map (nearby only): joined to its edge, not known yet";
        }

        if (kind == WorldWater.Attached)
        {
            return string.Format(Plain, "world map: joined to the ocean, narrowest {0:0} m from land, tide share {1:0.00}; its water is open to the ocean {2:0} m from land, waves {3:0.00}",
                map.Narrowest[cell], WorldWater.Share(map.Narrowest[cell]), map.Open[cell], WorldWater.Waves(map.Open[cell]));
        }

        return kind == WorldWater.Closed
            ? string.Format(Plain, "world map{0}: closed in, holds {1:0.00}", map.Partial ? " (nearby only)" : "", map.Holds[cell])
            : "world map: land";
    }

    /// <summary>The passes of drawing hung on a camera, by the point in the frame they run at.</summary>
    private static string Passes(Camera eye)
    {
        StringBuilder text = new StringBuilder();

        foreach (UnityEngine.Rendering.CameraEvent at in Enum.GetValues(typeof(UnityEngine.Rendering.CameraEvent)))
        {
            UnityEngine.Rendering.CommandBuffer[] buffers = eye.GetCommandBuffers(at);

            if (buffers.Length == 0)
            {
                continue;
            }

            text.Append(text.Length == 0 ? "" : "; ").Append(at).Append(": ");

            for (int i = 0; i < buffers.Length; i++)
            {
                text.Append(i == 0 ? "" : ", ").Append(string.IsNullOrEmpty(buffers[i].name) ? "(no name)" : buffers[i].name);
            }
        }

        return text.Length == 0 ? "none" : text.ToString();
    }

    /// <summary>
    ///     Every renderer in the scene and Living Sea's own surfaces, which the scene search leaves out: Unity's
    ///     FindObjectsByType does not return objects marked DontSave.
    /// </summary>
    private static List<Renderer> Renderers()
    {
        List<Renderer> all = new List<Renderer>(UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None));
        HashSet<Renderer> seen = new HashSet<Renderer>(all);

        foreach (MeshRenderer pond in DryHollows.StillSurfaces())
        {
            if (seen.Add(pond))
            {
                all.Add(pond);
            }
        }

        foreach (KeyValuePair<long, MeshRenderer> copy in FarWaves.Copies())
        {
            if (seen.Add(copy.Value))
            {
                all.Add(copy.Value);
            }
        }

        return all;
    }

    /// <summary>Lists the see-through surfaces whose area covers a spot and that lie within so many meters of its height, leaving out the player and wide surfaces other than water.</summary>
    private static string Covering(Vector3 at, float within, Transform skip)
    {
        SortedDictionary<string, int> found = new SortedDictionary<string, int>(StringComparer.Ordinal);

        foreach (Renderer drawn in _renderers ?? Renderers())
        {
            if (!drawn || !drawn.enabled || !drawn.gameObject.activeInHierarchy || (skip && drawn.transform.IsChildOf(skip)))
            {
                continue;
            }

            Material material = drawn.sharedMaterial;

            if (!material || !material.shader)
            {
                continue;
            }

            bool water = material.HasProperty(LodProperty);

            if (!water && (drawn.bounds.size.x > 300f || material.renderQueue < 2450))
            {
                continue;
            }

            Bounds box = drawn.bounds;

            if (at.x < box.min.x || at.x > box.max.x || at.z < box.min.z || at.z > box.max.z || box.min.y > at.y + within || box.max.y < at.y - within)
            {
                continue;
            }

            Transform t = drawn.transform;
            string path = t.name;

            for (int up = 0; up < 2 && t.parent; up++)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }

            string entry = string.Format(Plain, "'{0}' by {1} (queue {2}) at y {3:0.00}, reaching {4:0.00} to {5:0.00}",
                path, material.shader.name, material.renderQueue, drawn.transform.position.y, box.min.y, box.max.y);

            if (water)
            {
                entry += string.Format(Plain, ", far sea {0:0}, waves {1:0}, seen to {2:0}, bend {3:0.000} at most {4:0.000}",
                    material.GetFloat(LodProperty), material.HasProperty(GlobalWindProperty) ? material.GetFloat(GlobalWindProperty) : 0f, material.GetFloat(ReachProperty),
                    material.GetFloat(RefractionScaleProperty), material.GetFloat(RefractionMaxProperty));
            }

            found.TryGetValue(entry, out int count);
            found[entry] = count + 1;
        }

        StringBuilder text = new StringBuilder();
        int shown = 0;

        foreach (KeyValuePair<string, int> pair in found)
        {
            if (shown++ == 20)
            {
                text.Append("; and more");
                break;
            }

            text.Append(shown > 1 ? "; " : "").Append(pair.Value > 1 ? pair.Value + " x " : "").Append(pair.Key);
        }

        return text.ToString();
    }

    private static double Milliseconds(long ticks)
    {
        return ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    /// <summary>Remembers which tile covers which zone, for this snapshot's lookups.</summary>
    private static void Index()
    {
        TileByZone.Clear();
        FarByZone.Clear();

        foreach (WaterVolume tile in WaterVolume.Instances)
        {
            if (!tile)
            {
                continue;
            }

            Vector3 middle = Middle(tile);
            long zone = SeaRing.Key(SeaRing.ZoneOf(middle.x, _zoneSize), SeaRing.ZoneOf(middle.z, _zoneSize));

            // A sea tile wins over a lake or river volume in the same zone, as it is the one Living Sea moves.
            if (!TileByZone.ContainsKey(zone) || tile.m_heightmap)
            {
                TileByZone[zone] = tile;
            }
        }

        foreach (KeyValuePair<long, MeshRenderer> copy in FarWaves.Copies())
        {
            FarByZone[copy.Key] = copy.Value;
        }
    }

    private static Vector3 Middle(WaterVolume tile)
    {
        return tile.m_heightmap ? tile.m_heightmap.transform.position : tile.transform.position;
    }

    /// <summary>Every property of a material's shader with its value, and the queue, keywords and corner depths.</summary>
    private static Dictionary<string, string> Properties(Material material)
    {
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);

        if (!material)
        {
            values["material"] = "none";
            return values;
        }

        Shader shader = material.shader;

        values["shader"] = shader ? shader.name : "none";
        values["queue"] = material.renderQueue.ToString(Plain);
        values["keywords"] = string.Join(" ", material.shaderKeywords ?? new string[0]);
        values["_depth"] = Four(material.GetFloatArray(DepthProperty));

        if (!shader)
        {
            return values;
        }

        for (int i = 0, count = shader.GetPropertyCount(); i < count; i++)
        {
            string name = shader.GetPropertyName(i);
            int id = Shader.PropertyToID(name);
            string type = shader.GetPropertyType(i).ToString();
            string value;

            switch (type)
            {
                case "Color":
                    Color c = material.GetColor(id);
                    value = string.Format(Plain, "{0:0.###} {1:0.###} {2:0.###} {3:0.###}", c.r, c.g, c.b, c.a);
                    break;
                case "Vector":
                    Vector4 v = material.GetVector(id);
                    value = string.Format(Plain, "{0:0.###} {1:0.###} {2:0.###} {3:0.###}", v.x, v.y, v.z, v.w);
                    break;
                case "Texture":
                    Texture texture = material.GetTexture(id);
                    value = texture ? texture.name : "none";
                    break;
                default:
                    value = material.GetFloat(id).ToString("0.####", Plain);
                    break;
            }

            values[name] = value;
        }

        return values;
    }

    private static string Differences(Dictionary<string, string> basis, Material other)
    {
        Dictionary<string, string> values = Properties(other);
        List<string> differ = new List<string>();

        foreach (KeyValuePair<string, string> pair in values)
        {
            if (!basis.TryGetValue(pair.Key, out string before) || before != pair.Value)
            {
                differ.Add(pair.Key + " " + (before ?? "unset") + " -> " + pair.Value);
            }
        }

        foreach (KeyValuePair<string, string> pair in basis)
        {
            if (!values.ContainsKey(pair.Key))
            {
                differ.Add(pair.Key + " " + pair.Value + " -> unset");
            }
        }

        differ.Sort(StringComparer.Ordinal);

        return differ.Count == 0 ? "nothing" : string.Join("; ", differ.ToArray());
    }

    private static string Join(Dictionary<string, string> values)
    {
        List<string> parts = new List<string>();

        foreach (KeyValuePair<string, string> pair in values)
        {
            parts.Add(pair.Key + " " + pair.Value);
        }

        parts.Sort(StringComparer.Ordinal);

        return string.Join("; ", parts.ToArray());
    }

    private static string Four(float[] depth)
    {
        return depth == null || depth.Length < 4 ? "unset" : string.Format(Plain, "{0:0.00} {1:0.00} {2:0.00} {3:0.00}", depth[0], depth[1], depth[2], depth[3]);
    }

    /// <summary>The depth a tile's four corners give a point, blended as the game's own Heightmap.GetOceanDepth blends them.</summary>
    private static string Blend(float[] depth, int zoneX, int zoneZ, Vector3 p)
    {
        if (depth == null || depth.Length < 4)
        {
            return "";
        }

        float half = _zoneSize * 0.5f;
        float u = Mathf.Clamp01((p.x - (zoneX * _zoneSize - half)) / _zoneSize);
        float v = Mathf.Clamp01((p.z - (zoneZ * _zoneSize - half)) / _zoneSize);
        float south = Mathf.Lerp(depth[3], depth[2], u);
        float north = Mathf.Lerp(depth[0], depth[1], u);

        return string.Format(Plain, " (here {0:0.00})", Mathf.Lerp(south, north, v));
    }

    private static string Where(Transform t)
    {
        StringBuilder path = new StringBuilder(t.name);

        for (Transform up = t.parent; up; up = up.parent)
        {
            path.Insert(0, up.name + "/");
        }

        return path.ToString();
    }

    private static string Named(string weather)
    {
        return string.IsNullOrEmpty(weather) ? "none" : weather;
    }

    private static float Distance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dy = a.y - b.y;
        float dz = a.z - b.z;

        return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private static string Stamp()
    {
        return DateTime.Now.ToString("HH:mm:ss.fff", Plain);
    }

    private static void Write(string text)
    {
        if (_failed)
        {
            return;
        }

        try
        {
            if (_file == null)
            {
                string path = FilePath;
                string previous = System.IO.Path.ChangeExtension(path, ".prev.log");

                if (File.Exists(path))
                {
                    File.Copy(path, previous, true);
                }

                _file = new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = true };
                _file.WriteLine("Living Sea water snapshots, started " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Plain) + ".");
            }

            _file.WriteLine(text);
        }
        catch (Exception e)
        {
            _failed = true;
            Log.LogWarning("The water snapshot could not be written to " + FilePath + ": " + e.Message);
        }
    }
}
