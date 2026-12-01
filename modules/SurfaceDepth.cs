using System.Collections.Generic;
using LivingSea.Common;
using LivingSea.Core;
using NullSignal.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace LivingSea.Modules;

/// <summary>
///     Lets the screen effects drawn after the water see its surface. The camera's depth texture holds only what is
///     drawn before see-through things, so the game's depth of field took each bit of water to be as far away as the
///     bottom or the sky behind it and blurred it by that. Right before the screen effects, a copy of that depth is
///     made with every water surface drawn into it (moved by the same waves), and the camera's depth texture is
///     pointed at the copy until the screen effects are done. Nothing drawn before the screen effects sees the copy,
///     so the water's own look and everything see-through drawn with it are unchanged.
/// </summary>
internal static class SurfaceDepth
{
    private const string ShaderName = "Hidden/LivingSea/SurfaceDepth";

    private static readonly int CopyProperty = Shader.PropertyToID("_LS_SurfaceDepth");
    private static readonly int CameraDepthProperty = Shader.PropertyToID("_CameraDepthTexture");

    /// <summary>The water material's own values that move and clip its surface; each surface's are handed to the copy.</summary>
    private static readonly int[] Floats =
    {
        Shader.PropertyToID("_WaterTime"),
        Shader.PropertyToID("_UseGlobalWind"),
        Shader.PropertyToID("_IsLod"),
        Shader.PropertyToID("_WaterEdge"),
        Shader.PropertyToID("_AshlandsDistance"),
        Shader.PropertyToID("_AshlandsYOffset")
    };

    private static readonly int DepthProperty = Shader.PropertyToID("_depth");

    /// <summary>One set of values per surface drawn this frame, kept for the next frames.</summary>
    private static readonly List<MaterialPropertyBlock> Blocks = new List<MaterialPropertyBlock>();

    private static readonly List<float> Depths = new List<float>(4);

    private static Shader _shader;
    private static Material _material;
    private static Camera _camera;
    private static CommandBuffer _before;
    private static CommandBuffer _after;
    private static int _drawn;

    /// <summary>Takes the shader from Living Sea's water bundle; without it the screen effects see the water as before.</summary>
    internal static void Found(Shader shader)
    {
        if (!shader || shader.name != ShaderName)
        {
            return;
        }

        if (!shader.isSupported)
        {
            Log.LogWarning("This graphics card cannot show Living Sea's water to the depth of field; it blurs the water by what lies behind it.");
            return;
        }

        _shader = shader;
    }

    /// <summary>Keeps the steps on the camera and lists this frame's water surfaces in them; called every frame while Living Sea's water is drawn.</summary>
    internal static void Tick(Camera camera, Shader water)
    {
        if (!_shader)
        {
            return;
        }

        if (camera != _camera)
        {
            Detach();

            if (camera)
            {
                Attach(camera);
            }
        }

        if (!_camera)
        {
            return;
        }

        _before.Clear();
        _before.GetTemporaryRT(CopyProperty, -1, -1, 24, FilterMode.Point, RenderTextureFormat.RFloat);
        _before.SetRenderTarget(CopyProperty);
        _before.ClearRenderTarget(true, true, Color.clear);
        _before.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);
        _drawn = 0;

        foreach (WaterVolume tile in WaterMover.SeaTilesNow)
        {
            if (tile)
            {
                Draw(tile.m_waterSurface, water);
            }
        }

        foreach (KeyValuePair<long, MeshRenderer> copy in FarWaves.Copies())
        {
            Draw(copy.Value, water);
        }

        foreach (MeshRenderer still in DryHollows.StillSurfaces())
        {
            Draw(still, water);
        }

        _before.SetGlobalTexture(CameraDepthProperty, CopyProperty);
        _before.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
    }

    /// <summary>Takes the steps off the camera, when the water is no longer drawn or the world is left.</summary>
    internal static void Detach()
    {
        if (_camera)
        {
            try
            {
                _camera.RemoveCommandBuffer(CameraEvent.BeforeImageEffects, _before);
                _camera.RemoveCommandBuffer(CameraEvent.AfterImageEffects, _after);
            }
            catch (System.Exception e)
            {
                Log.LogWarning("Living Sea could not take its water depth steps off the camera: " + e.Message);
            }
        }

        _camera = null;
    }

    private static void Attach(Camera camera)
    {
        if (!_material)
        {
            _material = new Material(_shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        _before = new CommandBuffer { name = "Living Sea: water surface into the depth for the screen effects" };

        // Afterwards the camera's own depth texture again, for anything drawn later this frame.
        _after = new CommandBuffer { name = "Living Sea: camera depth back after the screen effects" };
        _after.SetGlobalTexture(CameraDepthProperty, BuiltinRenderTextureType.Depth);
        _after.ReleaseTemporaryRT(CopyProperty);

        camera.AddCommandBuffer(CameraEvent.BeforeImageEffects, _before);
        camera.AddCommandBuffer(CameraEvent.AfterImageEffects, _after);
        _camera = camera;
    }

    /// <summary>Adds one water surface to the copy, if it is drawn by Living Sea's shader and can be seen.</summary>
    private static void Draw(MeshRenderer surface, Shader water)
    {
        if (!surface || !surface.enabled || !surface.isVisible)
        {
            return;
        }

        Material material = surface.sharedMaterial;

        if (!material || material.shader != water || !surface.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh)
        {
            return;
        }

        if (_drawn == Blocks.Count)
        {
            Blocks.Add(new MaterialPropertyBlock());
        }

        MaterialPropertyBlock block = Blocks[_drawn++];
        block.Clear();

        foreach (int property in Floats)
        {
            block.SetFloat(property, material.GetFloat(property));
        }

        material.GetFloatArray(DepthProperty, Depths);

        if (Depths.Count == 4)
        {
            block.SetFloatArray(DepthProperty, Depths);
        }

        _before.DrawMesh(filter.sharedMesh, surface.localToWorldMatrix, _material, 0, 1, block);
    }
}
