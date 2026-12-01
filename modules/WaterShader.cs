using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     Has the game's water judge its depth as real water would, straight down instead of along the line of
///     sight (see WaterDepth). The water shader's bundle is made over once, checked with the game engine when this
///     mod loads and kept between sessions; the game is pointed at it when it lists its bundles, before it loads
///     any. Another mod that makes its own copy of the same bundle can ask for this one through the API and build
///     on it, as with the terrain shader.
/// </summary>
internal static class WaterShader
{
    private const string RefusedSuffix = ".refused";

    private static readonly object _lock = new object();

    private static string _bundle;
    private static string _original;
    private static string _copy;
    private static bool _taken;
    private static bool _applied;

    /// <summary>Returns the rewritten copy of a bundle for another mod to build on, or null when there is none for it.</summary>
    internal static string Replacement(string bundleName)
    {
        lock (_lock)
        {
            if (_copy == null || bundleName == null || !string.Equals(bundleName, _bundle, StringComparison.Ordinal))
            {
                return null;
            }

            _taken = true;

            return _copy;
        }
    }

    /// <summary>Makes and checks the rewritten bundle if it is not there yet; main thread, before the game lists its bundles.</summary>
    internal static void Prepare()
    {
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
        {
            Log.LogInfo("The water judges its depth as the game does: the straight-down depth is for Direct3D 11 only.");

            return;
        }

        try
        {
            SortedDictionary<string, GameManifest.Bundle> bundles = GameManifest.BundlesWith(new[] { Tuning.WaterShaderPath });

            if (bundles.Count != 1)
            {
                throw new InvalidOperationException("the water shader was not found in the game's asset lists");
            }

            foreach (KeyValuePair<string, GameManifest.Bundle> pair in bundles)
            {
                Directory.CreateDirectory(TerrainShader.Folder);

                string copy = CopyFor(pair.Value.Path, pair.Key);

                // Only this bundle's own copies: the folder holds other bundles' too.
                foreach (string file in Directory.GetFiles(TerrainShader.Folder, pair.Key + "-*"))
                {
                    if (copy == null ? !file.EndsWith(RefusedSuffix) : !string.Equals(file, copy, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Delete(file);
                    }
                }

                lock (_lock)
                {
                    _bundle = pair.Key;
                    _original = pair.Value.Path;
                    _copy = copy;
                }
            }
        }
        catch (Exception e)
        {
            Log.LogWarning("The water judges its depth as the game does: " + (e.InnerException ?? e).Message + ".");
        }
    }

    /// <summary>Points the game's list of bundles at the rewritten one, once; safe on any thread.</summary>
    internal static void Apply(object loader)
    {
        if (loader == null)
        {
            return;
        }

        lock (_lock)
        {
            if (_applied || _copy == null)
            {
                return;
            }

            try
            {
                Array bundles = (Array)AccessTools.Field(loader.GetType(), "m_bundleLoaders").GetValue(loader);

                if (bundles == null)
                {
                    return;
                }

                _applied = true;
                Redirect(bundles);
            }
            catch (Exception e)
            {
                _applied = true;
                Log.LogWarning("The water judges its depth as the game does: " + e.Message + ".");
            }
        }
    }

    private static void Redirect(Array bundles)
    {
        Type bundleType = bundles.GetType().GetElementType();
        FieldInfo bundleName = AccessTools.Field(bundleType, "m_bundleName");
        FieldInfo bundlePath = AccessTools.Field(bundleType, "m_bundlePath");
        FieldInfo bundleLoaded = AccessTools.Field(bundleType, "m_bundle");

        if (bundleName == null || bundlePath == null || bundleLoaded == null)
        {
            throw new InvalidOperationException("the game's asset loader has changed");
        }

        for (int i = 0; i < bundles.Length; i++)
        {
            object bundle = bundles.GetValue(i);

            if (!string.Equals((string)bundleName.GetValue(bundle), _bundle, StringComparison.Ordinal))
            {
                continue;
            }

            // Only compared with null here: this may run off the main thread, where the engine cannot be asked more.
            if (!ReferenceEquals(bundleLoaded.GetValue(bundle), null))
            {
                Log.LogWarning("The water shader was already loaded by the game, so the water judges its depth as the game does this session.");

                return;
            }

            string path = (string)bundlePath.GetValue(bundle);

            if (SamePath(path, _original))
            {
                // The loaders are structs in an array: change the copy, then put it back.
                bundlePath.SetValue(bundle, _copy);
                bundles.SetValue(bundle, i);
            }
            else if (!_taken)
            {
                Log.LogWarning("Another mod has replaced the water shader's bundle without building on Living Sea's, so the water judges its depth as the game does.");

                return;
            }

            Log.LogInfo("The water judges its depth straight down instead of along the line of sight.");

            return;
        }

        Log.LogWarning("The water shader's bundle is not in the game's list, so the water judges its depth as the game does.");
    }

    private static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Returns the path of the rewritten bundle, making it if needed, or null when the game's own is kept.</summary>
    private static string CopyFor(string original, string name)
    {
        FileInfo info = new FileInfo(original);
        string copy = Path.Combine(TerrainShader.Folder, string.Format(CultureInfo.InvariantCulture, "{0}-{1:x}-{2:x}-v{3}.bundle",
            name, info.Length, info.LastWriteTimeUtc.Ticks, Tuning.WaterCacheVersion));
        string refused = copy + RefusedSuffix;

        if (File.Exists(copy))
        {
            return copy;
        }

        if (File.Exists(refused))
        {
            Log.LogWarning("The water judges its depth as the game does: " + File.ReadAllText(refused) + ".");

            return null;
        }

        string unfinished = copy + ".tmp";
        string problem;
        int programs;
        List<uint> untouched;
        bool made;

        try
        {
            using (BundleCopy whole = new BundleCopy(original, unfinished))
            {
                made = ShaderBundle.Rewrite(original, whole, Tuning.WaterShaderPath, (words, signatures) => WaterDepth.Apply(words), out programs, out untouched);
            }

            problem = made ? TerrainCheck.Shader(unfinished, Tuning.WaterShaderPath, "water shader") : "the water shader does not judge its depth the way this version knows";
        }
        catch (Exception)
        {
            File.Delete(unfinished);

            throw;
        }

        if (problem != null)
        {
            File.Delete(unfinished);
            File.WriteAllText(refused, problem);
            Log.LogWarning("The water judges its depth as the game does: " + problem + ".");

            return null;
        }

        File.Move(unfinished, copy);
        Log.LogInfo("Water shader rewritten: " + programs + " Direct3D 11 programs"
                    + (untouched.Count > 0 ? "; platforms left as they are " + string.Join(", ", untouched) : "") + ".");

        return copy;
    }
}
