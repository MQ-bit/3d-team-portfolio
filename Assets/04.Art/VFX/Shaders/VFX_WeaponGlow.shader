// 무기 발광 (URP). 원래 텍스처를 단순 조명(주광 + 환경광)으로 그리고, 붉은 발광을 더한다.
// 발광 = (_GlowBase + 가장자리 림) × 맥박. 블룸이 켜져 있으면 HDR 색이 번져 더 빛나 보인다.
// 광전사 소용돌이처럼 잠깐 무기 머티리얼을 바꿔 끼울 때 쓴다 (그림자는 드리우지 않는다).
// 불투명이지만 렌더 큐를 Transparent+100으로 두어 회오리 같은 반투명 이펙트보다 나중에 그린다.
// 이펙트가 깊이를 쓰지 않으므로 무기가 이펙트에 덮이지 않고 또렷하게 보인다 (앞에 있는 불투명 물체에는 그대로 가려진다).
Shader "BoneBreaker/VFX/WeaponGlow"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [HDR] _GlowColor ("Glow Color", Color) = (2.5, 0.15, 0.08, 1)
        _GlowBase ("Glow Base", Range(0, 1)) = 0.25
        _RimPower ("Rim Power", Range(0.5, 8)) = 2
        _Tint ("Albedo Red Tint", Range(0, 1)) = 0.35
        _PulseSpeed ("Pulse Speed", Float) = 9
        _PulseAmount ("Pulse Amount", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Transparent+100" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "WeaponGlow"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _GlowColor;
                float _GlowBase;
                float _RimPower;
                float _Tint;
                float _PulseSpeed;
                float _PulseAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                // pull green/blue out so the added red glow reads as deep red instead of washing out to pink
                albedo = lerp(albedo, albedo * half3(1.0, 0.15, 0.1), _Tint);

                Light light = GetMainLight();
                half3 lit = albedo * (saturate(dot(n, light.direction)) * light.color + SampleSH(n));

                float rim = pow(1.0 - saturate(dot(n, v)), _RimPower);
                float pulse = 1.0 + sin(_Time.y * _PulseSpeed) * _PulseAmount;
                half3 glow = _GlowColor.rgb * ((_GlowBase + rim) * pulse);

                return half4(lit + glow, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                return TransformObjectToHClip(input.positionOS.xyz);
            }

            half Frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
