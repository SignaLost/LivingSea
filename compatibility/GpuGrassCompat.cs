using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using LivingSea.Core;
using LivingSea.Modules;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Compatibility;

/// <summary>
///     FarLands and SteadyFrame share a GPU grass system that builds and draws every clutter type on the game's
///     <c>Custom/Grass</c> shader itself, water lilies and cattails included. Plants drawn that way have no instance
///     array the game redraws each frame, so they could not follow the tide. Telling that system their materials are
///     not grass leaves them to the game's own building and drawing; every other grass type stays on the GPU.
/// </summary>
internal static class GpuGrassCompat
{
    internal const string SteadyFrameGuid = "ru.ivest.steadyframe";
    internal const string FarLandsGuid = "ru.ivest.farlands";

    // Both mods carry their own copy of this type; whichever copy is active, both are patched.
    private const string GrassType = "ValheimMods.Shared.GpuGrass";

    private static float _asked = float.NegativeInfinity;

    /// <summary>True while one of the mods is drawing the grass, which is when it asks what a water plant is.</summary>
    internal static bool Drawing => Time.unscaledTime - _asked <= Tuning.GpuGrassAskedSeconds;

    internal static void Apply(Harmony harmony)
    {
        TryPatch(harmony, SteadyFrameGuid);
        TryPatch(harmony, FarLandsGuid);
    }

    private static void TryPatch(Harmony harmony, string guid)
    {
        if (!Chainloader.PluginInfos.TryGetValue(guid, out PluginInfo info) || !info.Instance)
        {
            return;
        }

        string mod = info.Metadata.Name + " " + info.Metadata.Version;

        try
        {
            Type type = info.Instance.GetType().Assembly.GetType(GrassType);
            MethodInfo isGrass = type == null ? null : AccessTools.Method(type, "IsGrass", new[] { typeof(Material) });

            if (isGrass == null || isGrass.ReturnType != typeof(bool))
            {
                Log.LogWarning(mod + ": its GPU grass no longer has IsGrass(Material), so the water plants it draws will not " +
                    "follow the tide.");
                return;
            }

            harmony.Patch(isGrass, prefix: new HarmonyMethod(typeof(GpuGrassCompat), nameof(NotGrass)));
            Log.LogInfo(mod + ": water lilies and cattails are left to the game's drawing so they follow the tide; other grass " +
                "stays on the GPU.");
        }
        catch (Exception e)
        {
            Log.LogWarning(mod + ": could not hand water lilies and cattails back to the game (" + e.Message + "), so they will " +
                "not follow the tide.");
        }
    }

    /// <summary>Runs before the GPU grass caches its answer for a material, which it does on first sight.</summary>
    private static bool NotGrass(Material m, ref bool __result)
    {
        if (m && WaterPlants.IsWaterPlant(m.name))
        {
            _asked = Time.unscaledTime;
            __result = false;
            return false;
        }

        return true;
    }
}
