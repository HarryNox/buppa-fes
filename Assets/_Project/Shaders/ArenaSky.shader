// The night sky dome of the arena (gradient, stars and moon from the arena palette).
// Unlit and fog-free, and pinned to the far plane in the vertex shader, so the 420 m dome never
// clips against the camera's far plane and never needs a deep depth range.
// Bright texels (moon, stars) are pushed into HDR so bloom gives them a soft halo.
// When something flashes the fog colour away from _FogBase (the matsuri bomb's sky flash), the sky
// lights up with it, strongest at the horizon.
Shader "BuppaFes/ArenaSky"
{
    Properties
    {
        _BaseMap ("Palette", 2D) = "white" {}
        _Exposure ("Exposure", Float) = 1
        _GlowThreshold ("Glow Threshold", Range(0, 1)) = 0.7
        _Glow ("Glow (HDR boost of bright texels)", Float) = 2.5
        _FogBase ("Resting Fog Color", Color) = (0, 0, 0, 1)
        _FlashGain ("Flash Gain", Float) = 1.2
    }
    SubShader
    {
        // Last of the opaques (after the arena, so early-z rejects most of the dome).
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+450" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half _Exposure;
                half _GlowThreshold;
                half _Glow;
                half4 _FogBase;
                half _FlashGain;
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
                half height : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                // On the far plane (a hair inside it so it is not clipped).
                #if UNITY_REVERSED_Z
                    o.positionCS.z = o.positionCS.w * 1e-6;
                #else
                    o.positionCS.z = o.positionCS.w * (1.0 - 1e-6);
                #endif
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float3 dir = normalize(world - _WorldSpaceCameraPos);
                o.height = saturate(dir.y);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _Exposure;
                half lum = dot(c, half3(0.299, 0.587, 0.114));
                c *= 1.0 + _Glow * smoothstep(_GlowThreshold, 1.0, lum);

                half3 flash = max(unity_FogColor.rgb - _FogBase.rgb, 0.0);
                half horizon = 1.0 - i.height;
                c += flash * _FlashGain * (0.35 + 0.65 * horizon * horizon);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
