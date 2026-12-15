// Warm light pools on the plaza floor from the stalls, lanterns and gates, without real-time lights.
// The texture is a top-down map of the light falling on the ground, made by the scene builder from
// the arena's own emissive geometry. Blend DstColor One gives  floor x (1 + light): it lights the
// floor's colour the way a lamp would, and is drawn on a single flat quad (one draw call).
// Anything standing on the floor hides it through the depth test. Fog fades it with distance.
Shader "BuppaFes/GroundGlow"
{
    Properties
    {
        _BaseMap ("Light Map", 2D) = "black" {}
        _Intensity ("Intensity", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-200" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "Unlit"
            Blend DstColor One
            ZWrite Off
            Offset -1, -1
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half _Intensity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 light = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _Intensity;
                // Fogged pixels show the fog, not the floor: fade the light out with them.
                light = MixFogColor(light, half3(0, 0, 0), i.fogFactor);
                return half4(light, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
