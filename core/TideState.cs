using System;
using LivingSea.Common;
using LivingSea.Compatibility;
using LivingSea.Modules;
using UnityEngine;

namespace LivingSea.Core;

/// <summary>Where the water is this frame, and the parts that put it there.</summary>
internal static class TideState
{
    /// <summary>The height the game builds the world around: shorelines, clutter and locations.</summary>
    internal const float VanillaSea = 30f;

    private static ZNet _world;

    internal static bool Active { get; private set; }

    internal static float Level { get; private set; } = VanillaSea;

    /// <summary>The average sea, without tide or weather: where ponds and lakes the sea cannot reach stand.</summary>
    internal static float Still { get; private set; } = VanillaSea;

    /// <summary>Meters a storm or heavy rain has the water standing higher, on ponds and lakes as on the sea.</summary>
    internal static float FloodRise { get; private set; }

    /// <summary>Whether the tides are taking their size from a moon with phases.</summary>
    internal static bool MoonTides { get; private set; }

    /// <summary>How lit the moon is, 0 new to 1 full; always 1 without moon tides.</summary>
    internal static float Moon { get; private set; }

    /// <summary>The tide of the sun and moon alone, -1 to 1.</summary>
    internal static float Tide { get; private set; }

    /// <summary>The tide after the weather has shaped it, -1 to 1 of the configured range.</summary>
    internal static float Shaped { get; private set; }

    /// <summary>Meters the sea is rocking by after a storm.</summary>
    internal static float Rocking { get; private set; }

    /// <summary>Meters a boss fight moves the sea.</summary>
    internal static float Boss { get; private set; }

    /// <summary>Meters the weather adds on top: the flood, less the drawback, and the rocking after a storm.</summary>
    internal static float Flood { get; private set; }

    internal static WeatherPull Weather { get; private set; }

    /// <summary>How frozen the sea is, 0 to 1.</summary>
    internal static float Frozen { get; private set; }

    internal static void Tick()
    {
        ZNet world = ZNet.instance;

        if (!ReferenceEquals(world, _world))
        {
            _world = world;
            SeaDebug.Reset();
            SeaFloor.Reset();
            Wakes.Reset();
            WaterSnapshot.Reset();
            WaterMover.Reset();
            WaterPlants.Reset();
            BossTide.Reset();
        }

        // A dedicated server draws no sea and floats nothing on it; the players' games do that.
        Active = world && EnvMan.instance && !world.IsDedicated();

        if (!Active)
        {
            Level = VanillaSea;
            Still = VanillaSea;
            FloodRise = 0f;
            return;
        }

        // Still active when turned off, so the water and the lilies are put back where the game had them.
        if (!Cfg.Enabled.Value)
        {
            Level = VanillaSea;
            Still = VanillaSea;
            FloodRise = 0f;
            Tide = Shaped = Flood = Rocking = Boss = Frozen = 0f;
            Weather = default;
            return;
        }

        double now = ZNet.instance.GetTimeSeconds();
        double dayLength = Math.Max(1L, EnvMan.instance.m_dayLengthSec);
        double days = now / dayLength;
        float dayFraction = (float)(days - Math.Floor(days));
        float sunTide;

        MoonTides = WeatherOverhaulCompat.MoonHasPhases;

        if (MoonTides)
        {
            double cycle = WeatherOverhaulCompat.CycleDays;
            Moon = SeaDebug.Moon ?? TideClock.MoonLight(days, cycle);

            float reach = TideClock.MoonAmplitude(Moon, Tuning.FullMoonTide, Tuning.NewMoonTide);

            Tide = SeaDebug.Tide ?? TideClock.Sample(days, Tuning.EveningHighTide, cycle) * reach;

            // The moon sets how far the sea goes out at dawn and comes in at night: all the way when full.
            sunTide = ClearSkyTide(dayFraction, Tide, reach, reach, 1f);
        }
        else
        {
            Moon = 1f;
            Tide = SeaDebug.Tide ?? TideClock.Sample(days, Tuning.EveningHighTide, 0.0);

            // Fully out at dawn, half the tide by day, half high through the night.
            sunTide = ClearSkyTide(dayFraction, Tide, 1f, 0.5f, 0.5f);
        }

        Weather = WeatherTide.Sample(now);
        WorldTide.Sample(now, days);
        Boss = BossTide.Sample();

        float normal = 1f - Weather.Clear - Weather.Fog;

        // Fog holds a high tide; clear skies hand the tide to the sun.
        Shaped = Tide * normal + Weather.Fog + Weather.Clear * sunTide;

        // The drawback before a storm and the rocking after it are sized by the storm's flood, so turning
        // flooding down turns them down with it.
        float rise = Cfg.Rise.Value;
        float fall = -Cfg.Fall.Value;
        float flood = Cfg.FloodMultiplier.Value * rise;
        float drawback = Tuning.StormDrawback * fall * Mathf.Clamp01(Cfg.FloodMultiplier.Value);

        Rocking = Weather.Seiche * Tuning.Seiche * flood;
        Flood = Weather.Flood * flood - Weather.Drawback * drawback + Rocking;

        float offset = Cfg.OceanOffset.Value + Shaped * (Shaped >= 0f ? rise : fall) + Flood + WorldTide.Offset + Boss;

        // The Deep North's ice is laid at the game's sea level. There the sea may rise a little and wash over the
        // ice, but never fall and leave it hanging.
        offset = Mathf.Lerp(offset, Mathf.Clamp(offset, 0f, Tuning.DeepNorthRise), WorldTide.North);

        // The season mods build their ice at the game's sea level too, so water they freeze goes back there.
        Frozen = SeaDebug.Frozen ?? Mathf.Max(SeasonsCompat.FreezeAmount(), SeasonalityCompat.WaterFrozen ? 1f : 0f);
        Level = VanillaSea + offset * (1f - Frozen) + SeaDebug.Offset;
        Still = VanillaSea + Cfg.OceanOffset.Value * (1f - Frozen);
        FloodRise = Mathf.Max(0f, Weather.Flood * flood) * (1f - Frozen);
    }

    /// <summary>
    ///     The tide under a clear sky, by time of day (0 is midnight, 0.25 sunrise, 0.75 sunset): out by
    ///     <paramref name="dawnReach" /> at dawn, the tide scaled by <paramref name="dayShare" /> through the day, and in
    ///     by <paramref name="nightReach" /> from evening through the night.
    /// </summary>
    internal static float ClearSkyTide(float dayFraction, float tide, float dawnReach, float nightReach, float dayShare)
    {
        float dawn = Smooth(0.10f, 0.20f, dayFraction) * (1f - Smooth(0.30f, 0.38f, dayFraction));
        float night = 1f - Smooth(0.10f, 0.20f, dayFraction) + Smooth(0.70f, 0.78f, dayFraction);
        float day = Mathf.Clamp01(1f - dawn - night);

        return nightReach * night - dawnReach * dawn + dayShare * tide * day;
    }

    private static float Smooth(float from, float to, float x)
    {
        float t = Mathf.Clamp01((x - from) / (to - from));
        return t * t * (3f - 2f * t);
    }
}
