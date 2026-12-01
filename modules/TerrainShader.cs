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
///     The game's terrain shader places the beach sand and the damp look of the ground by one value, so moving
///     that value with the tide would move the sand too. The shader's bundle is made over once with the sand
///     measured from the game's own fixed level (see SandSplit), checked with the game engine when this mod
///     loads, and kept between sessions; the game is pointed at it when it lists its bundles, before it loads
///     any. Only then is the value moved with the tide.
///     Another mod that makes its own copy of the same bundle can ask for this one through the API and build on
///     it; if it has already pointed the game at its copy, that is left alone.
/// </summary>
internal static class TerrainShader
{
    internal const string LoaderType = "SoftReferenceableAssets.AssetBundleLoader";
    private const string RefusedSuffix = ".refused";

    private static readonly object _lock = new object();
    private static readonly HashSet<string> _others = new HashSet<string>();

    private static string _bundle;
    private static string _original;
    private static string _copy;
    private static bool _taken;
    private static bool _applied;
    private static Shader _game;

    /// <summary>The folder the rewritten bundle is kept in.</summary>
    internal static string Folder { get; set; }

    /// <summary>True once the game has been pointed at a terrain shader whose sand no longer follows the material's water level.</summary>
    internal static volatile bool SandFixed;

    /// <summary>Whether the rewritten terrain shader also takes a water level per spot of ground from the ground's mesh.</summary>
    internal static volatile bool SpotLevels;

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

    /// <summary>
    ///     Makes and checks the rewritten bundle if it is not there yet. Must run on the main thread, where the
    ///     game engine can be asked, and before the game lists its bundles.
    /// </summary>
    internal static void Prepare()
    {
        // Only the Direct3D 11 programs are rewritten; elsewhere the sand would still follow the value.
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
        {
            Log.LogInfo("The ground's damp look stays at the game's level: it follows the tide on Direct3D 11 only.");

            return;
        }

        try
        {
            SortedDictionary<string, GameManifest.Bundle> bundles = GameManifest.BundlesWith(new[] { Tuning.TerrainShaderPath });

            if (bundles.Count != 1)
            {
                throw new InvalidOperationException("the terrain shader was not found in the game's asset lists");
            }

            foreach (KeyValuePair<string, GameManifest.Bundle> pair in bundles)
            {
                Directory.CreateDirectory(Folder);

                string copy = CopyFor(pair.Value.Path, pair.Key);

                // Only this bundle's own copies: the folder holds other bundles' too.
                foreach (string file in Directory.GetFiles(Folder, pair.Key + "-*"))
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
            Log.LogWarning("The ground's damp look stays at the game's level: " + (e.InnerException ?? e).Message + ".");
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

                // Not listed yet: the patch on the listing comes back here when it is.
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
                Log.LogWarning("The ground's damp look stays at the game's level: " + e.Message + ".");
            }
        }
    }

    /// <summary>
    ///     True for the game's own terrain shader, which is the rewritten one once the game has been pointed at
    ///     it. A terrain shader another mod has put on the ground is named once in the log.
    /// </summary>
    internal static bool IsGame(Shader shader)
    {
        if (!shader)
        {
            return false;
        }

        if (shader == _game)
        {
            return true;
        }

        string name = shader.name;

        if (name == Tuning.TerrainShaderName)
        {
            _game = shader;

            return true;
        }

        if (SandFixed && _others.Add(name))
        {
            Log.LogInfo("The ground is drawn by another mod's shader here (" + name + "), so its damp look stays at the game's level.");
        }

        return false;
    }

    /// <summary>Returns the game's loader if it already exists.</summary>
    internal static object ExistingLoader()
    {
        Type type = AccessTools.TypeByName(LoaderType);

        return type == null ? null : AccessTools.Property(type, "Instance")?.GetValue(null, null);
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
                Log.LogWarning("The terrain shader was already loaded by the game, so the ground's damp look stays at the game's level this session.");

                return;
            }

            string path = (string)bundlePath.GetValue(bundle);

            if (SamePath(path, _original))
            {
                // The loaders are structs in an array: change the copy, then put it back.
                bundlePath.SetValue(bundle, _copy);
                bundles.SetValue(bundle, i);
                SandFixed = true;
            }
            else if (_taken)
            {
                // Another mod built its copy on this one and has pointed the game at it already.
                SandFixed = true;
            }
            else
            {
                Log.LogWarning("Another mod has replaced the terrain shader's bundle without building on Living Sea's, so the ground's damp look stays at the game's level.");

                return;
            }

            Log.LogInfo("The beach sand is held at the game's level, so the ground's damp look can follow the tide.");

            return;
        }

        Log.LogWarning("The terrain shader's bundle is not in the game's list, so the ground's damp look stays at the game's level.");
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

    /// <summary>
    ///     Returns the path of the rewritten bundle, making it if needed, or null when the game's own is kept. It
    ///     is only kept once the engine has loaded the shader from it; one the engine refuses is noted, so the
    ///     work is not done again at every start.
    /// </summary>
    private static string CopyFor(string original, string name)
    {
        FileInfo info = new FileInfo(original);

        // The game's file, its size and date, and this mod's rewriting all decide the result.
        string stem = Path.Combine(Folder, string.Format(CultureInfo.InvariantCulture, "{0}-{1:x}-{2:x}-v{3}",
            name, info.Length, info.LastWriteTimeUtc.Ticks, Tuning.TerrainCacheVersion));
        string copy = stem + ".bundle";
        string plain = stem + "-sand.bundle";

        if (File.Exists(copy))
        {
            SpotLevels = true;

            return copy;
        }

        if (File.Exists(plain))
        {
            return plain;
        }

        if (File.Exists(copy + RefusedSuffix))
        {
            Log.LogWarning("The ground's damp look stays at the game's level: " + File.ReadAllText(copy + RefusedSuffix) + ".");

            return null;
        }

        try
        {
            string made = Make(original, copy, (words, signatures) => SandSplit.Apply(words) | WetLevel.Apply(words, signatures));

            SpotLevels = made != null;

            return made;
        }
        catch (Exception e) when (e is WetLevel.Refused || e is InvalidDataException)
        {
            Log.LogWarning("The ground's damp look follows the sea's level only, not that of ponds and lakes: " + e.Message + ".");
        }

        return Make(original, plain, (words, signatures) => SandSplit.Apply(words));
    }

    /// <summary>Makes one rewritten copy and has the engine check it; returns its path, or null when the engine refused it.</summary>
    private static string Make(string original, string copy, Func<uint[], Dxbc.Signatures, bool> rewrite)
    {
        string refused = copy + RefusedSuffix;

        // Written under another name first, so one cut short or not yet checked is never taken for a good one.
        string unfinished = copy + ".tmp";
        string problem;
        int programs;
        List<uint> untouched;
        bool made;

        try
        {
            using (BundleCopy whole = new BundleCopy(original, unfinished))
            {
                made = ShaderBundle.Rewrite(original, whole, Tuning.TerrainShaderPath, rewrite, out programs, out untouched);
            }

            problem = made ? TerrainCheck.Shader(unfinished, Tuning.TerrainShaderPath, "terrain shader") : "the terrain shader does not place its sand the way this version knows";
        }
        catch (Exception)
        {
            // A rewrite or check that could not be made says nothing lasting, so nothing is noted.
            File.Delete(unfinished);

            throw;
        }

        if (problem != null)
        {
            File.Delete(unfinished);
            File.WriteAllText(refused, problem);
            Log.LogWarning("The ground's damp look stays at the game's level: " + problem + ".");

            return null;
        }

        File.Move(unfinished, copy);
        Log.LogInfo("Terrain shader rewritten: " + programs + " Direct3D 11 programs"
                    + (untouched.Count > 0 ? "; platforms left as they are " + string.Join(", ", untouched) : "") + ".");

        return copy;
    }
}
