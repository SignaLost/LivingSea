using System;
using System.Collections.Generic;
using System.Globalization;
using Jotunn.Entities;
using LivingSea.Common;
using LivingSea.Compatibility;
using LivingSea.Modules;

namespace LivingSea.Core;

/// <summary>
///     The <c>livingsea</c> console command. <c>livingsea debug</c> says where the water is and what is driving it,
///     and writes a snapshot of the water around the camera to a file for a bug report; <c>livingsea water</c>
///     switches between Living Sea's water and the game's on this machine, for comparing; the other subcommands force
///     the sea's weather, tide, moon, boss fight, freezing and height for testing, which needs dev commands, works on
///     this machine only and is forgotten when the world is left. Forced weather is also shown as the game's weather,
///     so the wind and waves match it.
/// </summary>
internal sealed class LivingSeaCommand : ConsoleCommand
{
    private static readonly string[] Options = { "debug", "water", "weather", "tide", "moon", "raise", "lower", "boss", "frozen", "reset" };

    private static readonly Dictionary<string, WeatherKind> Weathers = new Dictionary<string, WeatherKind>(StringComparer.OrdinalIgnoreCase)
    {
        { "clear", WeatherKind.Clear },
        { "fog", WeatherKind.Fog },
        { "heavyrain", WeatherKind.HeavyRain },
        { "storm", WeatherKind.Storm },
        { "neutral", WeatherKind.Neutral }
    };

    public override string Name => "livingsea";

    public override string Help => "Living Sea: debug shows the water and writes a snapshot; water game|ours switches between the game's water and Living Sea's; with dev commands, force the weather, tide, moon, boss fight, freezing or height for testing";

    public override List<string> CommandOptionList()
    {
        return new List<string>(Options);
    }

    public override void Run(string[] args, Terminal context)
    {
        if (context == null)
        {
            return;
        }

        if (args.Length == 0)
        {
            Usage(context);
            return;
        }

        string what = args[0].ToLowerInvariant();

        if (what == "debug")
        {
            Debug(context, args.Length > 1 ? string.Join(" ", args, 1, args.Length - 1) : "");
            return;
        }

        if (what == "water")
        {
            Water(context, args.Length > 1 ? args[1] : "");
            return;
        }

        if (Array.IndexOf(Options, what) < 0)
        {
            Usage(context);
            return;
        }

        if (!TideState.Active)
        {
            context.AddString("Living Sea: no world loaded.");
            return;
        }

        if (!context.IsCheatsEnabled())
        {
            context.AddString("Living Sea: livingsea " + what + " needs the game's dev commands (devcommands).");
            return;
        }

        Force(context, what, args.Length > 1 ? args[1] : "");
    }

    /// <summary>Where the water is and what is driving it, and a snapshot of the water around the camera written to a file.</summary>
    private static void Debug(Terminal context, string note)
    {
        if (!Cfg.Enabled.Value)
        {
            context.AddString("Living Sea: turned off.");
        }

        if (!TideState.Active)
        {
            context.AddString("Living Sea: no world loaded.");
            return;
        }

        WeatherPull w = TideState.Weather;

        context.AddString(string.Format(CultureInfo.InvariantCulture,
            "Living Sea: water at {0:F2} m, {1:+0.00;-0.00} m from the shoreline. {6}. Tide {2:+0.00;-0.00}, " +
            "{3:+0.00;-0.00} after weather, flood {4:+0.00;-0.00} m, frozen {5:P0}.",
            TideState.Level, TideState.Level - TideState.VanillaSea, TideState.Tide,
            TideState.Shaped, TideState.Flood, TideState.Frozen, MoonLine()));
        context.AddString(string.Format(CultureInfo.InvariantCulture,
            "Weather here {0}, over the ocean {1}. Hold on the sea: clear {2:P0}, fog {3:P0}, flood {4:P0}, drawback {5:P0}. " +
            "{6} sea tiles, {7} lily and cattail patches.",
            Describe(WeatherTide.LocalWeather), Describe(WeatherTide.OceanWeather), w.Clear, w.Fog, w.Flood, w.Drawback,
            WaterMover.SeaTiles, WaterPlants.Patches));
        context.AddString(string.Format(CultureInfo.InvariantCulture,
            "The world: rim {0:+0.00;-0.00} m, Ashlands {1:+0.00;-0.00} m, wind {2:+0.00;-0.00} m, breath {3:+0.00;-0.00} m, " +
            "rocking {4:+0.00;-0.00} m, boss {5:+0.00;-0.00} m{6}.",
            WorldTide.Edge, WorldTide.Ashlands, WorldTide.Wind, WorldTide.Breath, TideState.Rocking, TideState.Boss,
            BossTide.Weather.Length > 0 ? " (" + BossTide.Weather + ")" : ""));
        context.AddString("Ponds and hollows: " + WaterSnapshot.HollowsLine());
        context.AddString("Far waves: " + WaterSnapshot.FarLine());
        context.AddString("Map of the world's water: " + WaterSnapshot.WorldLine());
        context.AddString("Water drawn: " + OwnWater.Describe() + ".");
        context.AddString("Sun shadows on the water: " + SunShadows.Describe() + ".");
        Forced(context);
        context.AddString(WaterSnapshot.Take(note.Length > 0 ? "asked for: " + note : "asked for"));
    }

    /// <summary>Switches between Living Sea's water and the game's on this machine, until the game is closed.</summary>
    private static void Water(Terminal context, string value)
    {
        if (string.Equals(value, "game", StringComparison.OrdinalIgnoreCase))
        {
            OwnWater.Want(false);
        }
        else if (string.Equals(value, "ours", StringComparison.OrdinalIgnoreCase))
        {
            if (!OwnWater.Available)
            {
                context.AddString("Living Sea: its water is not available on this machine; see the log.");
                return;
            }

            OwnWater.Want(true);
        }
        else if (value.Length > 0)
        {
            context.AddString("Living Sea: water game or water ours.");
            return;
        }

        context.AddString("Living Sea: the water drawn is " + OwnWater.Describe() + ".");
    }

    private static void Force(Terminal context, string what, string value)
    {
        double now = ZNet.instance.GetTimeSeconds();

        switch (what)
        {
            case "weather":
                if (Off(value))
                {
                    SeaDebug.LetWeatherGo(now);
                    context.AddString("Living Sea: the weather is the world's again; what was forced still counts as weather that has passed.");
                }
                else if (Weathers.TryGetValue(value, out WeatherKind kind))
                {
                    string shown = SeaDebug.ForceWeather(kind, now);
                    context.AddString("Living Sea: the weather on the sea is " + kind + " from now on, here and over the ocean." +
                        (shown.Length > 0 ? " The game shows " + shown + " around you." : " The game's own weather stays as it is.") +
                        (Cfg.WeatherTides.Value ? "" : " Weather Tides is off in the settings, so the tide ignores it until that is on."));
                }
                else
                {
                    context.AddString("Living Sea: weather clear, fog, heavyrain, storm, neutral or off.");
                }

                break;
            case "tide":
                if (Off(value))
                {
                    SeaDebug.Tide = null;
                    context.AddString("Living Sea: the tide follows the clock again.");
                }
                else if (Number(value, -1f, 1f, out float tide))
                {
                    SeaDebug.Tide = tide;
                    context.AddString(string.Format(CultureInfo.InvariantCulture, "Living Sea: the tide is held at {0:+0.00;-0.00}, before the weather shapes it.", tide));
                }
                else
                {
                    context.AddString("Living Sea: tide -1 (lowest) to 1 (highest), or off.");
                }

                break;
            case "moon":
                if (Off(value))
                {
                    SeaDebug.Moon = null;
                    context.AddString("Living Sea: the moon follows the clock again.");
                }
                else if (Number(value, 0f, 1f, out float moon))
                {
                    SeaDebug.Moon = moon;
                    context.AddString(string.Format(CultureInfo.InvariantCulture, "Living Sea: the moon is held {0:P0} lit.", moon) +
                        (TideState.MoonTides ? "" : " The tides are not following a moon now, so it does nothing until they are."));
                }
                else
                {
                    context.AddString("Living Sea: moon 0 (new) to 1 (full), or off.");
                }

                break;
            case "raise":
            case "lower":
                if (Number(value, 0f, 100f, out float meters))
                {
                    SeaDebug.Offset += what == "raise" ? meters : -meters;
                    context.AddString(string.Format(CultureInfo.InvariantCulture, "Living Sea: the sea is moved {0:+0.00;-0.00} m in all.", SeaDebug.Offset));
                }
                else
                {
                    context.AddString("Living Sea: " + what + " by how many meters, such as livingsea " + what + " 0.5.");
                }

                break;
            case "boss":
                if (Off(value))
                {
                    SeaDebug.Boss = null;
                    context.AddString("Living Sea: boss fights are the game's again.");
                }
                else if (string.Equals(value, "on", StringComparison.OrdinalIgnoreCase))
                {
                    SeaDebug.Boss = true;
                    context.AddString("Living Sea: a boss fight is going on." + (Cfg.BossTides.Value ? "" : " Boss Tides is off in the settings, so it does nothing until that is on."));
                }
                else
                {
                    context.AddString("Living Sea: boss on or off.");
                }

                break;
            case "frozen":
                if (Off(value))
                {
                    SeaDebug.Frozen = null;
                    context.AddString("Living Sea: freezing is the season mods' again.");
                }
                else if (Number(value, 0f, 1f, out float frozen))
                {
                    SeaDebug.Frozen = frozen;
                    context.AddString(string.Format(CultureInfo.InvariantCulture, "Living Sea: the sea is held {0:P0} frozen. Only the tide follows this; no ice is made.", frozen));
                }
                else
                {
                    context.AddString("Living Sea: frozen 0 to 1, or off.");
                }

                break;
            case "reset":
                SeaDebug.Reset();
                context.AddString("Living Sea: nothing is forced; the world decides everything again.");
                break;
        }
    }

    /// <summary>Lists what is forced now.</summary>
    private static void Forced(Terminal context)
    {
        context.AddString(SeaDebug.Any ? "Forced for testing: " + SeaDebug.Describe() + "." : "Nothing is forced.");
    }

    private static void Usage(Terminal context)
    {
        context.AddString("livingsea debug [what you see]: shows the water and writes a snapshot of it to " + WaterSnapshot.FileName + " for a bug report.");
        context.AddString("livingsea water game|ours: draws the game's water or Living Sea's on this machine, for comparing.");
        context.AddString("With dev commands: livingsea weather clear|fog|heavyrain|storm|neutral|off, tide -1..1|off, moon 0..1|off, raise <m>, lower <m>, boss on|off, frozen 0..1|off, reset.");
    }

    private static string MoonLine()
    {
        if (TideState.MoonTides)
        {
            return string.Format(CultureInfo.InvariantCulture, "Moon {0:P0} lit", TideState.Moon);
        }

        return WeatherOverhaulCompat.Installed ? "Moon tides off" : "No moon phases (WeatherOverhaul not installed)";
    }

    private static string Describe(string weather)
    {
        return weather.Length > 0 ? weather + " (" + WeatherTide.Classify(weather) + ")" : "unknown";
    }

    private static bool Off(string value)
    {
        return string.Equals(value, "off", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Number(string value, float min, float max, out float number)
    {
        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && number >= min && number <= max;
    }
}
