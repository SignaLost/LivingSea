using System.Reflection;
using HarmonyLib;
using LivingSea.Modules;
using UnityEngine;
using UnityEngine.Rendering;

namespace LivingSea.Patch;

/// <summary>
///     The game lists its bundles, with the path of each, on a background thread the first time anything asks
///     for an asset; the terrain shader's bundle is changed right after, before any bundle is loaded from the
///     list. It runs first among such patches, so a mod that builds its own copy on Living Sea's and points the
///     game at that afterwards has the last word.
/// </summary>
[HarmonyPatch]
internal static class AssetBundleLoader_InitializeDataSide_Patch
{
    // No shaders are drawn on a dedicated server.
    private static bool Prepare()
    {
        return SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;
    }

    // The game's loader is internal to its assembly, so it is found by name.
    private static MethodBase TargetMethod()
    {
        return AccessTools.Method(AccessTools.TypeByName(TerrainShader.LoaderType), "InitializeDataSide");
    }

    [HarmonyPriority(Priority.First)]
    private static void Postfix(object __instance)
    {
        TerrainShader.Apply(__instance);
        WaterShader.Apply(__instance);
    }
}
