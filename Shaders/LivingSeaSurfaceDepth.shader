// Puts the water's surface into a copy of the camera's depth, for the screen effects drawn after the water (the game's
// depth of field). The camera's own depth holds only what is drawn before see-through things, so without this those
// effects take each bit of water to be as far away as the bottom or the sky behind it. The mod draws pass 0 over the
// whole screen and then pass 1 with each water surface's mesh, right before the screen effects
// (modules/SurfaceDepth.cs). Pass 1 moves the mesh exactly as the water shader does.
Shader "Hidden/LivingSea/SurfaceDepth"
{
    SubShader
    {
        // The depth of everything solid, as the camera saw it, both as the value kept and as the depth tested against.
        Pass
        {
            ZTest Always
            ZWrite On
            Cull Off

            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma target 3.5
            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            // One triangle covering the screen.
            float4 Vertex(uint id : SV_VertexID) : SV_POSITION
            {
                float2 corner = float2((id << 1) & 2, id & 2);
                return float4(corner * 2.0 - 1.0, 0.5, 1.0);
            }

            float Fragment(float4 position : SV_POSITION, out float depth : SV_Depth) : SV_Target
            {
                float raw = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, position.xy / _ScreenParams.xy);
                depth = raw;
                return raw;
            }
            ENDCG
        }

        // The water's surface where it lies in front of what is already there.
        Pass
        {
            ZTest LEqual
            ZWrite On
            Cull Back

            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "LivingSeaWater.cginc"

            struct Pixel
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
            };

            Pixel Vertex(appdata_full v)
            {
                LivingSeaWaves(v);
                Pixel o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float Fragment(Pixel i) : SV_Target
            {
                ClipLod(i.world);
                return i.position.z;
            }
            ENDCG
        }
    }

    FallBack Off
}
