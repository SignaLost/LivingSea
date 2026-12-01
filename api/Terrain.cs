using LivingSea.Modules;

namespace LivingSea.Api;

/// <summary>What Living Sea does to the game's terrain shader, for mods that change the same shader.</summary>
public static class Terrain
{
    /// <summary>Raised when this part of the API changes.</summary>
    public const int Version = 1;

    /// <summary>
    ///     Returns the path of Living Sea's copy of one of the game's bundles, or null when it has none for that
    ///     bundle. A mod that makes its own copy of the same bundle should make it from this file instead of the
    ///     game's, and may then point the game at its own.
    /// </summary>
    /// <param name="bundleName">The bundle's name as the game's asset loader has it.</param>
    public static string ReplacementFor(string bundleName)
    {
        return TerrainShader.Replacement(bundleName) ?? WaterShader.Replacement(bundleName);
    }
}
