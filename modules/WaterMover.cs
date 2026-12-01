using System.Collections.Generic;
using LivingSea.Common;
using LivingSea.Compatibility;
using LivingSea.Core;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     Moves the sea. Boats, swimmers, fish and floating items take the water height from the water tiles' transforms,
///     so moving the tiles moves the physics and the drawn surface together. The far sea past the loaded zones is the
///     <c>WaterPlane</c>, which FarLands parents its own far sea to. FarWaves draws the stretch in between.
/// </summary>
internal static class WaterMover
{
    internal struct Baseline
    {
        internal float TileY;
        internal float SurfaceY;
        internal bool SurfaceFollowsTile;
    }

    private static readonly Dictionary<WaterVolume, Baseline> Sea = new Dictionary<WaterVolume, Baseline>();
    private static readonly HashSet<WaterVolume> NotSea = new HashSet<WaterVolume>();
    private static readonly List<WaterVolume> Gone = new List<WaterVolume>();

    private static Transform _plane;
    private static float _planeY;
    private static bool _searched;
    private static bool _sharing;

    private static float _moved = float.NaN;
    private static float _surfaceBase = TideState.VanillaSea;
    private static int _tiles = -1;

    private const int SweepFrames = 30;

    /// <summary>The sea must move this far before wave depths are sent again.</summary>
    private const float ResendStep = 0.02f;

    /// <summary>How far the sea moves, in meters, before the ground's damp look is moved after it: small enough that its edge creeps instead of stepping.</summary>
    private const float ShoreStep = 0.001f;

    /// <summary>The game measures a tile's depth in tens of meters.</summary>
    internal const float DepthScale = 10f;

    private static readonly int WaterLevelProperty = Shader.PropertyToID("_WaterLevel");

    private static float _depthAt = float.NaN;
    private static float _shoreAt = float.NaN;

    internal static int SeaTiles => Sea.Count;

    /// <summary>Tiles whose depths were set again after the game started them, which overwrites them.</summary>
    internal static int Redone { get; private set; }

    /// <summary>The game's sea tiles known so far.</summary>
    internal static Dictionary<WaterVolume, Baseline>.KeyCollection SeaTilesNow => Sea.Keys;

    /// <summary>The height the sea's drawn surface stands at now.</summary>
    internal static float SurfaceHeight { get; private set; } = TideState.VanillaSea;

    /// <summary>How far the sea's tiles stand from where the game put them.</summary>
    internal static float Moved => float.IsNaN(_moved) ? 0f : _moved;

    /// <summary>The height the drawn surface of water at a given level stands at.</summary>
    internal static float SurfaceAt(float level)
    {
        return _surfaceBase + level - TideState.VanillaSea;
    }

    internal static void Apply(float level)
    {
        // Each tile carries a trigger collider, and moving a collider costs the physics engine work, so the tiles
        // are moved a few millimeters at a time and left alone in between. A sweep twice a second catches a tile
        // that loaded as another unloaded.
        float delta = Mathf.Round((level - TideState.VanillaSea) / Tuning.TileStep) * Tuning.TileStep;
        int tiles = WaterVolume.Instances.Count;
        bool sweep = Time.frameCount % SweepFrames == 0;

        if (delta != _moved || tiles != _tiles || sweep)
        {
            // A zone coming or going changes which zones the far waves have to cover.
            if (tiles != _tiles)
            {
                FarWaves.Stale();
                DryHollows.Stale();
            }

            _moved = delta;
            _tiles = tiles;
            bool depths = float.IsNaN(_depthAt) || Mathf.Abs(delta - _depthAt) >= ResendStep;

            if (depths)
            {
                _depthAt = delta;
            }

            MoveTiles(delta, depths);
            MovePlane(delta, sweep);

            if (depths)
            {
                WaterSnapshot.Event(string.Format(System.Globalization.CultureInfo.InvariantCulture, "wave and tint depths of {0} sea tiles worked out again, the sea {1:+0.00;-0.00} m from the game's", Sea.Count, delta));
                FarWaves.Stale();
                DryHollows.Stale();
            }
        }

        SurfaceHeight = _surfaceBase + delta;
        FarWaves.Apply(delta);

        WetGround.Apply(level);
        ShadeShore(level, sweep);
        DryHollows.Apply(level, TideState.Still, TideState.FloodRise);

        ShareLevel(level);

        if (Time.frameCount % 600 == 0)
        {
            Prune();
        }
    }

    /// <summary>
    ///     Measures a sea tile's depths again once the game has set them up. The game does that in the tile's
    ///     Start, which can come after the tile was first seen here, and it measures from its own sea level and
    ///     hands the tile's material whole waves.
    /// </summary>
    internal static void Started(WaterVolume tile)
    {
        if (float.IsNaN(_moved) || !tile || !Sea.ContainsKey(tile))
        {
            return;
        }

        SetDepth(tile, _moved);
        FarWaves.Stale();
        Redone++;
    }

    /// <summary>Has every tile's wave depth worked out again, for when the map of the world's water has changed.</summary>
    internal static void Stale()
    {
        _depthAt = float.NaN;
    }

    /// <summary>Forgets the last world's water when another is entered.</summary>
    internal static void Reset()
    {
        Sea.Clear();
        NotSea.Clear();
        FarWaves.Reset();
        DryHollows.Reset();
        WetGround.Reset();
        _surfaceBase = TideState.VanillaSea;
        _plane = null;
        _searched = false;
        _sharing = false;
        _moved = float.NaN;
        _tiles = -1;
        _depthAt = float.NaN;
        _shoreAt = float.NaN;
    }

    private static void MoveTiles(float delta, bool depths)
    {
        foreach (WaterVolume tile in WaterVolume.Instances)
        {
            if (!tile || NotSea.Contains(tile))
            {
                continue;
            }

            if (!Sea.TryGetValue(tile, out Baseline b))
            {
                if (!IsSea(tile))
                {
                    NotSea.Add(tile);
                    continue;
                }

                b = Capture(tile);
                Sea.Add(tile, b);
                SetDepth(tile, delta);
                FarWaves.Stale();
            }
            else if (depths)
            {
                SetDepth(tile, delta);
            }

            SetY(tile.transform, b.TileY + delta);

            if (!b.SurfaceFollowsTile && tile.m_waterSurface)
            {
                SetY(tile.m_waterSurface.transform, b.SurfaceY + delta);
            }
        }
    }

    /// <summary>
    ///     Measures a tile's depth at its four corners from the tide instead of the game's sea level, which is what
    ///     the game sizes its waves by.
    /// </summary>
    private static void SetDepth(WaterVolume tile, float delta)
    {
        float[] ground = tile.m_heightmap.GetOceanDepth();
        float[] depth = tile.m_normalizedDepth;

        if (ground == null || depth == null || ground.Length < 4 || depth.Length < 4)
        {
            return;
        }

        Vector3 middle = tile.m_heightmap.transform.position;
        float half = tile.m_heightmap.m_width * tile.m_heightmap.m_scale * 0.5f;

        for (int i = 0; i < 4; i++)
        {
            // The game sizes its waves by this depth, drawn and felt alike, so water behind a narrow channel is
            // given less of it. The corners run as the game's do: west and east along the north, then east and west along the south.
            float x = middle.x + (i == 1 || i == 2 ? half : -half);
            float z = middle.z + (i < 2 ? half : -half);

            depth[i] = Mathf.Clamp01((ground[i] + delta) / DepthScale) * WorldSea.Waves(x, z);
        }

        // As the game does: one figure for the whole tile where the corners agree.
        bool flat = depth[0].Equals(depth[2]) && depth[1].Equals(depth[3]) && depth[0].Equals(depth[1]);
        tile.m_oneDepth = flat ? depth[0] : -1f;
        FarWaves.Shade(tile);
    }

    /// <summary>
    ///     Tells the terrain's material where the water stands, which is where its damp look begins: for every
    ///     loaded piece when the sea has moved, and again on each sweep for pieces that are new or whose shader
    ///     another mod has changed. Only once the terrain shader's sand no longer follows the same value, and
    ///     only on the game's own shader; everything else keeps the game's level.
    /// </summary>
    private static void ShadeShore(float level, bool sweep)
    {
        float wanted = Cfg.Enabled.Value && Cfg.WetShore.Value && TerrainShader.SandFixed ? WetGround.MaterialLevel(level) : TideState.VanillaSea;
        bool moved = float.IsNaN(_shoreAt) || Mathf.Abs(wanted - _shoreAt) >= ShoreStep;

        if (!moved && !sweep)
        {
            return;
        }

        // Untouched until the setting or the tide first asks for something other than the game's own level.
        if (float.IsNaN(_shoreAt) && wanted == TideState.VanillaSea)
        {
            return;
        }

        if (moved)
        {
            _shoreAt = wanted;
        }

        foreach (Heightmap piece in Heightmap.GetAllHeightmaps())
        {
            if (piece && piece.m_materialInstance)
            {
                Material ground = piece.m_materialInstance;

                ground.SetFloat(WaterLevelProperty, TerrainShader.IsGame(ground.shader) ? _shoreAt : TideState.VanillaSea);
            }
        }
    }

    /// <summary>
    ///     Writes the level to the game's ZoneSystem, which only WeatherOverhaul reads, and puts it back when the
    ///     setting is turned off.
    /// </summary>
    private static void ShareLevel(float level)
    {
        if (!ZoneSystem.instance)
        {
            return;
        }

        if (Cfg.ShareWaterLevel.Value && WeatherOverhaulCompat.Installed)
        {
            ZoneSystem.instance.m_waterLevel = level;
            _sharing = true;
        }
        else if (_sharing)
        {
            ZoneSystem.instance.m_waterLevel = TideState.VanillaSea;
            _sharing = false;
        }
    }

    /// <summary>
    ///     True for a zone's sea tile, which reads its depth from the zone's heightmap and sits at the game's sea
    ///     level, unlike pools and other mods' water.
    /// </summary>
    private static bool IsSea(WaterVolume tile)
    {
        if (!tile.m_heightmap || !tile.m_waterSurface)
        {
            return false;
        }

        return Mathf.Abs(tile.transform.position.y - TideState.VanillaSea) < 0.5f
            || Mathf.Abs(tile.m_waterSurface.transform.position.y - TideState.VanillaSea) < 0.5f;
    }

    private static Baseline Capture(WaterVolume tile)
    {
        Transform surface = tile.m_waterSurface.transform;

        _surfaceBase = surface.position.y;

        return new Baseline
        {
            TileY = tile.transform.position.y,
            SurfaceY = surface.position.y,
            SurfaceFollowsTile = surface.IsChildOf(tile.transform)
        };
    }

    private static void MovePlane(float delta, bool sweep)
    {
        if (!_plane)
        {
            // Looked for when the world is entered, then on each sweep until it turns up.
            if (_searched && !sweep)
            {
                return;
            }

            _searched = true;
            GameObject plane = GameObject.Find("WaterPlane");

            if (!plane)
            {
                return;
            }

            _plane = plane.transform;
            _planeY = _plane.position.y;
        }

        SetY(_plane, _planeY + delta);
    }

    private static void SetY(Transform t, float y)
    {
        Vector3 p = t.position;

        if (p.y != y)
        {
            p.y = y;
            t.position = p;
        }
    }

    /// <summary>Drops tiles of zones that have unloaded.</summary>
    private static void Prune()
    {
        foreach (WaterVolume tile in Sea.Keys)
        {
            if (!tile)
            {
                Gone.Add(tile);
            }
        }

        foreach (WaterVolume tile in NotSea)
        {
            if (!tile)
            {
                Gone.Add(tile);
            }
        }

        foreach (WaterVolume tile in Gone)
        {
            Sea.Remove(tile);
            NotSea.Remove(tile);
        }

        if (Gone.Count > 0)
        {
            FarWaves.Stale();
        }

        Gone.Clear();
    }
}
