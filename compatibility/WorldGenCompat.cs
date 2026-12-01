using BepInEx;
using BepInEx.Bootstrap;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Compatibility;

/// <summary>
///     Worldhalla lets another mod (Riverheim, say) generate the whole world, so its biomes are not where the base
///     game's border checks say they are. With it loaded the Deep North is asked of the world's own biome map.
///     Whatever generated the world, the sea's real rim is read from the water itself, where the game and the mods
///     that resize the world both write it.
/// </summary>
internal static class WorldGenCompat
{
    internal const string WorldhallaGuid = "dev.gurebu.worldhalla";

    /// <summary>Frames between readings of the rim.</summary>
    private const int ReadFrames = 300;

    private static readonly int WaterEdge = Shader.PropertyToID("_WaterEdge");

    private static int _readAt = -1;
    private static EnvMan _for;
    private static float _waterEdge;

    /// <summary>True when the world's biomes come from another generator.</summary>
    internal static bool CustomWorld { get; private set; }

    internal static void Init()
    {
        if (!Chainloader.PluginInfos.TryGetValue(WorldhallaGuid, out PluginInfo info) || !info.Instance)
        {
            return;
        }

        CustomWorld = true;
        Log.LogInfo(info.Metadata.Name + " " + info.Metadata.Version + ": the Deep North is taken from its world's own biomes.");
    }

    /// <summary>
    ///     Distance from the world's center to where the sea ends: the larger of what Expand World Size reports and
    ///     what the water is drawn out to.
    /// </summary>
    internal static float Rim()
    {
        EnvMan env = EnvMan.instance;

        if (env != _for || _readAt < 0 || Time.frameCount - _readAt >= ReadFrames || Time.frameCount < _readAt)
        {
            _for = env;
            _readAt = Time.frameCount;
            _waterEdge = ReadWaterEdge(env);
        }

        return Mathf.Max(ExpandWorldSizeCompat.TotalRadius, _waterEdge);
    }

    /// <summary>True where the world's own biome map has the Deep North; only asked on a custom world.</summary>
    internal static bool BiomeIsDeepNorth(float x, float z)
    {
        WorldGenerator world = WorldGenerator.instance;
        return world != null && world.GetBiome(x, z) == Heightmap.Biome.DeepNorth;
    }

    private static float ReadWaterEdge(EnvMan env)
    {
        if (!env)
        {
            return 0f;
        }

        Transform plane = env.transform.Find("WaterPlane");
        Transform surface = plane ? plane.Find("watersurface") : null;
        MeshRenderer renderer = surface ? surface.GetComponent<MeshRenderer>() : null;
        Material material = renderer ? renderer.sharedMaterial : null;

        if (!material || !material.HasFloat(WaterEdge))
        {
            return 0f;
        }

        float edge = material.GetFloat(WaterEdge);
        return edge > 0f && !float.IsInfinity(edge) ? edge : 0f;
    }
}
