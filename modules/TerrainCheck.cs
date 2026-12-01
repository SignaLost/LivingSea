using System;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     Has the game engine itself load a rewritten shader from its bundle, once, before the game is pointed at
///     it. If the engine does not take the bundle, the game keeps its own file and nothing is broken.
/// </summary>
internal static class TerrainCheck
{
    /// <summary>Returns what went wrong loading the shader from the bundle, or null when it loaded. Main thread only.</summary>
    internal static string Shader(string bundlePath, string shaderPath, string what)
    {
        AssetBundle bundle = null;

        try
        {
            bundle = AssetBundle.LoadFromFile(bundlePath);

            if (!bundle)
            {
                return "the game engine did not load the rewritten copy";
            }

            Shader shader = bundle.LoadAsset<Shader>(shaderPath);

            if (!shader)
            {
                return "the game engine did not find the " + what + " in the rewritten copy";
            }

            return shader.isSupported ? null : "the game engine cannot use the " + what + " from the rewritten copy";
        }
        catch (Exception e)
        {
            return "checking the rewritten copy failed (" + e.Message + ")";
        }
        finally
        {
            // Unloaded with everything loaded from it, so the game's own loading of the same bundle starts clean.
            if (bundle)
            {
                bundle.Unload(true);
            }
        }
    }
}
