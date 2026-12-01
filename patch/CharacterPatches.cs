using HarmonyLib;
using LivingSea.Modules;

namespace LivingSea.Patch;

/// <summary>Adds swamp mud to the game's slowdown in liquid.</summary>
[HarmonyPatch(typeof(Character), nameof(Character.ApplyLiquidResistance))]
internal static class Character_ApplyLiquidResistance_Patch
{
    private static void Prefix(ref float speed, out float __state)
    {
        __state = speed;
    }

    private static void Postfix(Character __instance, ref float speed, float __state)
    {
        speed = SwampMud.Slow(__instance, __state, speed);
    }
}
