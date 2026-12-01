using LivingSea.Common;
using LivingSea.Core;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     Swamp ground that would be under water at the game's sea level stays mud when the tide drains it: walking on
///     it slows a character the way the game slows wading, by the depth of water the mud stands in for.
/// </summary>
internal static class SwampMud
{
    private const float MudLine = TideState.VanillaSea - 0.1f;

    /// <summary>How far above the ground under it a standing creature's position can be.</summary>
    private const float StandingSlack = 0.5f;

    // The game's drag for water; tar uses 0.1.
    private const float Drag = 0.05f;

    /// <summary>The speed after mud, given the speed before the game's liquid drag and the speed after it.</summary>
    internal static float Slow(Character c, float before, float after)
    {
        if (!Cfg.SwampMud.Value || !Cfg.Enabled.Value)
        {
            return after;
        }

        // This runs for every creature on every physics step, and nearly all of them stand well above the mud line:
        // those are let go on their height alone, before anything is looked up.
        Vector3 at = c.transform.position;

        if (at.y > MudLine + StandingSlack || !c.m_collider || !c.IsOnGround())
        {
            return after;
        }

        Heightmap hm = Heightmap.FindHeightmap(at);

        if (!hm || !hm.GetWorldHeight(at, out float ground))
        {
            return after;
        }

        float depth = MudLine - ground;

        if (depth <= 0f || hm.GetBiome(at) != Heightmap.Biome.Swamp)
        {
            return after;
        }

        float factor = Mathf.Clamp01(depth / (c.m_collider.height / 3f));
        float muddy = before - before * before * factor * Drag;

        return Mathf.Min(after, muddy);
    }
}
