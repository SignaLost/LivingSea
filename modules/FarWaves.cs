using System;
using System.Collections.Generic;
using LivingSea.Common;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     The game draws waves only on the water tiles of loaded zones and a flat sea beyond a set distance, and in
///     a storm the two do not meet. This draws waves a little farther on water tiles of its own, which have no
///     ground, objects or physics, and lets the waves die down toward their far edge, where the flat sea takes
///     over. Only what is drawn changes: the water things float on is the game's own, untouched.
/// </summary>
internal static class FarWaves
{
    /// <summary>One drawn-only water tile over a zone the game has not loaded.</summary>
    private sealed class Tile
    {
        internal GameObject Object;
        internal MeshRenderer Renderer;
        internal Material Material;
        internal bool Wanted;
    }

    private static readonly int DepthProperty = Shader.PropertyToID("_depth");
    private static readonly int WaterTimeProperty = Shader.PropertyToID("_WaterTime");
    private static readonly int GlobalWindProperty = Shader.PropertyToID("_UseGlobalWind");
    private static readonly int ReachProperty = Shader.PropertyToID("_VisibleMaxDistance");

    private static readonly Dictionary<long, Tile> Ring = new Dictionary<long, Tile>();
    private static readonly Stack<Tile> Spare = new Stack<Tile>();
    private static readonly Dictionary<long, float> RealDepth = new Dictionary<long, float>();
    private static readonly Dictionary<long, float> Ground = new Dictionary<long, float>();
    private static readonly HashSet<long> RealZones = new HashSet<long>();
    private static readonly List<long> Zones = new List<long>();
    private static readonly List<long> Dropped = new List<long>();
    private static readonly float[] Shaded = new float[4];

    private static MaterialPropertyBlock _block;
    private static Vector3 _at;
    private static bool _placed;
    private static bool _stale = true;
    private static bool _drawn;
    private static bool _groundFailed;
    private static bool _cannotDraw;
    private static float _start;
    private static float _end;
    private static float _size;
    private static float _delta;
    private static float _lookNext;

    /// <summary>Meters from the camera at which the flat far sea takes over, or 0 while the far waves are not drawn.</summary>
    internal static float Reach => Ring.Count > 0 ? _end : 0f;

    internal static int Tiles => Ring.Count;

    /// <summary>Meters from the camera at which the waves start to die down.</summary>
    internal static float FadeStart => _start;

    /// <summary>Times the far tiles were placed, the stopwatch ticks it took in all and at worst, and heights read from the world for them.</summary>
    internal static int Placements { get; private set; }

    internal static long PlaceTicks { get; private set; }

    internal static long PlaceWorst { get; private set; }

    internal static int HeightsRead { get; private set; }

    /// <summary>Every far tile drawn now, by its zone's key.</summary>
    internal static List<KeyValuePair<long, MeshRenderer>> Copies()
    {
        List<KeyValuePair<long, MeshRenderer>> copies = new List<KeyValuePair<long, MeshRenderer>>();

        foreach (KeyValuePair<long, Tile> pair in Ring)
        {
            if (pair.Value.Renderer)
            {
                copies.Add(new KeyValuePair<long, MeshRenderer>(pair.Key, pair.Value.Renderer));
            }
        }

        return copies;
    }

    /// <summary>Has the far tiles take on the look of the game's water in the next frame, after another mod has restyled it.</summary>
    internal static void Restyled()
    {
        _lookNext = 0f;
    }

    /// <summary>Asks for the far waves to be worked out again, after the tiles' depths or number have changed.</summary>
    internal static void Stale()
    {
        _stale = true;
    }

    /// <summary>Keeps the far waves around the camera; called each frame once the sea has been moved.</summary>
    internal static void Apply(float delta)
    {
        Camera camera = Utils.GetMainCamera();

        if (!Cfg.Enabled.Value || !camera || !ZNet.instance || !ZoneSystem.instance)
        {
            Clear();

            return;
        }

        float size = ZoneSystem.instance.m_zoneSize;
        float start = ZNet.instance.GetSyncedSimulationDistance().NearSimulationDistance * size + Tuning.FarWaveFull;
        float end = start + Tuning.FarWaveFade;
        Vector3 at = camera.transform.position;
        float dx = at.x - _at.x;
        float dz = at.z - _at.z;

        if (_stale || !_placed || end != _end || size != _size || dx * dx + dz * dz >= Tuning.FarWaveStep * Tuning.FarWaveStep)
        {
            bool reach = end != _end;

            _start = start;
            _end = end;
            _size = size;
            _delta = delta;
            _at = at;
            _placed = true;
            _stale = false;

            long began = System.Diagnostics.Stopwatch.GetTimestamp();

            Place();

            long took = System.Diagnostics.Stopwatch.GetTimestamp() - began;

            Placements++;
            PlaceTicks += took;
            PlaceWorst = Math.Max(PlaceWorst, took);

            bool drawn = Ring.Count > 0;

            // The game's water surfaces are told when the far waves appear or their reach changes, and handed
            // back to the game when the far waves go.
            if (drawn && (reach || !_drawn))
            {
                foreach (Water water in Water.Instances)
                {
                    SetReach(water);
                }
            }
            else if (!drawn && _drawn)
            {
                Water.ApplySettingsOnAll();
            }

            _drawn = drawn;
        }

        float time = WaterVolume.s_waterTime;
        float y = WaterMover.SurfaceHeight;
        Material look = null;

        if (Time.unscaledTime >= _lookNext)
        {
            _lookNext = Time.unscaledTime + Tuning.LookSeconds;
            look = AnyLook();
        }

        foreach (Tile tile in Ring.Values)
        {
            if (look)
            {
                Look(tile.Material, look, 1f);
            }

            // The game hands its own tiles the time each frame; these are not among them.
            tile.Material.SetFloat(WaterTimeProperty, time);

            Vector3 p = tile.Object.transform.position;

            if (p.y != y)
            {
                p.y = y;
                tile.Object.transform.position = p;
            }
        }
    }

    /// <summary>
    ///     Copies how a game tile's water is drawn onto one of Living Sea's own surfaces, keeping that surface's
    ///     own depths and waves. Other mods restyle the game's water materials after a copy has been made (Valheim
    ///     Visuals does every 5 s, and only on the game's tiles), so a copy made from a tile that had just loaded
    ///     would otherwise keep the game's plain look beside tiles drawn in the restyled one.
    /// </summary>
    internal static void Look(Material copy, Material source, float wind)
    {
        if (!copy || !source || copy == source)
        {
            return;
        }

        float[] depth = copy.GetFloatArray(DepthProperty);

        copy.CopyPropertiesFromMaterial(source);

        if (depth != null)
        {
            copy.SetFloatArray(DepthProperty, depth);
        }

        copy.SetFloat(GlobalWindProperty, wind);
    }

    /// <summary>The material of any game sea tile loaded now, or null.</summary>
    private static Material AnyLook()
    {
        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile && tile.m_waterSurface && tile.m_waterSurface.sharedMaterial)
            {
                return tile.m_waterSurface.sharedMaterial;
            }
        }

        return null;
    }

    /// <summary>
    ///     Hands a game tile's wave depths to its material, lowered where the tile reaches into the stretch the
    ///     waves die down over. The tile's own depths, which the floating is worked out from, are not changed.
    /// </summary>
    internal static void Shade(WaterVolume tile)
    {
        float[] depth = tile.m_normalizedDepth;
        bool lowered = false;

        if (_placed && _end > 0f)
        {
            Vector3 p = tile.transform.position;
            int zoneX = SeaRing.ZoneOf(p.x, _size);
            int zoneZ = SeaRing.ZoneOf(p.z, _size);

            for (int i = 0; i < 4; i++)
            {
                float share = Share(zoneX, zoneZ, i);

                Shaded[i] = depth[i] * share;
                lowered |= share < 1f;
            }
        }

        tile.m_waterSurface.material.SetFloatArray(DepthProperty, lowered ? Shaded : depth);
        DryHollows.Shade(tile, lowered ? Shaded : depth);
    }

    /// <summary>Sets how far the game's water reaches before its flat sea takes over, on one of its water surfaces.</summary>
    internal static void SetReach(Water water)
    {
        if (water && _end > 0f && Ring.Count > 0)
        {
            SetReach(water.GetComponent<MeshRenderer>());
        }
    }

    /// <summary>Forgets the last world's far waves when another is entered.</summary>
    internal static void Reset()
    {
        Clear();
        Ground.Clear();
        _groundFailed = false;
        _cannotDraw = false;
        Placements = HeightsRead = 0;
        PlaceTicks = PlaceWorst = 0;
    }

    private static void Place()
    {
        WaterVolume template = null;

        RealDepth.Clear();
        RealZones.Clear();

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (!tile || !tile.m_waterSurface)
            {
                continue;
            }

            Vector3 p = tile.transform.position;
            int zoneX = SeaRing.ZoneOf(p.x, _size);
            int zoneZ = SeaRing.ZoneOf(p.z, _size);

            RealZones.Add(SeaRing.Key(zoneX, zoneZ));

            for (int i = 0; i < 4; i++)
            {
                RealDepth[SeaRing.CornerKey(zoneX, zoneZ, i)] = tile.m_normalizedDepth[i];
            }

            if (!template)
            {
                template = tile;
            }
        }

        foreach (Tile tile in Ring.Values)
        {
            tile.Wanted = false;
        }

        if (template)
        {
            SeaRing.ZonesWithin(_at.x, _at.z, _end, _size, Zones);

            foreach (long zone in Zones)
            {
                if (!RealZones.Contains(zone))
                {
                    Cover(zone, template);
                }
            }
        }

        foreach (KeyValuePair<long, Tile> pair in Ring)
        {
            if (!pair.Value.Wanted)
            {
                Dropped.Add(pair.Key);
            }
        }

        foreach (long zone in Dropped)
        {
            Ring[zone].Object.SetActive(false);
            Spare.Push(Ring[zone]);
            Ring.Remove(zone);
        }

        Dropped.Clear();

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile && tile.m_waterSurface)
            {
                Shade(tile);

                if (Ring.Count > 0)
                {
                    SetReach(tile.m_waterSurface);
                }
            }
        }
    }

    /// <summary>Puts a drawn-only tile over a zone and gives it its waves.</summary>
    private static void Cover(long zone, WaterVolume template)
    {
        SeaRing.Unkey(zone, out int zoneX, out int zoneZ);

        if (!Ring.TryGetValue(zone, out Tile tile))
        {
            tile = Spare.Count > 0 ? Spare.Pop() : _cannotDraw ? null : Make(template);

            if (tile == null)
            {
                // Said once by Make; not tried again in this world.
                _cannotDraw = true;

                return;
            }

            // A game tile's surface may sit off the zone's middle; the copy keeps the same offset.
            Vector3 offset = template.m_waterSurface.transform.position - template.transform.position;

            tile.Object.transform.position = new Vector3(zoneX * _size + offset.x, WaterMover.SurfaceHeight, zoneZ * _size + offset.z);
            tile.Object.SetActive(true);
            Ring.Add(zone, tile);
            SetReach(tile.Renderer);
        }

        tile.Wanted = true;

        for (int i = 0; i < 4; i++)
        {
            long corner = SeaRing.CornerKey(zoneX, zoneZ, i);

            SeaRing.CornerAt(zoneX, zoneZ, i, _size, out float x, out float z);

            // Where a game tile meets this one, its depth is used, so the two surfaces join exactly.
            float depth = RealDepth.TryGetValue(corner, out float real) ? real : GroundDepth(corner, x, z) * WorldSea.Waves(x, z);

            Shaded[i] = depth * Share(zoneX, zoneZ, i);
        }

        tile.Material.SetFloatArray(DepthProperty, Shaded);
    }

    /// <summary>Returns a copy of a game tile's water surface that is only drawn.</summary>
    private static Tile Make(WaterVolume template)
    {
        try
        {
            GameObject copy = Copy(template, "Living Sea far waves", out MeshRenderer renderer, out Material material);

            return copy ? new Tile { Object = copy, Renderer = renderer, Material = material } : null;
        }
        catch (Exception e)
        {
            Log.LogWarning("The far waves could not be drawn: " + e.Message);

            return null;
        }
    }

    /// <summary>
    ///     Copies a game tile's water surface with only its drawing left on it and the game's own mesh, or
    ///     returns null where it has nothing to draw with.
    /// </summary>
    internal static GameObject Copy(WaterVolume template, string name, out MeshRenderer renderer, out Material material)
    {
        GameObject source = template.m_waterSurface.gameObject;
        GameObject copy = UnityEngine.Object.Instantiate(source);

        renderer = null;
        material = null;
        copy.name = name;
        copy.hideFlags = HideFlags.DontSave;
        copy.transform.rotation = source.transform.rotation;
        copy.transform.localScale = source.transform.lossyScale;

        // Only the drawing is wanted: no trigger, no floating, nothing of the zone it was copied from.
        foreach (Component part in copy.GetComponentsInChildren<Component>(true))
        {
            if (!(part is Transform) && !(part is MeshFilter) && !(part is MeshRenderer) && !(part is Water))
            {
                UnityEngine.Object.Destroy(part);
            }
        }

        // The tile copied may have had its water's mesh reshaped; the copy starts from the game's own.
        MeshFilter filter = copy.GetComponent<MeshFilter>();
        Mesh whole = DryHollows.Whole(template);

        if (filter && whole)
        {
            filter.sharedMesh = whole;
        }

        renderer = copy.GetComponent<MeshRenderer>();

        if (!renderer)
        {
            UnityEngine.Object.Destroy(copy);

            return null;
        }

        material = renderer.material;
        material.SetFloat(GlobalWindProperty, 1f);

        return copy;
    }

    /// <summary>Returns the share of the waves left at a zone's corner, by its distance from the camera.</summary>
    private static float Share(int zoneX, int zoneZ, int corner)
    {
        SeaRing.CornerAt(zoneX, zoneZ, corner, _size, out float x, out float z);

        float dx = x - _at.x;
        float dz = z - _at.z;

        return SeaRing.Fade(Mathf.Sqrt(dx * dx + dz * dz), _start, _end);
    }

    /// <summary>
    ///     Returns the wave depth at a corner no loaded zone reaches, from the world's own heights, worked out as
    ///     the game does for its tiles and remembered.
    /// </summary>
    private static float GroundDepth(long corner, float x, float z)
    {
        if (!Ground.TryGetValue(corner, out float below))
        {
            below = WaterMover.DepthScale;

            if (!_groundFailed)
            {
                try
                {
                    below = Mathf.Max(0f, TideState.VanillaSea - WorldGenerator.instance.GetHeight(x, z));
                }
                catch (Exception e)
                {
                    // Another world generator may not answer; the far waves are then drawn as over deep water.
                    _groundFailed = true;
                    Log.LogWarning("The far waves take the sea for deep everywhere: the world's heights could not be read (" + e.Message + ").");
                }
            }

            if (Ground.Count >= Tuning.FarWaveCornersKept)
            {
                Ground.Clear();
            }

            Ground[corner] = below;
            HeightsRead++;
        }

        return Mathf.Clamp01((below + _delta) / WaterMover.DepthScale);
    }

    private static void SetReach(Renderer renderer)
    {
        if (!renderer || _end <= 0f)
        {
            return;
        }

        if (_block == null)
        {
            _block = new MaterialPropertyBlock();
        }

        renderer.GetPropertyBlock(_block);
        _block.SetFloat(ReachProperty, _end);
        renderer.SetPropertyBlock(_block);
    }

    /// <summary>Takes the far waves away and hands the water's reach back to the game.</summary>
    private static void Clear()
    {
        if (!_placed && Ring.Count == 0 && Spare.Count == 0)
        {
            return;
        }

        foreach (Tile tile in Ring.Values)
        {
            Remove(tile);
        }

        while (Spare.Count > 0)
        {
            Remove(Spare.Pop());
        }

        Ring.Clear();
        RealDepth.Clear();
        RealZones.Clear();
        _placed = false;
        _stale = true;
        _drawn = false;
        _end = 0f;

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile && tile.m_waterSurface)
            {
                Shade(tile);
            }
        }

        if (ZNet.instance && ZoneSystem.instance)
        {
            Water.ApplySettingsOnAll();
        }
    }

    private static void Remove(Tile tile)
    {
        if (tile.Material)
        {
            UnityEngine.Object.Destroy(tile.Material);
        }

        if (tile.Object)
        {
            UnityEngine.Object.Destroy(tile.Object);
        }
    }
}
