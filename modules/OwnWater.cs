using System;
using System.Collections.Generic;
using System.Globalization;
using LivingSea.Common;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;

namespace LivingSea.Modules;

/// <summary>
///     Living Sea's own water shader and waves. The shader comes in a bundle built into the mod, one per platform;
///     it takes the place of the game's water shader on every sea surface Living Sea knows (the game's tiles, the
///     far waves and the still water), and the waves it draws become the ones everything floats
///     on. Without a bundle for this machine, or one the graphics card cannot draw, the game's water stays and
///     one line is logged. <c>livingsea water game</c> puts the game's water back for comparing, until
///     <c>livingsea water ours</c>.
/// </summary>
internal static class OwnWater
{
    private const string ShaderName = "LivingSea/Water";
    private const string GameShaderName = "Custom/Water";

    private static readonly int WaveRuns = Shader.PropertyToID("_LS_WaveRuns");
    private static readonly int WaveShapes = Shader.PropertyToID("_LS_WaveShapes");
    private static readonly int WaveCount = Shader.PropertyToID("_LS_WaveCount");
    private static readonly int WaveShores = Shader.PropertyToID("_LS_WaveShores");
    private static readonly int SeaLevelProperty = Shader.PropertyToID("_LS_SeaLevel");
    private static readonly int RoughProperty = Shader.PropertyToID("_LS_Rough");
    private static readonly int SeaProperty = Shader.PropertyToID("_LS_Sea");
    private static readonly int CapsProperty = Shader.PropertyToID("_LS_Caps");
    private static readonly int DriftProperty = Shader.PropertyToID("_LS_Drift");
    private static readonly int SeaFoamFlowProperty = Shader.PropertyToID("_LS_SeaFoamFlow");
    private static readonly int ReflectProperty = Shader.PropertyToID("_LS_Reflect");
    private static readonly int DetailProperty = Shader.PropertyToID("_LS_Detail");
    private static readonly int DetailAreaProperty = Shader.PropertyToID("_LS_DetailArea");
    private static readonly int FoamLightProperty = Shader.PropertyToID("_LS_FoamLight");
    private static readonly int GlobalWindProperty = Shader.PropertyToID("_UseGlobalWind");
    private static readonly int DepthProperty = Shader.PropertyToID("_depth");

    /// <summary>The shader's noise repeats every this many of its widths, so the drift is kept below it.</summary>
    private const float NoiseRepeat = 289f;

    /// <summary>Longest frame counted toward the drift, so a hitch does not throw the pattern.</summary>
    private const float LongestFrame = 0.1f;

    /// <summary>Every material put on Living Sea's shader, to be given the game's back.</summary>
    private static readonly HashSet<Material> Swapped = new HashSet<Material>();

    private static Shader _shader;
    private static Vector4 _drift;
    private static Texture2D _detail;
    private static ushort[] _detailHalves;
    private static float _detailWait;

    /// <summary>How far the waves' drift has carried the pockets of sea foam, and their clock.</summary>
    private static Vector4 _foamFlow;

    /// <summary>The current's way now, for the water snapshot.</summary>
    private static float _current;

    /// <summary>The sea's map the sea floor was last read with.</summary>
    private static int _mapVersion = -1;

    /// <summary>The game's water shader, as found on the first material swapped.</summary>
    private static Shader _game;
    private static float _nextWalk;

    /// <summary>Whether Living Sea's water is wanted; <c>livingsea water</c> sets it for this session.</summary>
    internal static bool Wanted { get; private set; } = true;

    /// <summary>Whether the bundle gave a shader this machine can draw.</summary>
    internal static bool Available => _shader;

    /// <summary>Whether the water is drawn by Living Sea's shader now, and so floats on its waves.</summary>
    internal static bool Drawn => Wanted && _shader && TideState.Active && Cfg.Enabled.Value;

    /// <summary>Loads the shader from the bundle built for this platform; called once on load.</summary>
    internal static void Load()
    {
        RuntimePlatform platform = Application.platform;
        string resource = null;

        if (platform == RuntimePlatform.WindowsPlayer || platform == RuntimePlatform.WindowsEditor)
        {
            resource = "LivingSea.Resources.water_windows";
        }
        else if (platform == RuntimePlatform.LinuxPlayer || platform == RuntimePlatform.LinuxEditor)
        {
            resource = "LivingSea.Resources.water_linux";
        }

        if (resource == null)
        {
            Log.LogWarning($"Living Sea's water was not built for {Application.platform}; the game's water is drawn.");
            return;
        }

        byte[] data = EmbeddedResources.Read(resource);

        if (data == null)
        {
            return;
        }

        try
        {
            AssetBundle bundle = AssetBundle.LoadFromMemory(data);

            if (!bundle)
            {
                Log.LogError("Living Sea's water bundle could not be loaded; the game's water is drawn.");
                return;
            }

            foreach (Shader shader in bundle.LoadAllAssets<Shader>())
            {
                if (shader && shader.name == ShaderName)
                {
                    _shader = shader;
                }

                SunShadows.Found(shader);
                SurfaceDepth.Found(shader);
                PlayerMask.Found(shader);
            }

            bundle.Unload(false);
        }
        catch (Exception e)
        {
            Log.LogError($"Living Sea's water bundle could not be loaded: {e.Message}. The game's water is drawn.");
            return;
        }

        if (!_shader)
        {
            Log.LogError("Living Sea's water bundle has no water shader; the game's water is drawn.");
        }
        else if (!_shader.isSupported)
        {
            Log.LogWarning("This graphics card cannot draw Living Sea's water; the game's water is drawn.");
            _shader = null;
        }
        else
        {
            SetLook();
        }
    }

    /// <summary>Sets the look the shader is drawn with.</summary>
    private static void SetLook()
    {
        Shader.SetGlobalFloat("_LS_Pixel", Tuning.WaterPixel);
        Shader.SetGlobalFloat("_LS_PixelDistance", Tuning.WaterPixelDistance);
        Shader.SetGlobalFloat("_LS_Sparkle", Tuning.Sparkle);
        Shader.SetGlobalFloat("_LS_FoamSize", Tuning.FoamSize);
        Shader.SetGlobalFloat("_LS_FoamOpacity", Tuning.FoamOpacity);
        Shader.SetGlobalFloat("_LS_FoamTint", Tuning.FoamTint);
        Shader.SetGlobalVector("_LS_FoamFresh", new Vector4(Tuning.FoamTintFresh, Tuning.FoamOpacityFresh, 0f, 0f));
        Shader.SetGlobalVector("_LS_Glint", new Vector4(Mathf.Cos(Tuning.GlintCore * Mathf.Deg2Rad), Mathf.Cos(Tuning.GlintHalo * Mathf.Deg2Rad), Tuning.GlintHaloShare, 0f));
        Shader.SetGlobalVector("_LS_Wash", new Vector4(0f, Tuning.LaceShare, Tuning.SurfFade, Tuning.SurfWidth));
        Shader.SetGlobalVector("_LS_Swash", new Vector4(Tuning.RunUpCalm, Tuning.RunUpHeavy, Tuning.RunUpReachCalm, Tuning.RunUpReachHeavy));
        Shader.SetGlobalVector("_LS_SwashCycle", new Vector4(Tuning.SwashRising, Tuning.SwashBackwash, Tuning.SwashCarry, 0f));
        Shader.SetGlobalVector("_LS_SwashBeach", new Vector4(Tuning.SwashFilmSeconds, Tuning.BeachFizzle, Tuning.SwashFilm, 0f));
        Shader.SetGlobalVector("_LS_SwashSheet", new Vector4(Tuning.SwashSheetCalm, Tuning.SwashSheetHeavy, 0f, 0f));
        Shader.SetGlobalVector("_LS_SwashLip", new Vector4(Tuning.SwashLip, Tuning.SwashUnder, 0f, 0f));
        Shader.SetGlobalVector("_LS_SwashEdge", new Vector4(Tuning.SwashWarbleIn, Tuning.SwashLobe, Tuning.SwashWarbleCalm, Tuning.SwashWarbleHeavy));
        Shader.SetGlobalVector("_LS_SwashFoam", new Vector4(Tuning.SwashBore, Tuning.SwashLine, Tuning.SwashEdge, Tuning.SwashEdgeDrained));
        Shader.SetGlobalVector("_LS_Lace", new Vector4(Tuning.LaceNet, Tuning.LacePatch, Tuning.LaceBurst, 0f));
        Shader.SetGlobalVector("_LS_FoamShape", new Vector4(Tuning.FoamRelief, Tuning.FoamThin, Tuning.FoamHollow, Tuning.FoamGrain));
        Shader.SetGlobalFloat("_LS_FoamSolidShape", Tuning.FoamSolidShape);
        Shader.SetGlobalVector("_LS_Whitecap", new Vector4(Tuning.WhitecapFront, Tuning.WhitecapSolid, Tuning.WhitecapFoam, Tuning.WhitecapGone));
        Shader.SetGlobalVector("_LS_Surf", new Vector4(Tuning.SurfBreakFrom, Tuning.SurfBreakFull, Tuning.SurfLace, 0f));
        Shader.SetGlobalVector("_LS_Crests", new Vector4(Tuning.WhitecapOverhang, Tuning.CrestNeighborFrom, Tuning.CrestNeighborFull, 0f));
        Shader.SetGlobalVector("_LS_ShoreWaves", new Vector4(Tuning.ShoreGlide, Tuning.ShoreCrash, Tuning.ShoreGlideShare, 0f));
        Shader.SetGlobalVector("_LS_SurfCalm", new Vector4(Tuning.SurfWidthCalm, Tuning.SurfFadeCalm, Tuning.SurfHeavy, 0f));
        Shader.SetGlobalVector("_LS_Rush", new Vector4(Tuning.RushEnd, Tuning.RushWidth, Tuning.RushLength, Tuning.RushFoam));
        Shader.SetGlobalVector("_LS_SeaFoam", new Vector4(Tuning.SeaFoamCalm, Tuning.SeaFoamHeavy, Tuning.SeaFoamWaves, Tuning.SeaFoamSeconds));
        Shader.SetGlobalVector("_LS_SeaFoamShape", new Vector4(Tuning.SeaFoamSpacing, 0f, Tuning.SeaFoamTurn, 0f));
        Shader.SetGlobalVector("_LS_SeaFoamLook", new Vector4(Tuning.SeaFoamLightCalm, Tuning.SeaFoamLightHeavy, Tuning.SeaFoamThickFrom, Tuning.SeaFoamThick));
        Shader.SetGlobalVector("_LS_Gusts", new Vector4(1f / Tuning.GustSize, 0f, 0f, 0f));
        Shader.SetGlobalVector("_LS_Roughness", new Vector4(Tuning.RoughFrom, Tuning.RoughFull, Tuning.SurfaceCalm, Tuning.SurfaceVariation));
        Shader.SetGlobalVector("_LS_Still", new Vector4(Tuning.StillCalm, Tuning.StillWindFrom, Tuning.StillWindFull, Tuning.StillMost));
        Shader.SetGlobalFloat(FoamLightProperty, 1f);
        Shader.SetGlobalFloat("_LS_CalmWidth", Tuning.CalmFoamWidth);
        Shader.SetGlobalVector("_LS_Breakers", new Vector4(Tuning.BreakerIndex, Tuning.Whitecaps, 0f, Tuning.BubbleHaze));
        Shader.SetGlobalFloat("_LS_ContactDepth", Tuning.ContactFoamDepth);
        Shader.SetGlobalFloat("_LS_WakeRange", Wakes.RippleRange);
    }

    /// <summary>Asks for Living Sea's water or the game's; every surface follows within a second.</summary>
    internal static void Want(bool ours)
    {
        Wanted = ours;
        _nextWalk = 0f;
    }

    /// <summary>Lays the waves out for this frame's wind and keeps every known surface on the shader asked for.</summary>
    internal static void Tick()
    {
        if (!_shader)
        {
            return;
        }

        if (Drawn && EnvMan.instance && ZNet.instance)
        {
            EnvMan env = EnvMan.instance;
            env.GetWindData(out Vector4 wind1, out Vector4 wind2, out float alpha);
            int seed = WorldGenerator.instance != null ? WorldGenerator.instance.GetSeed() : 0;
            SeaCurrent.At(seed, ZNet.instance.GetTimeSeconds(), env.m_dayLengthSec, out float from, out float to, out float turned);
            _current = Mathf.LerpAngle(from, to, turned);

            Camera camera = Utils.GetMainCamera();

            if (camera)
            {
                SeaFloor.OpenAt = WorldSea.Waves;
                SeaFloor.KeepAt = WorldSea.ShoreKeep;

                if (WorldSea.Version != _mapVersion)
                {
                    _mapVersion = WorldSea.Version;
                    SeaFloor.Refresh();
                }

                SeaFloor.Tick(camera.transform.position);
                Wakes.Tick(camera.transform.position, Time.deltaTime);
            }

            SunShadows.Tick(env.m_dirLight);
            SurfaceDepth.Tick(camera, _shader);
            PlayerMask.Tick(camera, Cfg.RenderQuality.Value != Cfg.Quality.Low);
            Shader.SetGlobalFloat(FoamLightProperty, FoamLight(env));
            Waves.SeaLevel = WaterMover.SurfaceHeight;
            Waves.Update(wind1, wind2, alpha, from, to, turned);
            Shader.SetGlobalVectorArray(WaveRuns, Waves.Runs);
            Shader.SetGlobalVectorArray(WaveShapes, Waves.Shapes);
            Shader.SetGlobalFloatArray(WaveShores, Waves.Shores);
            Shader.SetGlobalFloat(WaveCount, Waves.Count);
            Shader.SetGlobalFloat(SeaLevelProperty, Waves.SeaLevel);
            Shader.SetGlobalFloat(RoughProperty, Rough());
            Shader.SetGlobalVector(SeaProperty, new Vector4(Waves.Tallest, Waves.Total, 0f, Tuning.RuffleShade));
            Shader.SetGlobalVector(ReflectProperty, Reflect(Cfg.RenderQuality.Value));
            Shader.SetGlobalVector(CapsProperty, new Vector4(Waves.TallestWind, Tuning.WhitecapWind, Tuning.StreakWind, Tuning.WhitecapEnds));
            Drift(wind1, wind2, alpha);
            Scatter(wind1, wind2, alpha);
            _detailWait += Time.deltaTime;

            if (_detailWait >= 1f / Tuning.DetailRate || !_detail)
            {
                SurfaceDetail.Update(wind1, wind2, alpha, _detailWait);
                _detailWait = 0f;
                SendDetail();
            }
        }
        else
        {
            if (SeaFloor.On)
            {
                SeaFloor.Reset();
                Wakes.Reset();
            }

            SunShadows.Detach();
            SurfaceDepth.Detach();
            PlayerMask.Detach();
        }

        if (Time.unscaledTime < _nextWalk)
        {
            return;
        }

        _nextWalk = Time.unscaledTime + Tuning.OwnWaterSeconds;
        Walk();
    }

    /// <summary>The shader's reflection steps for a render quality: none at low, so only the sky probe is mirrored.</summary>
    internal static Vector4 Reflect(Cfg.Quality quality)
    {
        if (quality == Cfg.Quality.Low)
        {
            return Vector4.zero;
        }

        bool high = quality == Cfg.Quality.High;
        int steps = high ? Tuning.ReflectStepsHigh : Tuning.ReflectStepsMedium;
        float grow = Mathf.Pow(Tuning.ReflectReach / Tuning.ReflectStart, 1f / Mathf.Max(steps - 1, 1));
        return new Vector4(steps, high ? Tuning.ReflectRefineHigh : Tuning.ReflectRefineMedium, grow, Tuning.ReflectStart);
    }

    /// <summary>How bright the foam is drawn in the light falling now, against its brightness in the full light of this weather's day.</summary>
    internal static float FoamLight(EnvMan env)
    {
        EnvSetup weather = env.GetCurrentEnvironment();
        Light sun = env.m_dirLight;

        if (weather == null || !sun)
        {
            return 1f;
        }

        float now = Brightness(sun.color, sun.intensity) + Brightness(RenderSettings.ambientLight, 1f);
        float day = Brightness(weather.m_sunColorDay, weather.m_lightIntensityDay) + Brightness(weather.m_ambColorDay, 1f);
        float share = day > 1e-4f ? Mathf.Clamp01(now / day) : 1f;
        return Mathf.Lerp(Tuning.FoamNight, 1f, share);
    }

    /// <summary>How bright a light of this color and strength is to the eye, in the linear terms the game lights in.</summary>
    private static float Brightness(Color color, float strength)
    {
        float r = Mathf.GammaToLinearSpace(color.r);
        float g = Mathf.GammaToLinearSpace(color.g);
        float b = Mathf.GammaToLinearSpace(color.b);
        return (0.2126f * r + 0.7152f * g + 0.0722f * b) * strength;
    }

    /// <summary>Hands the surface's fine detail to the shader as a texture of slopes, point-sampled so each pixel stays square.</summary>
    private static void SendDetail()
    {
        int n = SurfaceDetail.Texels;

        if (!_detail || _detail.width != n)
        {
            _detail = new Texture2D(n, n, TextureFormat.RGHalf, true, true)
            {
                name = "LivingSea_SurfaceDetail",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                anisoLevel = 0
            };
            _detailHalves = new ushort[n * n * 2];
        }

        float[] x = SurfaceDetail.SlopeX;
        float[] z = SurfaceDetail.SlopeZ;

        for (int i = 0; i < n * n; i++)
        {
            _detailHalves[i * 2] = Mathf.FloatToHalf(x[i]);
            _detailHalves[i * 2 + 1] = Mathf.FloatToHalf(z[i]);
        }

        _detail.SetPixelData(_detailHalves, 0);
        _detail.Apply(true, false);
        Shader.SetGlobalTexture(DetailProperty, _detail);
        Shader.SetGlobalVector(DetailAreaProperty, new Vector4(1f / Tuning.DetailSize, n, 0f, 0f));
    }

    /// <summary>How rough the sea is, from 0 (flat) to 1 (all the waves together as high as <see cref="Tuning.RoughSea" />), for how wild its shore foam is.</summary>
    internal static float Rough()
    {
        return Mathf.Clamp01(Waves.Total / Tuning.RoughSea);
    }

    /// <summary>
    ///     Moves the gusts' patches along the wind by this frame's share. The drift is added up here rather than worked
    ///     out in the shader as wind times time: there, every turn of the wind would also move everything already
    ///     drifted, throwing the whole pattern across the sea. Foam is not moved: it moves only with the water.
    /// </summary>
    private static void Drift(Vector4 wind1, Vector4 wind2, float alpha)
    {
        float x = Mathf.Lerp(wind1.x, wind2.x, alpha);
        float z = Mathf.Lerp(wind1.z, wind2.z, alpha);
        float step = Mathf.Min(Time.deltaTime, LongestFrame);
        float strength = Mathf.Clamp01(Mathf.Lerp(wind1.w, wind2.w, alpha));
        float gusts = Tuning.GustSpeed * strength / Tuning.GustSize * step;

        _drift.x = Wrap(_drift.x + x * gusts);
        _drift.y = Wrap(_drift.y + z * gusts);
        Shader.SetGlobalVector(DriftProperty, _drift);
    }

    /// <summary>
    ///     Moves the pockets of sea foam on: they are carried by the waves' own drift (each train's Stokes drift,
    ///     a² k ω along its way) and their clock runs faster the heavier the weather. Both are added up here, so a
    ///     change of wind or waves changes how they go from now on and never moves the foam already there.
    /// </summary>
    private static void Scatter(Vector4 wind1, Vector4 wind2, float alpha)
    {
        float step = Mathf.Min(Time.deltaTime, LongestFrame);
        float waves = Mathf.Clamp01(Waves.Total / Mathf.Max(Tuning.SeaFoamWaves, 0.1f));
        float energy = Mathf.Max(waves, Mathf.Clamp01(Mathf.Lerp(wind1.w, wind2.w, alpha)));
        float driftX = 0f;
        float driftZ = 0f;

        for (int i = 0; i < Waves.Count; i++)
        {
            Vector4 run = Waves.Runs[i];
            float height = Waves.Shapes[i].x;
            float speed = height * height * run.z * run.w;
            driftX += run.x * speed;
            driftZ += run.y * speed;
        }

        _foamFlow.x += driftX * step;
        _foamFlow.y += driftZ * step;
        _foamFlow.z += step * Mathf.Lerp(1f, Tuning.SeaFoamStormPace, energy);
        Shader.SetGlobalVector(SeaFoamFlowProperty, _foamFlow);
    }

    private static float Wrap(float value)
    {
        return value - NoiseRepeat * Mathf.Floor(value / NoiseRepeat);
    }

    /// <summary>
    ///     The waves the game left out at a point of a sea tile: where the game's depth share at the tile is nothing it
    ///     asks for no waves at all, while near the camera Living Sea's waves follow the sea floor there and are drawn.
    /// </summary>
    internal static float SkippedWaves(WaterVolume tile, Vector3 point, float waveFactor)
    {
        if (!Drawn || !tile.m_useGlobalWind || tile.Depth(point) != 0f)
        {
            return 0f;
        }

        float big = 1f - (float)WorldGenerator.DeepNorthWaveFade(point.x, point.z);
        return Waves.Height(point.x, point.z, WaterVolume.s_wrappedDayTimeSeconds, 0f, 1f, waveFactor, big);
    }

    /// <summary>Puts one game water tile on the shader asked for as soon as it starts, before it is first drawn.</summary>
    internal static void Started(WaterVolume tile)
    {
        if (_shader && tile && tile.m_waterSurface)
        {
            Follow(tile, Drawn);
        }
    }

    private static void Walk()
    {
        bool ours = Drawn;

        if (!ours)
        {
            Reset();
        }

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile && tile.m_waterSurface)
            {
                Follow(tile, ours);
            }
        }

        foreach (KeyValuePair<long, MeshRenderer> copy in FarWaves.Copies())
        {
            Follow(copy.Value.sharedMaterial, ours);
        }

        foreach (MeshRenderer still in DryHollows.StillSurfaces())
        {
            Follow(still.sharedMaterial, ours);
        }

        // The game's flat far sea keeps the game's shader: FarLands draws its own sea past it only while that
        // plane is drawn by Custom/Water.

        // Materials of surfaces that are gone are forgotten, so they can be freed.
        Swapped.RemoveWhere(material => !material);
    }

    /// <summary>
    ///     A game tile's material on the shader asked for. The game sets whether the tile's water waves only once, as
    ///     the tile starts, and neither shader declares that value, so it is set again after every change of shader:
    ///     without it the shader draws the tile flat.
    /// </summary>
    private static void Follow(WaterVolume tile, bool ours)
    {
        Material material = tile.m_waterSurface.sharedMaterial;

        if (Follow(material, ours))
        {
            material.SetFloat(GlobalWindProperty, tile.m_useGlobalWind ? 1f : 0f);
        }
    }

    /// <summary>Puts a material on the shader asked for, keeping its wave depths; returns whether its shader changed.</summary>
    private static bool Follow(Material material, bool ours)
    {
        if (!material || !material.shader)
        {
            return false;
        }

        Shader to;

        if (ours)
        {
            if (material.shader == _shader || material.shader.name != GameShaderName)
            {
                return false;
            }

            _game = material.shader;
            to = _shader;
            Swapped.Add(material);
        }
        else if (material.shader == _shader && _game)
        {
            // Copies made from a swapped tile carry Living Sea's shader without having been swapped themselves.
            to = _game;
            Swapped.Remove(material);
        }
        else
        {
            return false;
        }

        float[] depth = material.GetFloatArray(DepthProperty);
        material.shader = to;

        if (depth != null)
        {
            material.SetFloatArray(DepthProperty, depth);
        }

        return true;
    }

    /// <summary>Puts the game's shader back on everything swapped, when the world is left, the mod is turned off or the game's water is asked for.</summary>
    private static void Reset()
    {
        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile && tile.m_waterSurface)
            {
                Follow(tile, false);
            }
        }

        foreach (Material material in new List<Material>(Swapped))
        {
            Follow(material, false);
        }

        Swapped.Clear();
    }

    /// <summary>One line on which water is drawn, for <c>livingsea debug</c>.</summary>
    internal static string Describe()
    {
        if (!_shader)
        {
            return "the game's (Living Sea's water is not available on this machine)";
        }

        float most = 0f;

        for (int i = 0; i < Waves.Count; i++)
        {
            most += Waves.Shapes[i].x;
        }

        return Drawn
            ? string.Format(CultureInfo.InvariantCulture,
                "Living Sea's, {0} wave trains (at most {1:0.00} m over the sea's level over deep water, rough {6:0.00}), the current toward {2:0} degrees, {3} surfaces; sea floor {4} zones read, {5} waiting ({8} of them filled from the world generator for now); {7} creatures making wakes; surface detail sized for a slope of {9:0.000}",
                Waves.Count, most, _current, Swapped.Count, SeaFloor.BlocksRead, SeaFloor.BlocksWaiting, Rough(), Wakes.Making, SeaFloor.BlocksGuessed, SurfaceDetail.TargetSlope)
            : Wanted ? "the game's (no world)" : "the game's (asked for with livingsea water game)";
    }
}
