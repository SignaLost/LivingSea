using HarmonyLib;
using LivingSea.Compatibility;
using LivingSea.Core;
using LivingSea.Modules;
using UnityEngine;

namespace LivingSea.Patch;

/// <summary>
///     The game sets how far its water reaches, before the flat far sea takes over, whenever a water surface
///     appears or the settings change; the far waves' reach is put back over it each time.
/// </summary>
[HarmonyPatch(typeof(Water), nameof(Water.ApplySettings))]
internal static class Water_ApplySettings_Patch
{
    private static void Postfix(Water __instance)
    {
        FarWaves.SetReach(__instance);
    }
}

/// <summary>
///     The game measures a water tile's depths and gives its material its waves when the tile starts, which
///     can be after the tide's own depths were set on it; they are set again right after, and Valheim Visuals
///     is asked to style the new tile's water.
/// </summary>
[HarmonyPatch(typeof(WaterVolume), "Start")]
internal static class WaterVolume_Start_Patch
{
    private static void Postfix(WaterVolume __instance)
    {
        WaterMover.Started(__instance);
        OwnWater.Started(__instance);
        ValheimVisualsCompat.Loaded();
    }
}

/// <summary>
///     Everything that swims, floats or splashes asks a water tile how high its water stands. Over a pond or lake
///     the sea cannot reach, the tile answers with the level that water stands at; where water is left out, it
///     answers as the game does past the world's edge, with water far below.
/// </summary>
[HarmonyPatch(typeof(WaterVolume), nameof(WaterVolume.GetWaterSurface))]
internal static class WaterVolume_GetWaterSurface_Patch
{
    /// <summary>Farther below a tile's own level than any wave reaches: the game has already put this water out of the world.</summary>
    private const float OutOfWorld = 50f;

    private static void Postfix(WaterVolume __instance, Vector3 point, float waveFactor, ref float __result)
    {
        byte kind = DryHollows.KindAt(__instance, point);

        if (kind != Hollows.Dried && kind != Hollows.Still)
        {
            __result += OwnWater.SkippedWaves(__instance, point, waveFactor);
        }

        if (kind == Hollows.Dried)
        {
            __result -= 100f;
        }
        else if (kind == Hollows.Still)
        {
            float still = DryHollows.StillSurface(__instance, point);

            __result = __result < __instance.transform.position.y - OutOfWorld ? still - 100f : still;
        }
    }
}

/// <summary>
///     Everything that floats or swims asks how high the waves stand at a point (fish ask directly, the rest
///     through the water's surface). While Living Sea's water is drawn, its own waves answer, so what floats rides
///     the waves that are seen.
/// </summary>
[HarmonyPatch(typeof(WaterVolume), nameof(WaterVolume.CalcWave), typeof(Vector3), typeof(float), typeof(float), typeof(float), typeof(float))]
internal static class WaterVolume_CalcWave_Patch
{
    private static bool Prefix(Vector3 worldPos, float depth, float waterTime, float waveFactor, float waveFactorBig, ref float __result)
    {
        if (!OwnWater.Drawn)
        {
            return true;
        }

        __result = Waves.Height(worldPos.x, worldPos.z, waterTime, depth, waveFactor, waveFactorBig);
        return false;
    }
}

/// <summary>Ground that is built or dug changes where water is closed in by land, and the sea floor the waves feel.</summary>
[HarmonyPatch(typeof(Heightmap), nameof(Heightmap.Regenerate))]
internal static class Heightmap_Regenerate_Patch
{
    private static void Postfix(Heightmap __instance)
    {
        DryHollows.Changed(__instance);
        SeaFloor.Changed(__instance);
    }
}

/// <summary>
///     The game makes a piece of ground's mesh anew whenever the ground changes, with plain texture coordinates;
///     the levels of still water it carried for the damp look are put back on it.
/// </summary>
[HarmonyPatch(typeof(Heightmap), "RebuildRenderMesh")]
internal static class Heightmap_RebuildRenderMesh_Patch
{
    private static void Postfix(Heightmap __instance)
    {
        WetGround.Rebuilt(__instance);
    }
}
