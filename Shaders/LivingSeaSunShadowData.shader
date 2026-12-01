// Writes where the sun's shadow map lies in the world into a small texture, one value to a pixel, for Living Sea's
// water. The mod draws it on the sun right before Unity turns the shadow map into the screen's shadows, when Unity has
// set these values for the sun (modules/SunShadows.cs). The water reads them back in the same order
// (SunShadowDatum in LivingSeaWater.cginc); the two must change together.
Shader "Hidden/LivingSea/SunShadowData"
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

            // The frame the mod stamped, so the water can tell shadows drawn this frame from old ones.
            float _LS_FrameStamp;

            struct Point
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Pixel
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Pixel Vertex(Point v)
            {
                Pixel o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float4 Fragment(Pixel i) : SV_Target
            {
                int index = (int)floor(i.uv.x * 32.0);

                if (index < 16)
                {
                    return unity_WorldToShadow[index / 4][index % 4];
                }

                if (index < 20)
                {
                    return unity_ShadowSplitSpheres[index - 16];
                }

                if (index == 20)
                {
                    return unity_ShadowSplitSqRadii;
                }

                if (index == 21)
                {
                    return _LightSplitsNear;
                }

                if (index == 22)
                {
                    return _LightSplitsFar;
                }

                if (index == 23)
                {
                    return _LightShadowData;
                }

                if (index == 24)
                {
                    return unity_ShadowFadeCenterAndType;
                }

                if (index == 26)
                {
                    return float4(_LS_FrameStamp, 1.0, 0.0, 0.0);
                }

                return 0;
            }
            ENDCG
        }
    }
}
