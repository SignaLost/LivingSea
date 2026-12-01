using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Jotunn.Managers;
using Jotunn.Utils;
using LivingSea.Common;
using LivingSea.Compatibility;
using LivingSea.Core;
using LivingSea.Modules;
using NullSignal.Shared;

namespace LivingSea;

/// <summary>
///     The BepInEx entry point: a sea whose tides answer to the weather, the moon and the world, with the plants of
///     the shallows kept in step with it.
///     On load it binds the configuration, applies each Harmony patch class and the compatibility hooks, loads Living
///     Sea's own water shader and registers the console command; each frame it reloads an edited config file, lays
///     out the waves, works out the water level and moves the sea and the lilies to it.
/// </summary>
[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInProcess("valheim.exe")]
[BepInProcess("valheim.x86_64")]
[BepInProcess("valheim_server.exe")]
[BepInProcess("valheim_server.x86_64")]
[BepInDependency(Jotunn.Main.ModGuid)]
// Soft dependencies only order the load: their grass code must exist before it is patched.
[BepInDependency(GpuGrassCompat.SteadyFrameGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(GpuGrassCompat.FarLandsGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(ExpandWorldSizeCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(WorldGenCompat.WorldhallaGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(WeatherOverhaulCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(SeasonsCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(SeasonalityCompat.Guid, BepInDependency.DependencyFlags.SoftDependency)]
// Both move the same water and would fight over it every frame.
[BepInIncompatibility("com.naexn.Tides")]
// Every machine must put the water at the same height, or boats and swimmers drift apart.
[NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
public sealed class LivingSeaPlugin : BaseUnityPlugin
{
    public const string PluginName = "Living Sea";
    public const string PluginGuid = "NullSignal.LivingSea";
    public const string PluginVersion = "1.0.0";

    private readonly Harmony _harmony = new Harmony(PluginGuid);
    private ConfigWatcher _configWatcher;

    private void Awake()
    {
        Log.Init(Logger);
        Cfg.Bind(Config);

        ApplyPatches();
        GpuGrassCompat.Apply(_harmony);
        FarLandsCompat.Apply(_harmony);
        WeatherOverhaulCompat.Init();
        ValheimVisualsCompat.Init(_harmony);
        ExpandWorldSizeCompat.Init();
        WorldGenCompat.Init();
        SeasonsCompat.Init();
        SeasonalityCompat.Apply(_harmony);

        CommandManager.Instance.AddConsoleCommand(new LivingSeaCommand());

        // The terrain and water shaders' bundles are made and checked here, on the main thread: the game lists its
        // bundles on another. If the game listed them before this mod loaded, the list is changed now instead.
        if (UnityEngine.SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            TerrainShader.Folder = Path.Combine(BepInEx.Paths.CachePath, "LivingSea");
            TerrainShader.Prepare();
            TerrainShader.Apply(TerrainShader.ExistingLoader());
            WaterShader.Prepare();
            WaterShader.Apply(TerrainShader.ExistingLoader());
            OwnWater.Load();
        }

        ReportPatches();
        _configWatcher = new ConfigWatcher(Config);

        Logger.LogInfo($"{PluginName} {PluginVersion} loaded.");
    }

    // After physics, so boats and swimmers see this frame's level from the next physics step on.
    private void Update()
    {
        _configWatcher?.Tick();
        TideState.Tick();
        WeatherOverhaulCompat.Tick();
        OwnWater.Tick();

        if (!TideState.Active)
        {
            return;
        }

        WorldSea.Tick();
        ValheimVisualsCompat.Tick();
        WaterMover.Apply(TideState.Level);
        WaterPlants.Apply(TideState.Level);
    }

    private void OnDestroy()
    {
        _configWatcher?.Dispose();
        _harmony?.UnpatchSelf();
    }

    /// <summary>Patches each class separately.</summary>
    private void ApplyPatches()
    {
        foreach (Type type in AccessTools.GetTypesFromAssembly(Assembly.GetExecutingAssembly()))
        {
            try
            {
                _harmony.CreateClassProcessor(type).Patch();
            }
            catch (Exception e)
            {
                Logger.LogError($"Patch failed: {type.Name} - {e.Message}");
            }
        }
    }

    /// <summary>Logs every method this mod has patched, on one line.</summary>
    private void ReportPatches()
    {
        List<string> patched = new List<string>();

        foreach (MethodBase method in _harmony.GetPatchedMethods())
        {
            patched.Add(method.DeclaringType?.Name + "." + method.Name);
        }

        if (patched.Count > 0)
        {
            Logger.LogInfo($"{PluginName} patched: {string.Join(", ", patched)}");
        }
    }
}
