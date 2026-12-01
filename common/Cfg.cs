using BepInEx.Configuration;
using LivingSea.Core;
using NullSignal.Shared;

namespace LivingSea.Common;

/// <summary>
///     All settings. Everything that decides where the water is comes from the server, so players put the sea at the
///     same height; Jotunn syncs the admin-only entries. What only shapes how a behavior feels is in
///     <see cref="Tuning" />, not here.
/// </summary>
internal static class Cfg
{
    /// <summary>How much drawing work Living Sea's heavier effects may take.</summary>
    internal enum Quality
    {
        Low,
        Medium,
        High
    }

    private const string SecGeneral = "1. General";
    private const string SecWeather = "2. Weather";
    private const string SecWorld = "3. World";
    private const string SecCompat = "4. Compatibility";

    internal const string SyncedTag = "[Synced with Server]";
    internal const string LocalTag = "[Not Synced with Server]";

    /// <summary>The file the settings live in.</summary>
    internal static ConfigFile File { get; private set; }

    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<Quality> RenderQuality;

    internal static ConfigEntry<float> OceanOffset;
    internal static ConfigEntry<float> Rise;

    /// <summary>Negative: meters below the ocean offset.</summary>
    internal static ConfigEntry<float> Fall;

    internal static ConfigEntry<bool> WeatherTides;
    internal static ConfigEntry<float> FloodMultiplier;
    internal static ConfigEntry<float> LocalWeatherShare;

    // Which weather counts as what, by name.
    internal static ConfigEntry<string> StormWeather;
    internal static ConfigEntry<string> HeavyRainWeather;
    internal static ConfigEntry<string> FogWeather;
    internal static ConfigEntry<string> ClearWeather;
    internal static ConfigEntry<string> BossWeather;

    // The world's own pulls on the sea, and what lives on it.
    internal static ConfigEntry<bool> WorldsEdge;
    internal static ConfigEntry<bool> Ashlands;
    internal static ConfigEntry<bool> Wind;
    internal static ConfigEntry<bool> SerpentBreath;
    internal static ConfigEntry<bool> BossTides;
    internal static ConfigEntry<bool> WaterLilies;
    internal static ConfigEntry<string> LilyMaterials;
    internal static ConfigEntry<bool> Cattails;
    internal static ConfigEntry<string> CattailMaterials;
    internal static ConfigEntry<bool> SwampMud;
    internal static ConfigEntry<bool> WetShore;

    internal static ConfigEntry<bool> MoonTides;
    internal static ConfigEntry<bool> ShareWaterLevel;

    internal static void Bind(ConfigFile config)
    {
        File = config;

        // One write of the file at the end, in place of one per setting.
        config.SaveOnConfigSet = false;

        Enabled = config.Bind(SecGeneral, "Enabled", true,
            Server("Enables mod functionality."));

        Log.Verbosity = config.Bind(SecGeneral, "Verbosity", Log.InfoLevel.Low,
            Local("How much this mod writes to the log."));

        RenderQuality = config.Bind(SecGeneral, "Render Quality", Quality.High,
            Local("How detailed the water's reflections and other heavy effects are; lower it if the game runs slowly."));

        OceanOffset = config.Bind(SecGeneral, "Ocean Offset", -1f,
            Server("Average sea level in meters, from the shoreline.",
                new AcceptableValueRange<float>(-10f, 10f)));
        Rise = config.Bind(SecGeneral, "Rise", 1f,
            Server("Meters the highest tides rise above the ocean offset.",
                new AcceptableValueRange<float>(0f, 10f)));
        Fall = config.Bind(SecGeneral, "Fall", -1f,
            Server("Meters the lowest tides fall below the ocean offset.",
                new AcceptableValueRange<float>(-10f, 0f)));

        WeatherTides = config.Bind(SecWeather, "Weather Tides", true,
            Server("Weather shapes the tide."));
        FloodMultiplier = config.Bind(SecWeather, "Flood Multiplier", 1f,
            Server("Storm flood height, as a multiple of Rise. Heavy rain floods half as high.",
                new AcceptableValueRange<float>(0f, 3f)));
        LocalWeatherShare = config.Bind(SecWeather, "Local Weather Share", 0.5f,
            Server("Share of the tide's weather taken from the land around you; the rest is the ocean's.",
                new AcceptableValueRange<float>(0f, 1f)));
        StormWeather = config.Bind(SecWeather, "Storm Weather", "ThunderStorm,Mistlands_thunder,Ashlands_SeaStorm,nofogts",
            Server("Weather names that draw the sea back, then flood."));
        HeavyRainWeather = config.Bind(SecWeather, "Heavy Rain Weather", "Rain,Mistlands_rain",
            Server("Weather names that flood half as high as a storm."));
        FogWeather = config.Bind(SecWeather, "Fog Weather", "Misty",
            Server("Weather names that hold a high tide."));
        ClearWeather = config.Bind(SecWeather, "Clear Weather", "Clear,Heath clear,Mistlands_clear,Twilight_Clear",
            Server("Weather names under which the tide follows the sun."));
        BossWeather = config.Bind(SecWeather, "Boss Weather", "Eikthyr,Eikthyr_no_lightning,GDKing,Bonemass,Moder,GoblinKing,Fader",
            Server("Weather names forced by boss fights, for Boss Tides."));

        foreach (ConfigEntry<string> list in new[] { StormWeather, HeavyRainWeather, FogWeather, ClearWeather })
        {
            list.SettingChanged += (_, _) => WeatherTide.ResetKinds();
        }

        WorldsEdge = config.Bind(SecWorld, "Worlds Edge", true,
            Server("The sea lies lower toward the rim of the world."));
        Ashlands = config.Bind(SecWorld, "Ashlands", true,
            Server("The sea lies lower in the Ashlands."));
        Wind = config.Bind(SecWorld, "Wind", true,
            Server("Wind tilts the sea: higher downwind, lower upwind."));
        SerpentBreath = config.Bind(SecWorld, "Serpent Breath", true,
            Server("The sea slowly sinks and returns over several days."));
        BossTides = config.Bind(SecWorld, "Boss Tides", true,
            Server("Boss fights drag the sea out; it returns in a wave."));
        WaterLilies = config.Bind(SecWorld, "Water Lilies", true,
            Server("Water lilies float on the tide."));
        LilyMaterials = config.Bind(SecWorld, "Water Lily Materials", "clutter_waterlilies",
            Server("Clutter material names that count as water lilies."));
        Cattails = config.Bind(SecWorld, "Cattails", true,
            Server("Cattails stay rooted, lifting slightly in deep water."));
        CattailMaterials = config.Bind(SecWorld, "Cattail Materials", "vass",
            Server("Clutter material names that count as cattails."));
        SwampMud = config.Bind(SecWorld, "Swamp Mud", true,
            Server("Drained swamp ground slows you as wading does."));
        WetShore = config.Bind(SecWorld, "Wet Shore", true,
            Server("The ground's damp look follows the tide."));

        MoonTides = config.Bind(SecCompat, "Moon Tides", true,
            Server("WeatherOverhaul's moon sizes the tides: full at full moon, nearly still at new moon."));
        ShareWaterLevel = config.Bind(SecCompat, "Share Water Level", true,
            Local("Lets WeatherOverhaul's sea mist and fog follow the tide."));

        config.SaveOnConfigSet = true;
        config.Save();
    }

    /// <summary>Synced from the server, with config manager attributes.</summary>
    internal static ConfigDescription Server(string description, AcceptableValueBase range = null)
    {
        return new ConfigDescription(description + " " + SyncedTag, range,
            new ConfigurationManagerAttributes { IsAdminOnly = true });
    }

    /// <summary>Per player, with config manager attributes.</summary>
    internal static ConfigDescription Local(string description, AcceptableValueBase range = null)
    {
        return new ConfigDescription(description + " " + LocalTag, range, new ConfigurationManagerAttributes());
    }
}
