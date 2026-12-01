using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using LivingSea.Common;
using NullSignal.Shared;

namespace LivingSea.Compatibility;

/// <summary>
///     WeatherOverhaul gives the moon phases, the same for every player, counted from the world clock. With it
///     installed and its phases on, the tides take their size from that moon; without it the game's moon is always
///     full and the tides keep their own spring and neap rhythm.
///     Its cloud shadow on the sea is drawn over the whole screen against a flat sea at one height: everything
///     below that height is shaded as if under water, and its sun glint is found by comparing the picture at fixed
///     distances to the side. Where waves and tides uncover the shore, that leaves a hard line on the sand and a
///     sideways copy of the player, so the sea shadow is kept off while Living Sea is on. Its cloud shadows on land
///     are not touched.
/// </summary>
internal static class WeatherOverhaulCompat
{
    internal const string Guid = "ru.ivest.weatheroverhaul";

    private static bool _installed;
    private static ConfigEntry<bool> _phases;
    private static double _cycleDays = 30.0;
    private static FieldInfo _seaShadowOff;
    private static bool _seaShadowHeld;

    /// <summary>Whether the moon in the sky has phases for the tides to follow.</summary>
    internal static bool MoonHasPhases => _installed && Cfg.MoonTides.Value && (_phases == null || _phases.Value);

    internal static bool Installed => _installed;

    /// <summary>In-game days from one full moon to the next; day 0 of a world is a full moon.</summary>
    internal static double CycleDays => _cycleDays;

    internal static void Init()
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out PluginInfo info) || !info.Instance)
        {
            return;
        }

        _installed = true;
        string mod = info.Metadata.Name + " " + info.Metadata.Version;

        try
        {
            info.Instance.Config.TryGetEntry(new ConfigDefinition("Sky", "MoonPhases"), out _phases);

            FieldInfo cycle = info.Instance.GetType().Assembly.GetType("WeatherOverhaul.MoonCycle")?.GetField("CycleDays",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            if (cycle != null && cycle.FieldType == typeof(double))
            {
                double days = (double)(cycle.IsLiteral ? cycle.GetRawConstantValue() : cycle.GetValue(null));

                if (days >= 1.0)
                {
                    _cycleDays = days;
                }
            }

            Log.LogInfo(mod + ": the tides follow its moon, " + _cycleDays + " days from full to full" +
                (_phases == null ? " (its MoonPhases setting was not found, so taken as on)." : "."));
        }
        catch (Exception e)
        {
            Log.LogWarning(mod + ": could not read its moon settings (" + e.Message + "); taking a 30-day moon.");
        }

        FindSeaShadow(info.Instance.GetType().Assembly, mod);
    }

    /// <summary>Keeps WeatherOverhaul's cloud shadow on the sea off while Living Sea is on, and gives it back when it is off.</summary>
    internal static void Tick()
    {
        bool hold = Cfg.Enabled.Value;

        if (_seaShadowOff == null || hold == _seaShadowHeld)
        {
            return;
        }

        try
        {
            _seaShadowOff.SetValue(null, hold);
            _seaShadowHeld = hold;
        }
        catch (Exception e)
        {
            _seaShadowOff = null;
            Log.LogWarning("WeatherOverhaul: could not switch its cloud shadow on the sea (" + e.Message + ").");
        }
    }

    /// <summary>Where WeatherOverhaul's switch for its cloud shadow on the sea stands now, for the water snapshot.</summary>
    internal static string SeaShadow()
    {
        if (!_installed)
        {
            return "not installed";
        }

        if (_seaShadowOff == null)
        {
            return "its switch was not found";
        }

        try
        {
            return (bool)_seaShadowOff.GetValue(null) ? "kept off" : "on";
        }
        catch (Exception e)
        {
            return "could not be read (" + e.Message + ")";
        }
    }

    /// <summary>Finds WeatherOverhaul's switch for its cloud shadow on the sea.</summary>
    private static void FindSeaShadow(Assembly assembly, string mod)
    {
        try
        {
            // WeatherOverhaul's own switch for this pass: read every frame and never written by WeatherOverhaul,
            // so false is its own default.
            FieldInfo off = assembly.GetType("WeatherOverhaul.WeatherDiagnostics")?.GetField("CloudShadowWaterOff",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            if (off == null || off.FieldType != typeof(bool))
            {
                Log.LogWarning(mod + ": its cloud shadow on the sea was not found, so it may leave a hard line on the shore.");
                return;
            }

            _seaShadowOff = off;
            Log.LogInfo(mod + ": its cloud shadow on the sea is kept off, as it expects a still sea and leaves a hard line and a copy of the player on the shore.");
        }
        catch (Exception e)
        {
            Log.LogWarning(mod + ": could not find its cloud shadow on the sea (" + e.Message + ").");
        }
    }
}
