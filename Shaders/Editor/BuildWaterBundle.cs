// Unity editor script run by build-water-bundles.sh, not part of the mod's build.
// One bundle per platform: a bundle only carries shader programs for the graphics APIs of the platform it was
// built for, so each target is told which ones the game uses before it is built.

using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildWaterBundle
{
    private const string BundleName = "livingsea_water";
    private const string ShaderFolder = "Assets/LivingSea";

    private static readonly (BuildTarget Target, GraphicsDeviceType[] Apis)[] Targets =
    {
        (BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan }),
        (BuildTarget.StandaloneLinux64, new[] { GraphicsDeviceType.Vulkan })
    };

    [MenuItem("Living Sea/Build Water Bundles")]
    public static void Build()
    {
        string[] shaders = Directory.GetFiles(ShaderFolder, "*.shader");

        if (shaders.Length == 0)
        {
            Debug.LogError($"No .shader files in {ShaderFolder}.");
            return;
        }

        AssetBundleBuild build = new() { assetBundleName = BundleName, assetNames = shaders };
        string root = Path.Combine(Directory.GetCurrentDirectory(), "WaterBundles");

        foreach ((BuildTarget target, GraphicsDeviceType[] apis) in Targets)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, target))
            {
                Debug.LogError($"{target}: this editor has no Build Support module for it (Data/PlaybackEngines).");
                continue;
            }

            PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
            PlayerSettings.SetGraphicsAPIs(target, apis);

            string directory = Path.Combine(root, target.ToString());
            Directory.CreateDirectory(directory);
            string produced = Path.Combine(directory, BundleName);

            try
            {
                AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(directory, new[] { build }, BuildAssetBundleOptions.None, target);
                Debug.Log(manifest != null && File.Exists(produced) ? $"Built {produced}" : $"{target}: BuildAssetBundles produced nothing; see the errors above.");
            }
            catch (System.Exception e)
            {
                Debug.LogError($"{target}: {e}");
            }
        }
    }
}
