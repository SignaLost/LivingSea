using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using LivingSea.Modules;
using NullSignal.Shared;

namespace LivingSea.Compatibility;

/// <summary>
///     FarLands decides each frame where the game's flat far sea begins: at the game's own distance, or nearer
///     where a zone's land has not loaded. With the far waves drawn it has to begin where they end instead, so
///     the two distances FarLands works from are replaced while they are.
/// </summary>
internal static class FarLandsCompat
{
    private const string SeaType = "FarLands.FarSea";

    internal static void Apply(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue(GpuGrassCompat.FarLandsGuid, out PluginInfo info) || !info.Instance)
        {
            return;
        }

        string mod = info.Metadata.Name + " " + info.Metadata.Version;

        try
        {
            Type type = info.Instance.GetType().Assembly.GetType(SeaType);
            MethodInfo cover = type == null ? null : AccessTools.Method(type, "Cover", new[] { typeof(float), typeof(float) });

            if (cover == null)
            {
                Log.LogWarning(mod + ": its far sea no longer has Cover(float, float), so the far waves may not meet it.");

                return;
            }

            harmony.Patch(cover, prefix: new HarmonyMethod(typeof(FarLandsCompat), nameof(BeginAtFarWaves)));
            Log.LogInfo(mod + ": its far sea begins where the far waves end.");
        }
        catch (Exception e)
        {
            Log.LogWarning(mod + ": could not set where its far sea begins (" + e.Message + "), so the far waves may not meet it.");
        }
    }

    // By position, not name: the two arguments are the covered distance and the game's distance.
    private static void BeginAtFarWaves(ref float __0, ref float __1)
    {
        float reach = FarWaves.Reach;

        if (reach > 0f)
        {
            __0 = reach;
            __1 = reach;
        }
    }
}
