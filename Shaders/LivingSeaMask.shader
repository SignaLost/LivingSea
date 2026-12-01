// Marks where something is on screen, for Living Sea's water: the mod draws the local player's meshes with it into a
// mask right before the see-through things are drawn (modules/PlayerMask.cs), and the water's reflections leave out
// what the mask covers.
Shader "Hidden/LivingSea/Mask"
{
    SubShader
    {
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma target 3.5
            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            struct Point
            {
                float4 position : SV_POSITION;
                float4 screen : TEXCOORD0;
            };

            Point Vertex(float4 vertex : POSITION)
            {
                Point o;
                o.position = UnityObjectToClipPos(vertex);
                o.screen = ComputeScreenPos(o.position);
                COMPUTE_EYEDEPTH(o.screen.z);
                return o;
            }

            // Only where the player is in sight: behind a wall or a rock the mask stays empty, so the wall is still mirrored.
            float Fragment(Point i) : SV_Target
            {
                float scene = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.screen.xy / i.screen.w));
                clip(scene + 0.1 - i.screen.z);
                return 1.0;
            }
            ENDCG
        }
    }

    FallBack Off
}
