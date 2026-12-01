using System;
using System.Collections.Generic;
using LivingSea.Common;
using LivingSea.Compatibility;
using UnityEngine;

namespace LivingSea.Core;

internal enum WeatherKind
{
    /// <summary>Light rain, snow, ash and anything not listed: the tide runs as it would anyway.</summary>
    Neutral,
    Clear,
    Fog,
    HeavyRain,
    Storm
}

/// <summary>How strongly each kind of weather has hold of the sea, each 0 to 1.</summary>
internal struct WeatherPull
{
    /// <summary>Clear skies: the tide follows the sun.</summary>
    internal float Clear;

    /// <summary>Fog: the tide is held high.</summary>
    internal float Fog;

    /// <summary>Share of the full storm flood; heavy rain reaches half.</summary>
    internal float Flood;

    /// <summary>The sea drawing back as a storm arrives.</summary>
    internal float Drawback;

    /// <summary>The sea sloshing after a storm has passed, -1 to 1 and fading.</summary>
    internal float Seiche;
}

/// <summary>
///     What the weather is doing to the tide.
///     The game picks each biome's weather with a random seed that is just the number of the weather period, so the
///     weather of any biome at any moment can be worked out on any machine with nothing sent over the network. That
///     gives the exact moment each storm began, and lets a player who joins mid-storm see the same sea as everyone
///     else. The weather of the land around the player and the weather over the ocean are both read and mixed.
/// </summary>
internal static class WeatherTide
{
    /// <summary>In-game hours the sea draws back for as a storm arrives, before the flood comes in.</summary>
    private const double DrawbackHours = 1.5;

    /// <summary>Fastest change per second, so walking into a biome with other weather eases the sea over.</summary>
    private const float MaxRate = 0.1f;

    /// <summary>In-game hours for one slosh of the sea after a storm, and for the sloshing to fade by two thirds.</summary>
    private const double SeicheHours = 2.0;

    private const double SeicheFadeHours = 4.0;

    /// <summary>
    ///     Meters between the points the land's weather is read at, far enough apart that players near each other
    ///     share most of the same mix.
    /// </summary>
    private const float AnchorSpacing = 1024f;

    /// <summary>Each point speaks for the land around it, looked for on a grid this many across out to half the spacing.</summary>
    private const int AnchorVotes = 5;

    /// <summary>One list of weather and what it has been in each period.</summary>
    private sealed class Source
    {
        internal readonly List<EnvEntry> Entries = new List<EnvEntry>();
        internal readonly Dictionary<long, EnvSetup> Weather = new Dictionary<long, EnvSetup>();
        internal bool Ashlands;
        internal string Now = "";
    }

    private static readonly Source Ocean = new Source();
    private static readonly Dictionary<long, Source> Anchors = new Dictionary<long, Source>();
    private static readonly Dictionary<string, WeatherKind> Kinds = new Dictionary<string, WeatherKind>();
    private static readonly Dictionary<Heightmap.Biome, int> Votes = new Dictionary<Heightmap.Biome, int>();

    private static EnvMan _for;
    private static WeatherPull _shown;
    private static double _lastTime = double.NaN;

    /// <summary>The weather of the land nearest the player right now, for the console readout.</summary>
    internal static string LocalWeather { get; private set; } = "";

    internal static string OceanWeather => Ocean.Now;

    /// <summary>Forgets which weather is which kind, after the name lists change.</summary>
    internal static void ResetKinds()
    {
        Kinds.Clear();
    }

    internal static WeatherPull Sample(double now)
    {
        EnvMan env = EnvMan.instance;

        if (!env || !Cfg.WeatherTides.Value)
        {
            _lastTime = double.NaN;
            LocalWeather = Ocean.Now = "";
            return default;
        }

        if (env != _for)
        {
            _for = env;
            _lastTime = double.NaN;
            Anchors.Clear();
            Ocean.Entries.Clear();
            Ocean.Weather.Clear();
            BiomeEnvSetup ocean = env.m_biomes.Find(b => b.m_biome == Heightmap.Biome.Ocean);

            if (ocean != null)
            {
                Ocean.Entries.AddRange(ocean.m_environments);
            }
        }

        double duration = Math.Max(1L, env.m_environmentDuration);
        double tau = Math.Max(1.0, Tuning.WeatherResponseHours * env.m_dayLengthSec / 24.0);
        double drawback = DrawbackHours * env.m_dayLengthSec / 24.0;

        // Forced weather further back than the sea looks no longer matters.
        SeaDebug.Prune(now - 68.0 * duration);

        // The land's weather: the four points around the player, each weighted by how near it is.
        Camera camera = Utils.GetMainCamera();
        Vector3 at = camera ? camera.transform.position : Vector3.zero;
        int cellX = Mathf.FloorToInt(at.x / AnchorSpacing);
        int cellZ = Mathf.FloorToInt(at.z / AnchorSpacing);
        float alongX = at.x / AnchorSpacing - cellX;
        float alongZ = at.z / AnchorSpacing - cellZ;

        WeatherPull land = default;
        float nearest = -1f;

        for (int i = 0; i < 4; i++)
        {
            int dx = i & 1;
            int dz = i >> 1;
            float weight = (dx == 0 ? 1f - alongX : alongX) * (dz == 0 ? 1f - alongZ : alongZ);

            if (weight <= 0f)
            {
                continue;
            }

            Source anchor = AnchorAt(env, cellX + dx, cellZ + dz);
            WeatherPull pull = Pull(env, anchor, now, duration, tau, drawback);

            land.Clear += pull.Clear * weight;
            land.Fog += pull.Fog * weight;
            land.Flood += pull.Flood * weight;
            land.Drawback += pull.Drawback * weight;
            land.Seiche += pull.Seiche * weight;

            if (weight > nearest)
            {
                nearest = weight;
                LocalWeather = anchor.Now;
            }
        }

        WeatherPull ocean2 = Pull(env, Ocean, now, duration, tau, drawback);
        float share = Ocean.Entries.Count == 0 ? 1f : Cfg.LocalWeatherShare.Value;

        WeatherPull target = new WeatherPull
        {
            Clear = Mathf.Lerp(ocean2.Clear, land.Clear, share),
            Fog = Mathf.Lerp(ocean2.Fog, land.Fog, share),
            Flood = Mathf.Lerp(ocean2.Flood, land.Flood, share),
            Drawback = Mathf.Lerp(ocean2.Drawback, land.Drawback, share),
            Seiche = Mathf.Lerp(ocean2.Seiche, land.Seiche, share)
        };

        // Arriving in the world, or a jump in time: nothing to ease from.
        bool snap = double.IsNaN(_lastTime) || Math.Abs(now - _lastTime) > 5.0;
        _lastTime = now;

        if (snap)
        {
            _shown = target;
        }
        else
        {
            float step = MaxRate * Time.deltaTime;
            _shown.Clear = Mathf.MoveTowards(_shown.Clear, target.Clear, step);
            _shown.Fog = Mathf.MoveTowards(_shown.Fog, target.Fog, step);
            _shown.Flood = Mathf.MoveTowards(_shown.Flood, target.Flood, step);
            _shown.Drawback = Mathf.MoveTowards(_shown.Drawback, target.Drawback, step);
            _shown.Seiche = Mathf.MoveTowards(_shown.Seiche, target.Seiche, step);
        }

        return _shown;
    }

    /// <summary>
    ///     Returns the weather list for one point of the grid, taken from the land biome found most often around it,
    ///     or the sea's when no land is in reach.
    /// </summary>
    private static Source AnchorAt(EnvMan env, int gridX, int gridZ)
    {
        long key = ((long)gridX << 32) ^ (uint)gridZ;

        if (Anchors.TryGetValue(key, out Source anchor))
        {
            return anchor;
        }

        if (Anchors.Count > 64)
        {
            Anchors.Clear();
        }

        anchor = new Source();
        Anchors.Add(key, anchor);

        WorldGenerator world = WorldGenerator.instance;

        if (world == null)
        {
            return anchor;
        }

        float centerX = gridX * AnchorSpacing;
        float centerZ = gridZ * AnchorSpacing;
        float reach = AnchorSpacing / (AnchorVotes - 1);
        BiomeSector chosen = world.GetBiomeSector(new Vector3(centerX, 0f, centerZ));
        int most = 0;

        Votes.Clear();

        for (int ix = 0; ix < AnchorVotes; ix++)
        {
            for (int iz = 0; iz < AnchorVotes; iz++)
            {
                float x = centerX + (ix - AnchorVotes / 2) * reach;
                float z = centerZ + (iz - AnchorVotes / 2) * reach;
                BiomeSector sector = world.GetBiomeSector(new Vector3(x, 0f, z));

                if (sector == null || sector.Biome == Heightmap.Biome.Ocean || sector.Biome == Heightmap.Biome.None)
                {
                    continue;
                }

                Votes.TryGetValue(sector.Biome, out int count);
                Votes[sector.Biome] = ++count;

                if (count > most)
                {
                    most = count;
                    chosen = sector;
                }
            }
        }

        List<EnvEntry> available = chosen != null ? env.GetAvailableEnvironments(chosen) : null;

        if (available != null)
        {
            anchor.Entries.AddRange(available);
        }

        // The game's border tests take positions with any world stretch divided out.
        float stretch = ExpandWorldSizeCompat.Stretch;
        anchor.Ashlands = WorldGenerator.IsAshlands(centerX / stretch, centerZ / stretch);

        return anchor;
    }

    /// <summary>One stretch of time under one kind of weather.</summary>
    private struct Stretch
    {
        internal double From;
        internal double To;
        internal WeatherKind Kind;
    }

    private static readonly List<Stretch> Stretches = new List<Stretch>();

    /// <summary>One biome's pull on the sea: its recent weather, each stretch of it easing the sea toward its own level.</summary>
    private static WeatherPull Pull(EnvMan env, Source source, double now, double duration, double tau, double drawback)
    {
        if (source.Entries.Count == 0)
        {
            source.Now = "";
            return default;
        }

        if (source.Weather.Count > 256)
        {
            source.Weather.Clear();
        }

        long period = (long)Math.Floor(now / duration);

        // Five response times back, where the sea started no longer matters (under 1%).
        int back = Mathf.Clamp((int)Math.Ceiling(5.0 * tau / duration), 1, 64);
        long first = period - back + 1;

        // The rocking after a storm looks three spells back, which may be further than the flood does.
        Lay(env, source, Math.Min(first, period - 3), period, now, duration);

        double start = first * duration;
        WeatherKind before = KindAt(env, source, start - 1e-6, duration);
        double clear = before == WeatherKind.Clear ? 1.0 : 0.0;
        double fog = before == WeatherKind.Fog ? 1.0 : 0.0;
        double flood = FloodOf(before);
        double stormFrom = double.NegativeInfinity;
        WeatherKind beforeStorm = before;

        foreach (Stretch stretch in Stretches)
        {
            if (stretch.From < start)
            {
                continue;
            }

            WeatherKind kind = stretch.Kind;
            double span = stretch.To - stretch.From;
            double ease = Math.Exp(-span / tau);

            clear = Ease(clear, kind == WeatherKind.Clear ? 1.0 : 0.0, ease);
            fog = Ease(fog, kind == WeatherKind.Fog ? 1.0 : 0.0, ease);

            if (kind == WeatherKind.Storm)
            {
                if (before != WeatherKind.Storm)
                {
                    stormFrom = stretch.From;
                    beforeStorm = before;
                }

                // A storm's flood waits while the sea draws back.
                double held = Math.Max(0.0, Math.Min(stormFrom + drawback * 0.5 - stretch.From, span));

                flood = Ease(flood, FloodOf(beforeStorm), Math.Exp(-held / tau));
                flood = Ease(flood, 1.0, Math.Exp(-(span - held) / tau));
            }
            else
            {
                flood = Ease(flood, FloodOf(kind), ease);
            }

            before = kind;
        }

        EnvSetup current = WeatherOf(env, source, period);
        source.Now = current != null ? current.m_name : "";

        return new WeatherPull
        {
            Clear = (float)clear,
            Fog = (float)fog,
            Flood = (float)flood,
            Drawback = (float)DrawbackAt(now, drawback),
            Seiche = (float)SeicheAt(env, (period - 2) * duration, now)
        };
    }

    /// <summary>
    ///     Lays out the weather from the start of one spell up to now as stretches: one for each spell of the game's
    ///     weather, cut where weather was forced by hand.
    /// </summary>
    private static void Lay(EnvMan env, Source source, long first, long period, double now, double duration)
    {
        Stretches.Clear();

        for (long p = first; p <= period; p++)
        {
            double from = p * duration;
            double to = Math.Min((p + 1) * duration, now);
            WeatherKind scheduled = KindOf(env, source, p);
            double at = from;

            // The spell now has a stretch even at its very first moment, so that it counts as the weather now.
            if (!(to > from))
            {
                Stretches.Add(new Stretch { From = at, To = at, Kind = SeaDebug.SpellAt(at, out WeatherKind forced, out _) ? forced : scheduled });
                continue;
            }

            while (at < to)
            {
                double end;
                WeatherKind kind;

                if (SeaDebug.SpellAt(at, out kind, out double until))
                {
                    end = Math.Min(to, until);
                }
                else
                {
                    kind = scheduled;
                    end = Math.Min(to, SeaDebug.NextSpell(at));
                }

                if (!(end > at))
                {
                    end = to;
                }

                Stretches.Add(new Stretch { From = at, To = end, Kind = kind });
                at = end;
            }
        }
    }

    /// <summary>The weather at one moment: forced by hand there, or the game's own.</summary>
    private static WeatherKind KindAt(EnvMan env, Source source, double time, double duration)
    {
        return SeaDebug.SpellAt(time, out WeatherKind kind, out _) ? kind : KindOf(env, source, (long)Math.Floor(time / duration));
    }

    private static double Ease(double from, double to, double ease)
    {
        return to + (from - to) * ease;
    }

    private static double FloodOf(WeatherKind kind)
    {
        return kind == WeatherKind.Storm ? 1.0 : kind == WeatherKind.HeavyRain ? 0.5 : 0.0;
    }

    /// <summary>A single swell out and back over the first stretch of a storm, 0 to 1.</summary>
    private static double DrawbackAt(double now, double drawback)
    {
        int last = Stretches.Count - 1;

        if (last < 0 || Stretches[last].Kind != WeatherKind.Storm)
        {
            return 0.0;
        }

        double began = Stretches[last].From;

        for (int i = last - 1; i >= 0 && Stretches[i].Kind == WeatherKind.Storm; i--)
        {
            began = Stretches[i].From;
        }

        double since = now - began;

        if (since >= drawback)
        {
            return 0.0;
        }

        double s = Math.Sin(Math.PI * since / drawback);
        return s * s;
    }

    /// <summary>
    ///     A storm leaves the sea rocking: once it has passed, the water swings up and down in fading swings, as an
    ///     enclosed sea does after the wind drops. Only a storm that ended after a given moment, three spells back,
    ///     still rocks it.
    /// </summary>
    private static double SeicheAt(EnvMan env, double after, double now)
    {
        double hour = env.m_dayLengthSec / 24.0;
        int last = Stretches.Count - 1;

        if (last < 0 || Stretches[last].Kind == WeatherKind.Storm)
        {
            return 0.0;
        }

        for (int i = last - 1; i >= 0; i--)
        {
            if (Stretches[i].Kind != WeatherKind.Storm)
            {
                continue;
            }

            double ended = Stretches[i].To;

            if (ended < after)
            {
                return 0.0;
            }

            double since = now - ended;
            return Math.Exp(-since / (SeicheFadeHours * hour)) * Math.Sin(Math.PI * 2.0 * since / (SeicheHours * hour));
        }

        return 0.0;
    }

    private static WeatherKind KindOf(EnvMan env, Source source, long period)
    {
        EnvSetup e = WeatherOf(env, source, period);

        if (e == null || string.IsNullOrEmpty(e.m_name))
        {
            return WeatherKind.Neutral;
        }

        if (!Kinds.TryGetValue(e.m_name, out WeatherKind kind))
        {
            kind = Classify(e.m_name);
            Kinds[e.m_name] = kind;
        }

        return kind;
    }

    /// <summary>Sorts a weather by its name; weather in none of the lists leaves the tide alone.</summary>
    internal static WeatherKind Classify(string name)
    {
        if (Matches(name, Cfg.StormWeather.Value))
        {
            return WeatherKind.Storm;
        }

        if (Matches(name, Cfg.HeavyRainWeather.Value))
        {
            return WeatherKind.HeavyRain;
        }

        if (Matches(name, Cfg.FogWeather.Value))
        {
            return WeatherKind.Fog;
        }

        return Matches(name, Cfg.ClearWeather.Value) ? WeatherKind.Clear : WeatherKind.Neutral;
    }

    /// <summary>Whether a name is one of a comma-separated list, whatever its case.</summary>
    internal static bool Matches(string name, string list)
    {
        foreach (string part in (list ?? "").Split(','))
        {
            if (string.Equals(part.Trim(), name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The weather a biome has in one period, picked the way <c>EnvMan.UpdateEnvironment</c> picks it.</summary>
    private static EnvSetup WeatherOf(EnvMan env, Source source, long period)
    {
        if (source.Weather.TryGetValue(period, out EnvSetup e))
        {
            return e;
        }

        UnityEngine.Random.State state = UnityEngine.Random.state;
        UnityEngine.Random.InitState((int)period);
        e = env.SelectWeightedEnvironment(source.Entries);
        UnityEngine.Random.state = state;

        foreach (EnvEntry entry in source.Entries)
        {
            if (entry.m_ashlandsOverride && source.Ashlands)
            {
                e = entry.m_env;
            }
        }

        source.Weather[period] = e;
        return e;
    }
}
