using System;
using System.Collections.Generic;
using LivingSea.Common;
using LivingSea.Compatibility;
using UnityEngine;

namespace LivingSea.Core;

/// <summary>
///     What the world itself does to the sea, apart from tide and weather: it pours off the rim, boils away toward
///     the Ashlands, never drops below its ice in the Deep North, tilts under the wind, and rises and sinks with something
///     slow beneath it. All but the last depend on where the player is, so players standing together see the same sea.
/// </summary>
internal static class WorldTide
{
    /// <summary>How far in from the rim the sea starts to fall, on a world of the game's own size.</summary>
    private const float EdgeWidth = 1000f;

    /// <summary>How far out from the Deep North's border the sea starts to come up to the ice.</summary>
    private const float NorthWidth = 500f;

    /// <summary>How finely the distance to the Deep North is felt out, and in how many directions.</summary>
    private const float NorthStep = 50f;

    private const int NorthDirections = 16;

    /// <summary>Fastest the Deep North's hold changes per second, to smooth the steps of feeling it out.</summary>
    private const float NorthRate = 0.1f;

    /// <summary>Seconds the sea takes to lean most of the way into a new wind.</summary>
    private const float WindSeconds = 30f;

    // In-game days. Two periods with no common beat, so the swell never quite repeats.
    private const double BreathLong = 5.7;
    private const double BreathShort = 3.3;

    private static float _tilt;
    private static float _north;
    private static float _northTarget;
    private static double _lastTime = double.NaN;
    private static Vector3 _probedAt;
    private static float _seenStretch;
    private static float _seenRim;

    // A custom world's biome map costs far more to ask than the game's border check, and never changes.
    private static readonly Dictionary<long, bool> NorthSeen = new Dictionary<long, bool>();

    /// <summary>Meters off for the rim, for the console readout; the others likewise.</summary>
    internal static float Edge { get; private set; }

    internal static float Ashlands { get; private set; }

    internal static float Wind { get; private set; }

    internal static float Breath { get; private set; }

    /// <summary>
    ///     How far the Deep North has hold of the sea, 0 to 1, where the water must not sink below the ice the game
    ///     lays at its own sea level.
    /// </summary>
    internal static float North { get; private set; }

    /// <summary>Where the sea ends, as last used; for the log.</summary>
    internal static float Rim { get; private set; }

    /// <summary>All of them together, in meters.</summary>
    internal static float Offset => Edge + Ashlands + Wind + Breath;

    internal static void Sample(double now, double days)
    {
        // A long breath in draws the sea down and lets it back; it never lifts it past where it would be.
        double swell = 0.6 * Math.Sin(Math.PI * 2.0 * days / BreathLong) + 0.4 * Math.Sin(Math.PI * 2.0 * days / BreathShort + 1.0);
        Breath = Cfg.SerpentBreath.Value ? -Tuning.SerpentBreath * (float)(0.5 + 0.5 * swell) : 0f;

        Camera camera = Utils.GetMainCamera();

        // A dedicated server has no one standing anywhere.
        if (!camera)
        {
            Edge = Ashlands = Wind = 0f;
            North = 0f;
            _lastTime = double.NaN;
            return;
        }

        ExpandWorldSizeCompat.Refresh();

        Vector3 at = camera.transform.position;
        float rim = WorldGenCompat.Rim();
        float fromCenter = Mathf.Sqrt(at.x * at.x + at.z * at.z);
        Rim = rim;

        // Arriving in the world, or a jump in time: nothing to ease from.
        bool fresh = double.IsNaN(_lastTime) || Math.Abs(now - _lastTime) > 5.0;
        _lastTime = now;

        // The band is a tenth of the way in from the rim, as on the game's own world.
        float band = EdgeWidth * rim / WorldGenerator.waterEdge;
        Edge = !Cfg.WorldsEdge.Value ? 0f : -Tuning.EdgeDrop * Smooth(rim - band, rim, fromCenter);

        // The game's own measure: 0 at the Ashlands' border, 1 at 300 m in. The sea starts to fail 300 m short of it.
        float ash = WorldGenerator.GetAshlandsOceanGradient(at);
        Ashlands = Cfg.Ashlands.Value ? -Tuning.AshlandsDrop * Smooth(-1f, 1f, ash) : 0f;

        // Another stretch or rim (a server's settings arriving) is another biome map.
        float stretch = ExpandWorldSizeCompat.Stretch;
        bool otherMap = fresh || stretch != _seenStretch || rim != _seenRim;

        if (otherMap)
        {
            NorthSeen.Clear();
            _seenStretch = stretch;
            _seenRim = rim;
        }

        // The answer depends only on where the player is, so standing still asks nothing.
        float travelX = at.x - _probedAt.x;
        float travelZ = at.z - _probedAt.z;

        if (otherMap || travelX * travelX + travelZ * travelZ >= Tuning.NorthProbeTravel * Tuning.NorthProbeTravel)
        {
            _probedAt = at;
            _northTarget = NorthHold(at);
        }

        _north = fresh ? _northTarget : Mathf.MoveTowards(_north, _northTarget, NorthRate * Time.deltaTime);
        North = _north;

        Wind = WindTilt(fresh, at, rim);
    }

    /// <summary>
    ///     Returns how near the Deep North is, from 0 at <see cref="NorthWidth" /> out to 1 at its border, felt out
    ///     by asking at points around the player.
    /// </summary>
    private static float NorthHold(Vector3 at)
    {
        if (InDeepNorth(at.x, at.z))
        {
            return 1f;
        }

        for (float reach = NorthStep; reach <= NorthWidth; reach += NorthStep)
        {
            for (int i = 0; i < NorthDirections; i++)
            {
                float angle = (float)(Math.PI * 2.0) * i / NorthDirections;

                if (InDeepNorth(at.x + Mathf.Sin(angle) * reach, at.z + Mathf.Cos(angle) * reach))
                {
                    return 1f - Smooth(0f, NorthWidth, reach);
                }
            }
        }

        return 0f;
    }

    /// <summary>
    ///     Asks the game's own test for the Deep North, or the world's biome map when another generator made the
    ///     world.
    /// </summary>
    private static bool InDeepNorth(float x, float z)
    {
        if (WorldGenCompat.CustomWorld)
        {
            // Asked at the middle of a cell and remembered, so a player on the move mostly meets cells already known.
            int cellX = Mathf.RoundToInt(x / Tuning.NorthCell);
            int cellZ = Mathf.RoundToInt(z / Tuning.NorthCell);
            long key = ((long)cellX << 32) ^ (uint)cellZ;

            if (!NorthSeen.TryGetValue(key, out bool north))
            {
                if (NorthSeen.Count >= Tuning.NorthCellsKept)
                {
                    NorthSeen.Clear();
                }

                north = WorldGenCompat.BiomeIsDeepNorth(cellX * Tuning.NorthCell, cellZ * Tuning.NorthCell);
                NorthSeen[key] = north;
            }

            return north;
        }

        float stretch = ExpandWorldSizeCompat.Stretch;
        return WorldGenerator.IsDeepnorth(x / stretch, z / stretch);
    }

    /// <summary>
    ///     Wind over a closed sea piles the water up on the side it blows toward and draws it down on the side it
    ///     blows from, so the whole sea tilts: nothing at the center of the world, the most at the rim.
    /// </summary>
    private static float WindTilt(bool fresh, Vector3 at, float rim)
    {
        EnvMan env = EnvMan.instance;
        float target = 0f;

        if (env && Cfg.Wind.Value)
        {
            Vector3 dir = env.GetWindDir();
            float along = (dir.x * at.x + dir.z * at.z) / rim;
            target = Tuning.WindTilt * Mathf.Clamp01(env.GetWindIntensity()) * Mathf.Clamp(along, -1f, 1f);
        }

        if (fresh)
        {
            _tilt = target;
        }
        else
        {
            _tilt += (target - _tilt) * (1f - Mathf.Exp(-Time.deltaTime / WindSeconds));
        }

        return _tilt;
    }

    private static float Smooth(float from, float to, float x)
    {
        float t = Mathf.Clamp01((x - from) / (to - from));
        return t * t * (3f - 2f * t);
    }
}
