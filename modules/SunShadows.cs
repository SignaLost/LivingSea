using System.Globalization;
using LivingSea.Common;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace LivingSea.Modules;

/// <summary>
///     Lets Living Sea's water take the shadows of the sun and moon. The game lights the world in deferred
///     shading, where see-through things such as water are drawn after the lights are done and get no shadows; so
///     two steps are hooked onto the game's sun:
///     right after its shadow map is drawn, the map is copied into a texture of Living Sea's own (as Unity's own
///     example for raw shadow maps does), and right before Unity turns it into the screen's shadows, the values
///     that place the map in the world (each cascade's matrix and reach, the shadow strength and fade) are written
///     into a small texture by a shader that reads them. The water shader samples the copy with those values.
///     A frame stamp is written with them, so the water only uses shadows drawn this frame and is fully lit when
///     the sun cast none (indoors, or with shadows off).
/// </summary>
internal static class SunShadows
{
    /// <summary>Values the capture shader writes, one to a pixel; the water shader reads them by the same order.</summary>
    internal const int DataWidth = 32;

    private const string DataShaderName = "Hidden/LivingSea/SunShadowData";

    private static readonly int MapProperty = Shader.PropertyToID("_LS_SunShadowMap");
    private static readonly int DataProperty = Shader.PropertyToID("_LS_SunShadowData");
    private static readonly int SizeProperty = Shader.PropertyToID("_LS_SunShadowSize");
    private static readonly int StampProperty = Shader.PropertyToID("_LS_FrameStamp");
    private static readonly int SpheresProperty = Shader.PropertyToID("_LS_ShadowSpheres");
    private static readonly int CascadesProperty = Shader.PropertyToID("_LS_ShadowCascades");

    private static Shader _dataShader;
    private static Material _capture;
    private static RenderTexture _map;
    private static RenderTexture _data;
    private static CommandBuffer _afterMap;
    private static CommandBuffer _beforeMask;
    private static Light _light;

    /// <summary>Whether the shadows can be drawn on this machine at all.</summary>
    internal static bool Available => _dataShader;

    /// <summary>Takes the capture shader from Living Sea's water bundle; without it the water is drawn without shadows.</summary>
    internal static void Found(Shader shader)
    {
        if (!shader || shader.name != DataShaderName)
        {
            return;
        }

        if (!shader.isSupported || !SystemInfo.supportsRawShadowDepthSampling)
        {
            Log.LogWarning("This graphics card cannot give Living Sea's water the sun's shadows; the water is drawn without them.");
            return;
        }

        _dataShader = shader;
    }

    /// <summary>Keeps the steps hooked onto the game's sun and stamps the frame; called every frame while Living Sea's water is drawn.</summary>
    internal static void Tick(Light sun)
    {
        Shader.SetGlobalFloat(StampProperty, Time.frameCount % 65536);

        if (!_dataShader)
        {
            return;
        }

        if (sun != _light)
        {
            Detach();

            if (sun)
            {
                Attach(sun);
            }
        }

        Shader.SetGlobalFloat(SpheresProperty, QualitySettings.shadowProjection == ShadowProjection.StableFit ? 1f : 0f);
        Shader.SetGlobalFloat(CascadesProperty, QualitySettings.shadowCascades);
    }

    /// <summary>Takes the steps off the sun, when the water is no longer drawn or the world is left.</summary>
    internal static void Detach()
    {
        if (_light)
        {
            try
            {
                _light.RemoveCommandBuffer(LightEvent.AfterShadowMap, _afterMap);
                _light.RemoveCommandBuffer(LightEvent.BeforeScreenspaceMask, _beforeMask);
            }
            catch (System.Exception e)
            {
                Log.LogWarning("Living Sea could not take its shadow steps off the sun: " + e.Message);
            }
        }

        _light = null;
    }

    private static void Attach(Light sun)
    {
        int size = Tuning.SunShadowSize;

        if (!_map)
        {
            _map = new RenderTexture(size, size, 0, RenderTextureFormat.RFloat)
            {
                name = "Living Sea sun shadow map",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            _map.Create();
        }

        if (!_data)
        {
            _data = new RenderTexture(DataWidth, 1, 0, RenderTextureFormat.ARGBFloat)
            {
                name = "Living Sea sun shadow data",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            _data.Create();
        }

        if (!_capture)
        {
            _capture = new Material(_dataShader) { hideFlags = HideFlags.HideAndDontSave };
        }

        RenderTargetIdentifier shadowMap = BuiltinRenderTextureType.CurrentActive;

        _afterMap = new CommandBuffer { name = "Living Sea: copy the sun's shadow map" };
        _afterMap.SetShadowSamplingMode(shadowMap, ShadowSamplingMode.RawDepth);
        _afterMap.Blit(shadowMap, new RenderTargetIdentifier(_map));

        _beforeMask = new CommandBuffer { name = "Living Sea: keep where the sun's shadow map lies" };
        _beforeMask.Blit(_map, new RenderTargetIdentifier(_data), _capture, 0);

        sun.AddCommandBuffer(LightEvent.AfterShadowMap, _afterMap);
        sun.AddCommandBuffer(LightEvent.BeforeScreenspaceMask, _beforeMask);
        _light = sun;

        Shader.SetGlobalTexture(MapProperty, _map);
        Shader.SetGlobalTexture(DataProperty, _data);
        Shader.SetGlobalFloat(SizeProperty, size);
    }

    /// <summary>
    ///     What the water's shadows were last given, read back from the graphics card, for <c>livingsea debug</c>:
    ///     how many frames ago they were drawn, the shadow strength and how far each cascade reaches.
    /// </summary>
    internal static string Describe()
    {
        if (!_dataShader)
        {
            return "not available on this machine";
        }

        if (!_light || !_data)
        {
            return "not hooked onto the sun";
        }

        RenderTexture before = RenderTexture.active;

        try
        {
            Texture2D read = new Texture2D(DataWidth, 1, TextureFormat.RGBAFloat, false, true);
            RenderTexture.active = _data;
            read.ReadPixels(new Rect(0, 0, DataWidth, 1), 0, 0);
            read.Apply(false, false);

            Color stamp = read.GetPixel(26, 0);
            Color strength = read.GetPixel(23, 0);
            Color radii = read.GetPixel(20, 0);
            UnityEngine.Object.Destroy(read);

            if (stamp.g < 0.5f)
            {
                return "hooked onto the sun, but no shadows drawn yet";
            }

            int ago = ((Time.frameCount - Mathf.RoundToInt(stamp.r)) % 65536 + 65536) % 65536;

            return string.Format(CultureInfo.InvariantCulture,
                "drawn {0} frames ago, strength {1:0.00}, cascades reaching {2:0} / {3:0} / {4:0} / {5:0} m, {6} cascades, {7}",
                ago, 1f - strength.r, Mathf.Sqrt(Mathf.Max(radii.r, 0f)), Mathf.Sqrt(Mathf.Max(radii.g, 0f)), Mathf.Sqrt(Mathf.Max(radii.b, 0f)),
                Mathf.Sqrt(Mathf.Max(radii.a, 0f)), QualitySettings.shadowCascades, QualitySettings.shadowProjection);
        }
        catch (System.Exception e)
        {
            return "could not be read back (" + e.Message + ")";
        }
        finally
        {
            RenderTexture.active = before;
        }
    }
}
