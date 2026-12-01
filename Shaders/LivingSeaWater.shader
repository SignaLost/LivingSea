// Living Sea's water. Laid out as the game's Custom/Water is, so it can take that shader's place on the same
// materials: the background is grabbed for the refraction, a first block of passes only marks where the water
// is (pushed back a little, so the water's own color block is not cut off by it), and a second draws it. Ship
// hulls write 2 into the stencil to keep the water out of them, so every pass skips stencil 2.
//
// The first subshader moves the mesh on new points the graphics card adds near the camera (the game's
// Tessellation setting picks it); the second is the same without them. The shared code is in
// LivingSeaWater.cginc.

Shader "LivingSea/Water"
{
    Properties
    {
        // The game's own water material values, by the same names, so its materials keep their look.
        _ColorTop ("Color top", Color) = (1,1,1,1)
        _ColorBottom ("Color bottom deep", Color) = (1,1,1,1)
        _ColorBottomShallow ("Color bottom shallow", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0, 1)) = 0.5
        _Metallic ("Metallic", Range(0, 1)) = 0
        _FoamTex ("Foam", 2D) = "white" {}
        _FoamHighTex ("Foam high", 2D) = "white" {}
        _RandomFoamTex ("Random Foam", 2D) = "white" {}
        _Normal ("Normalmap", 2D) = "bump" {}
        _NormalFine ("NormalFine", 2D) = "bump" {}
        _NormalPower ("NormalPower", Range(0, 5)) = 1
        _NormalScale ("NormalScale", Float) = 1
        _WaveVel ("WaveVel", Float) = 1
        _DepthFade ("DepthFade", Float) = 1
        _ShoreFade ("ShoreFade", Float) = 1
        _FoamDepth ("FoamDepth", Float) = 0.05
        _FoamColor ("FoamColor", Color) = (1,1,1,1)
        _RefractionScale ("Refraction Scale", Float) = 1
        _RefractionMax ("Refraction Max", Float) = 0.01
        _SurfaceColor ("SurfaceColor", Color) = (1,1,1,1)
        _Tess ("Tessellation", Range(1, 32)) = 4
        [MaterialToggle] _IsLod ("Is lod", Float) = 0
        _VisibleMaxDistance ("Lod distance", Float) = 0
        _WaterEdge ("World water edge", Float) = 9100
        _CurlTex ("Curl Noise", 3D) = "white" {}
        _BubbleTexture ("Bubble Texture", 2D) = "white" {}
        _AshlandsDistance ("Distance", Float) = 12000
        _AshlandsYOffset ("Y Offset", Float) = 4000
        _AshlandsSurfaceColor ("Surface Color", Color) = (1,1,1,1)
        _AshlandsFoamColor ("Foam Color", Color) = (1,1,1,1)
        _AshlandsColorTop ("Color top", Color) = (1,1,1,1)
        _AshlandsColorBottom ("Color bottom deep", Color) = (1,1,1,1)
        _AshlandsColorBottomShallow ("Color bottom shallow", Color) = (1,1,1,1)
    }

    SubShader
    {
        LOD 250
        Tags { "Queue" = "Transparent-100" "RenderType" = "Transparent" }

        Stencil
        {
            Ref 2
            Comp NotEqual
        }

        GrabPass { "_BackgroundTex" }

        ZWrite On
        ColorMask 0
        Offset 0, 10

        CGPROGRAM
        #pragma surface LivingSeaDepthSurface Nothing vertex:LivingSeaWaves tessellate:LivingSeaTessellation noforwardadd nolightmap nodynlightmap nodirlightmap nometa noshadow nofog noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 4.6
        #include "LivingSeaWater.cginc"
        ENDCG

        ZWrite Off
        ColorMask RGB
        Offset 0, 0

        CGPROGRAM
        #pragma surface LivingSeaSurface LivingSea vertex:LivingSeaWaves tessellate:LivingSeaTessellation alpha:fade finalcolor:LivingSeaFog nofog nolightmap nodynlightmap nodirlightmap nometa noshadow noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 4.6
        #include "LivingSeaWater.cginc"
        ENDCG
    }

    SubShader
    {
        LOD 200
        Tags { "Queue" = "Transparent-100" "RenderType" = "Transparent" }

        Stencil
        {
            Ref 2
            Comp NotEqual
        }

        GrabPass { "_BackgroundTex" }

        ZWrite On
        ColorMask 0
        Offset 0, 10

        CGPROGRAM
        #pragma surface LivingSeaDepthSurface Nothing vertex:LivingSeaWaves noforwardadd nolightmap nodynlightmap nodirlightmap nometa noshadow nofog noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 3.5
        #include "LivingSeaWater.cginc"
        ENDCG

        ZWrite Off
        ColorMask RGB
        Offset 0, 0

        CGPROGRAM
        #pragma surface LivingSeaSurface LivingSea vertex:LivingSeaWaves alpha:fade finalcolor:LivingSeaFog nofog nolightmap nodynlightmap nodirlightmap nometa noshadow noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 3.5
        #include "LivingSeaWater.cginc"
        ENDCG
    }

    FallBack Off
}
