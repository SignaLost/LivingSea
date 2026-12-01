using System.Collections.Generic;
using LivingSea.Common;
using NullSignal.Shared;
using UnityEngine;
using UnityEngine.Rendering;

namespace LivingSea.Modules;

/// <summary>
///     Keeps the local player out of the water's reflections. Right before the see-through things are drawn, the
///     player's meshes are drawn into a mask the size of the screen; the water's reflections treat whatever the mask
///     covers as found nowhere, so the sky probe stands in there. Other players and creatures are still mirrored.
/// </summary>
internal static class PlayerMask
{
    private const string ShaderName = "Hidden/LivingSea/Mask";

    private static readonly int MaskProperty = Shader.PropertyToID("_LS_PlayerMask");

    /// <summary>Seconds between looks at which meshes the player is drawn with, as gear changes them.</summary>
    private const float RefreshSeconds = 1f;

    private static readonly List<Renderer> Parts = new List<Renderer>();

    private static Shader _shader;
    private static Material _material;
    private static Camera _camera;
    private static CommandBuffer _before;
    private static CommandBuffer _after;
    private static Player _player;
    private static float _nextRefresh;

    /// <summary>Takes the shader from Living Sea's water bundle; without it the player is mirrored like everything else.</summary>
    internal static void Found(Shader shader)
    {
        if (shader && shader.name == ShaderName && shader.isSupported)
        {
            _shader = shader;
            Shader.SetGlobalTexture(MaskProperty, Texture2D.blackTexture);
        }
    }

    /// <summary>Draws this frame's mask, or none when the reflections are off; called every frame while Living Sea's water is drawn.</summary>
    internal static void Tick(Camera camera, bool reflecting)
    {
        if (!_shader || !reflecting)
        {
            Detach();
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

        Player player = Player.m_localPlayer;

        if (player != _player || Time.unscaledTime >= _nextRefresh)
        {
            _player = player;
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            Parts.Clear();

            if (player)
            {
                foreach (Renderer part in player.GetComponentsInChildren<Renderer>())
                {
                    if (part is SkinnedMeshRenderer || part is MeshRenderer)
                    {
                        Parts.Add(part);
                    }
                }
            }
        }

        _before.Clear();
        _before.GetTemporaryRT(MaskProperty, -1, -1, 0, FilterMode.Point, RenderTextureFormat.R8);
        _before.SetRenderTarget(MaskProperty);
        _before.ClearRenderTarget(false, true, Color.clear);

        foreach (Renderer part in Parts)
        {
            if (!part || !part.enabled || !part.gameObject.activeInHierarchy)
            {
                continue;
            }

            int pieces = part.sharedMaterials.Length;

            for (int piece = 0; piece < pieces; piece++)
            {
                _before.DrawRenderer(part, _material, piece, 0);
            }
        }

        _before.SetGlobalTexture(MaskProperty, MaskProperty);
        _before.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
    }

    /// <summary>Takes the steps off the camera.</summary>
    internal static void Detach()
    {
        if (_camera)
        {
            try
            {
                _camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, _before);
                _camera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, _after);
            }
            catch (System.Exception e)
            {
                Log.LogWarning("Living Sea could not take its player mask steps off the camera: " + e.Message);
            }
        }

        _camera = null;
        Shader.SetGlobalTexture(MaskProperty, Texture2D.blackTexture);
    }

    private static void Attach(Camera camera)
    {
        if (!_material)
        {
            _material = new Material(_shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        _before = new CommandBuffer { name = "Living Sea: the player kept out of the water's reflections" };

        // Afterwards an empty mask again, for anything else that reads it this frame.
        _after = new CommandBuffer { name = "Living Sea: player mask freed" };
        _after.SetGlobalTexture(MaskProperty, new RenderTargetIdentifier(Texture2D.blackTexture));
        _after.ReleaseTemporaryRT(MaskProperty);

        camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, _before);
        camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, _after);
        _camera = camera;
    }
}
