// 타들어 가며 사라지는 디졸브 (URP, 불투명 + 잘라내기). 사망 연출용으로 원래 재질 대신 잠깐 끼운다 (DeathDissolveVfx).
// 원래 색 텍스처(_BaseMap·_BaseColor)를 단순 조명(주광 + 환경광)으로 그리다가, _Dissolve(0→1)가 오르면
// 노이즈 + 높이(아래→위 또는 위→아래)로 정한 순서대로 픽셀이 사라진다.
// 사라지는 경계 바로 안쪽은 검게 그을리고(_CharColor), 그 끝에 가는 불씨 띠(_EdgeColor, HDR)가 빛난다.
// 높이 범위(_HeightMin·_HeightMax, 월드 Y)는 스크립트가 대상의 경계 상자로 넣는다. 그림자도 같이 잘린다.
Shader "BoneBreaker/VFX/DissolveBurn"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _NoiseTex ("Noise", 2D) = "gray" {}
        _NoiseScale ("Noise Scale", Float) = 2.5
        _Dissolve ("Dissolve", Range(0, 1)) = 0
        _HeightMin ("Height Min (world Y)", Float) = 0
        _HeightMax ("Height Max (world Y)", Float) = 2
        _HeightWeight ("Height Weight", Range(0, 1)) = 0.55
        [Toggle] _FromTop ("Burn From Top", Float) = 0
        _CharColor ("Char Color", Color) = (0.02, 0.015, 0.02, 1)
        _CharWidth ("Char Width", Range(0, 0.4)) = 0.12
        [HDR] _EdgeColor ("Edge Color", Color) = (2.2, 0.35, 0.12, 1)
        _EdgeWidth ("Edge Width", Range(0, 0.2)) = 0.03
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    TEXTURE2D(_BaseMap);
    SAMPLER(sampler_BaseMap);
    TEXTURE2D(_NoiseTex);
    SAMPLER(sampler_NoiseTex);

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        float4 _NoiseTex_ST;
        float _NoiseScale;
        float _Dissolve;
        float _HeightMin;
        float _HeightMax;
        float _HeightWeight;
        float _FromTop;
        half4 _CharColor;
        float _CharWidth;
        half4 _EdgeColor;
        float _EdgeWidth;
    CBUFFER_END

    // 0~1: 클수록 늦게 사라진다. 세 평면 노이즈(이음매 없음)와 높이를 섞는다
    float BurnOrder(float3 positionWS, float3 normalWS)
    {
        float3 w = pow(abs(normalWS), 4.0);
        w /= (w.x + w.y + w.z + 1e-4);
        float3 p = positionWS * _NoiseScale;
        float noise = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p.yz).r * w.x
                    + SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p.zx).r * w.y
                    + SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, p.xy).r * w.z;
        float height = saturate((positionWS.y - _HeightMin) / max(_HeightMax - _HeightMin, 0.01));
        height = lerp(height, 1.0 - height, _FromTop);
        return lerp(noise, height, _HeightWeight);
    }

    // 남은 정도: 0 이하면 이미 사라졌다. 경계 띠 폭만큼 진행을 늘려 0과 1에서 완전히 보이고 사라지게 한다
    float Remaining(float3 positionWS, float3 normalWS)
    {
        float span = 1.0 + _CharWidth + _EdgeWidth;
        return BurnOrder(positionWS, normalWS) - (_Dissolve * span - _EdgeWidth);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "DissolveBurn"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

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
                float remaining = Remaining(input.positionWS, n);
                clip(remaining);

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 lit = albedo * (saturate(dot(n, light.direction)) * light.color * light.shadowAttenuation + SampleSH(n));

                // 경계 쪽으로 갈수록 검게 그을리고, 맨 끝은 불씨로 빛난다
                float edge = 1.0 - smoothstep(0.0, _EdgeWidth, remaining);
                float charred = 1.0 - smoothstep(_EdgeWidth, _EdgeWidth + _CharWidth, remaining);
                half3 color = lerp(lit, _CharColor.rgb, charred * step(0.0001, _Dissolve));
                color += _EdgeColor.rgb * edge * step(0.0001, _Dissolve);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(Remaining(input.positionWS, normalize(input.normalWS)));
                return 0;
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

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half Frag(Varyings input) : SV_Target
            {
                clip(Remaining(input.positionWS, normalize(input.normalWS)));
                return 0;
            }
            ENDHLSL
        }
    }
}
