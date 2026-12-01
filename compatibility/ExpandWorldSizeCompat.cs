using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Compatibility;

/// <summary>
///     Expand World Size makes the world bigger or stretches it, and rewrites the game's own border checks to match.
///     Two of its numbers cannot be got from the game: how far out the rim now is, and how much the world is
///     stretched, which the game's border checks expect to be divided out of a position before they are asked.
/// </summary>
internal static class ExpandWorldSizeCompat
{
    internal const string Guid = "expand_world_size";

    /// <summary>Frames between readings; the settings only change when an admin edits them.</summary>
    private const int ReadFrames = 300;

    private static PropertyInfo _totalRadius;
    private static PropertyInfo _stretch;
    private static int _readAt = -1;
    private static bool _failed;

    /// <summary>Distance from the world's center to where the sea ends.</summary>
    internal static float TotalRadius { get; private set; } = WorldGenerator.waterEdge;

    /// <summary>How many times larger the world is drawn than it is generated.</summary>
    internal static float Stretch { get; private set; } = 1f;

    internal static void Init()
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out PluginInfo info) || !info.Instance)
        {
            return;
        }

        string mod = info.Metadata.Name + " " + info.Metadata.Version;
        Type settings = info.Instance.GetType().Assembly.GetType("ExpandWorldSize.Configuration");
        const BindingFlags any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        _totalRadius = settings?.GetProperty("WorldTotalRadius", any);
        _stretch = settings?.GetProperty("WorldStretch", any);

        if (_totalRadius == null || _stretch == null)
        {
            _totalRadius = _stretch = null;
            Log.LogWarning(mod + ": its world size settings were not found, so the rim and the Deep North are taken " +
                "to be where the base game puts them.");
            return;
        }

        Log.LogInfo(mod + ": the rim and the Deep North follow its world size.");
    }

    /// <summary>Reads the current world size; cheap enough to call every frame.</summary>
    internal static void Refresh()
    {
        if (_totalRadius == null || _failed || (_readAt >= 0 && Time.frameCount - _readAt < ReadFrames && Time.frameCount >= _readAt))
        {
            return;
        }

        _readAt = Time.frameCount;

        try
        {
            float total = Convert.ToSingle(_totalRadius.GetValue(null, null));
            float stretch = Convert.ToSingle(_stretch.GetValue(null, null));

            if (total > 0f && stretch > 0f)
            {
                TotalRadius = total;
                Stretch = stretch;
            }
        }
        catch (Exception e)
        {
            _failed = true;
            Log.LogWarning("Expand World Size: reading its world size failed (" + e.Message + "); keeping the last values.");
        }
    }
}
