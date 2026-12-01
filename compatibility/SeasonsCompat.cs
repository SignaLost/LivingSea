using System;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Compatibility;

/// <summary>shudnal's Seasons freezes the sea gradually in winter; the tide fades out as it does.</summary>
internal static class SeasonsCompat
{
    internal const string Guid = "shudnal.Seasons";

    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static FieldInfo _stateField;
    private static PropertyInfo _stateProperty;
    private static MethodInfo _freezeStatus;
    private static bool _failed;
    private static float _amount;
    private static int _readAt = -1;

    /// <summary>Frames between readings; freezing takes in-game hours, and each reading is a reflection call.</summary>
    private const int ReadFrames = 30;

    internal static void Init()
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out PluginInfo info) || !info.Instance)
        {
            return;
        }

        try
        {
            Assembly asm = info.Instance.GetType().Assembly;
            Type main = asm.GetType("Seasons.Seasons");
            Type state = asm.GetType("Seasons.SeasonState") ?? asm.GetType("Seasons.seasonstate");

            _stateField = main?.GetField("seasonState", Any);
            _stateProperty = main?.GetProperty("seasonState", Any);
            _freezeStatus = state?.GetMethod("GetWaterSurfaceFreezeStatus", Any, null, Type.EmptyTypes, null);

            if (_freezeStatus == null || (_stateField == null && _stateProperty == null))
            {
                _freezeStatus = null;
                Log.LogWarning("Seasons: its water freeze status was not found, so the tide will not ease off as the " +
                    "sea freezes.");
            }
        }
        catch (Exception e)
        {
            _freezeStatus = null;
            Log.LogWarning("Seasons: " + e.Message);
        }
    }

    /// <summary>0 for open water, 1 for fully frozen.</summary>
    internal static float FreezeAmount()
    {
        if (_freezeStatus == null || _failed)
        {
            return 0f;
        }

        if (_readAt >= 0 && Time.frameCount - _readAt < ReadFrames && Time.frameCount >= _readAt)
        {
            return _amount;
        }

        _readAt = Time.frameCount;

        try
        {
            object state = _stateField != null ? _stateField.GetValue(null) : _stateProperty.GetValue(null, null);
            _amount = state == null ? 0f : Mathf.Clamp01(Convert.ToSingle(_freezeStatus.Invoke(state, null)));
            return _amount;
        }
        catch (Exception e)
        {
            _failed = true;
            Log.LogWarning("Seasons: reading its freeze status failed (" + e.Message + "); ignoring it this session.");
            return 0f;
        }
    }
}
