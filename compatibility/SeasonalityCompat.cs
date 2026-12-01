using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Compatibility;

/// <summary>
///     RustyMods' Seasonality swaps the sea for ice in winter, built at the game's sea level, so while it is frozen the
///     water goes back there. The hooks are the ones Tides 1.3.1 used, not re-checked against a current Seasonality.
/// </summary>
internal static class SeasonalityCompat
{
    internal const string Guid = "RustyMods.Seasonality";

    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static Type _configs;

    internal static bool WaterFrozen { get; private set; }

    internal static void Apply(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out PluginInfo info) || !info.Instance)
        {
            return;
        }

        try
        {
            Assembly asm = info.Instance.GetType().Assembly;
            Type zones = asm.GetType("Seasonality.FrozenZones");
            Type lod = asm.GetType("Seasonality.FrozenWaterLOD");
            _configs = asm.GetType("Seasonality.Configs");

            int bound = Hook(harmony, zones, "FreezeWater", nameof(OnFreeze))
                + Hook(harmony, zones, "ThawWater", nameof(OnThaw))
                + Hook(harmony, lod, "Freeze", nameof(OnLodFreeze))
                + Hook(harmony, lod, "Thaw", nameof(OnThaw))
                + Hook(harmony, lod, "SetInitialValues", nameof(OnLodInitial));

            Log.LogInfo("Seasonality: " + bound + " of 5 freeze hooks bound.");
        }
        catch (Exception e)
        {
            Log.LogWarning("Seasonality: its freeze hooks could not be bound (" + e.Message + ").");
        }
    }

    private static int Hook(Harmony harmony, Type type, string method, string prefix)
    {
        MethodInfo target = type?.GetMethod(method, Any);

        if (target == null)
        {
            return 0;
        }

        harmony.Patch(target, prefix: new HarmonyMethod(typeof(SeasonalityCompat), prefix));
        return 1;
    }

    private static void OnFreeze()
    {
        WaterFrozen = true;
    }

    private static void OnThaw()
    {
        WaterFrozen = false;
    }

    private static void OnLodFreeze(object __instance)
    {
        WaterFrozen = true;
        Level(__instance);
    }

    /// <summary>A world loaded in winter starts frozen without a freeze call.</summary>
    private static void OnLodInitial(object __instance)
    {
        if (_configs == null)
        {
            return;
        }

        try
        {
            object season = _configs.GetField("m_season", Any)?.GetValue(null);
            object freezes = _configs.GetField("m_waterFreezes", Any)?.GetValue(null);

            if (season?.ToString() == "Winter" && freezes?.ToString() != "Off")
            {
                WaterFrozen = true;
                Level(__instance);
            }
        }
        catch (Exception)
        {
            // Seasonality's settings moved; the freeze and thaw hooks still work.
        }
    }

    /// <summary>
    ///     The ice's far version remembers where it was made; put that at the game's sea level so it does not freeze at
    ///     whatever height the tide had reached.
    /// </summary>
    private static void Level(object lod)
    {
        try
        {
            FieldInfo made = lod.GetType().GetField("m_originalPos", Any);

            if (made != null && made.FieldType == typeof(Vector3))
            {
                Vector3 v = (Vector3)made.GetValue(lod);
                v.y = TideState.VanillaSea;
                made.SetValue(lod, v);
            }

            if (lod is MonoBehaviour mb && mb)
            {
                Vector3 p = mb.transform.position;
                p.y = TideState.VanillaSea - 0.2f;
                mb.transform.position = p;
            }
        }
        catch (Exception e)
        {
            Log.LogWarning("Seasonality: its ice could not be leveled (" + e.Message + ").");
        }
    }
}
