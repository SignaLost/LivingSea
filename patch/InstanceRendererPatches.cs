using HarmonyLib;
using LivingSea.Modules;

namespace LivingSea.Patch;

// OnEnable and OnDisable only. FarLands and SteadyFrame hand their grass building back to the game when another mod
// patches ClutterSystem.GenerateVegPatch or InstanceRenderer.AddInstance, so this mod keeps off both.

/// <summary>Starts tracking a patch of lilies or cattails as its renderer comes in.</summary>
[HarmonyPatch(typeof(InstanceRenderer), nameof(InstanceRenderer.OnEnable))]
internal static class InstanceRenderer_OnEnable_Patch
{
    private static void Postfix(InstanceRenderer __instance)
    {
        WaterPlants.Track(__instance);
    }
}

/// <summary>Stops tracking a patch as it unloads.</summary>
[HarmonyPatch(typeof(InstanceRenderer), nameof(InstanceRenderer.OnDisable))]
internal static class InstanceRenderer_OnDisable_Patch
{
    private static void Postfix(InstanceRenderer __instance)
    {
        WaterPlants.Forget(__instance);
    }
}
