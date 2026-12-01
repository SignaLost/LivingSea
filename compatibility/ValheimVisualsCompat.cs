using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using LivingSea.Common;
using LivingSea.Modules;
using NullSignal.Shared;

namespace LivingSea.Compatibility;

/// <summary>
///     Valheim Visuals gives the game's water its own style (shine, ripples, refraction, tessellation), but only
///     every 5 s, so a water tile that has just loaded keeps the game's plain look until then, and Living Sea's
///     still water copies that look. Here Valheim Visuals is asked to style the water again, with its own last
///     settings, in the frame after a water tile loads; and each time it styles the water, or moves the distance
///     the near water is drawn to, Living Sea's own surfaces copy the new look in the next frame.
/// </summary>
internal static class ValheimVisualsCompat
{
    internal const string Guid = "ru.ivest.valheimvisuals";

    private static FieldInfo _last;
    private static FieldInfo _haveLast;
    private static FieldInfo _waterOn;
    private static MethodInfo _apply;
    private static bool _due;
    private static MethodInfo _causticsLevel;
    private static FieldInfo _reach;

    internal static void Init(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out PluginInfo info) || !info.Instance)
        {
            return;
        }

        string mod = info.Metadata.Name + " " + info.Metadata.Version;

        try
        {
            Assembly assembly = info.Instance.GetType().Assembly;
            Type water = assembly.GetType("ValheimVisuals.Water");
            Type preset = assembly.GetType("ValheimVisuals.PresetValues");
            const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

            FieldInfo last = water?.GetField("_last", Static);
            FieldInfo haveLast = water?.GetField("_haveLast", Static);
            FieldInfo waterOn = preset?.GetField("WaterEnabled", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo apply = water?.GetMethod("Apply", Static, null, preset == null ? Type.EmptyTypes : new[] { preset }, null);

            if (last == null || haveLast == null || waterOn == null || apply == null || last.FieldType != preset || haveLast.FieldType != typeof(bool) || waterOn.FieldType != typeof(bool))
            {
                Log.LogWarning(mod + ": its water styling was not found, so newly loaded water may look plain for a few seconds.");
                return;
            }

            _causticsLevel = assembly.GetType("ValheimVisuals.GameWaterSurface")?.GetMethod("Level", Static, null, new[] { typeof(UnityEngine.Vector3), typeof(float) }, null);

            _last = last;
            _haveLast = haveLast;
            _waterOn = waterOn;
            _apply = apply;
            harmony.Patch(apply, postfix: new HarmonyMethod(typeof(ValheimVisualsCompat), nameof(AfterStyling)));

            // Moving the near water's drawing distance restyles it too; the only change it makes is to this one number.
            MethodInfo track = water.GetMethod("Track", Static, null, Type.EmptyTypes, null);
            FieldInfo reach = water.GetField("_reach", Static);

            if (track != null && reach != null && reach.FieldType == typeof(float))
            {
                _reach = reach;
                harmony.Patch(track, new HarmonyMethod(typeof(ValheimVisualsCompat), nameof(BeforeReach)), new HarmonyMethod(typeof(ValheimVisualsCompat), nameof(AfterReach)));
            }

            Log.LogInfo(mod + ": newly loaded water is given its water style at once, and ponds, lakes and far waves follow it as it changes.");
        }
        catch (Exception e)
        {
            Log.LogWarning(mod + ": could not find its water styling (" + e.Message + "), so newly loaded water may look plain for a few seconds.");
        }
    }

    /// <summary>The water level Valheim Visuals' caustics are drawn under, as it works it out for the camera, for the water snapshot.</summary>
    internal static string Caustics(UnityEngine.Vector3 eye)
    {
        if (_causticsLevel == null)
        {
            return "Valheim Visuals' caustics level: not known";
        }

        try
        {
            float sea = ZoneSystem.instance ? ZoneSystem.instance.m_waterLevel : 30f;
            float level = (float)_causticsLevel.Invoke(null, new object[] { eye, sea });

            return "Valheim Visuals' caustics are drawn under " + level.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception e)
        {
            return "Valheim Visuals' caustics level: could not be worked out (" + e.GetBaseException().Message + ")";
        }
    }

    private static void AfterStyling()
    {
        FarWaves.Restyled();
        DryHollows.Restyled();
    }

    private static void BeforeReach(out float __state)
    {
        __state = Reach();
    }

    private static void AfterReach(float __state)
    {
        if (Reach() != __state)
        {
            AfterStyling();
        }
    }

    private static float Reach()
    {
        try
        {
            return (float)_reach.GetValue(null);
        }
        catch (Exception)
        {
            return 0f;
        }
    }

    /// <summary>Notes that a water tile has loaded, so the water is styled again in the next frame.</summary>
    internal static void Loaded()
    {
        _due = _apply != null;
    }

    /// <summary>Has Valheim Visuals style the water again when a tile has loaded since the last frame.</summary>
    internal static void Tick()
    {
        if (!_due)
        {
            return;
        }

        _due = false;

        if (!Cfg.Enabled.Value)
        {
            return;
        }

        try
        {
            // Only once Valheim Visuals has styled the water itself, and with its water styling on.
            if (!(bool)_haveLast.GetValue(null))
            {
                return;
            }

            object last = _last.GetValue(null);

            if (last != null && (bool)_waterOn.GetValue(last))
            {
                _apply.Invoke(null, new[] { last });
            }
        }
        catch (Exception e)
        {
            _apply = null;
            Log.LogWarning("Valheim Visuals: could not style newly loaded water (" + (e.InnerException ?? e).Message + ").");
        }
    }
}
