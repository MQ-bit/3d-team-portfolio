// 블랙홀 강착 원반 (URP, Additive). 블랙홀 둘레에 눕힌 고리 메시에 그려 원근이 살아 있는 입체 원반으로 보이게 한다.
// 메시 UV는 평면 위치를 0~1로 옮긴 값이어야 한다 (가운데 0.5, 바깥 테두리 반지름 1).
// 안쪽 테두리(_InnerRadius)가 가장 밝고 바깥으로 갈수록 옅어진다. 빛줄기는 안쪽으로 감겨 드는 나선이고 시간에 따라 돈다.
// 한쪽이 더 밝게 빛나(_Doppler) 회전하는 원반처럼 보인다. 검은 코어가 깊이를 쓰므로 원반의 뒤쪽 절반은 코어에 가려진다.
Shader "BoneBreaker/VFX/BlackHoleDisk"
{
    Properties
    {
        _NoiseTex ("Noise", 2D) = "gray" {}
        [HDR] _Color ("Color", Color) = (0.6, 0.2, 1.2, 1)
        [HDR] _InnerColor ("Inner Color", Color) = (1.4, 0.9, 2.2, 1)
        _InnerRadius ("Inner Radius (0-1)", Range(0.05, 0.8)) = 0.3
        _Twist ("Twist", Float) = 2.4
        _Arms ("Streak Density", Float) = 10
        _Spin ("Spin Speed", Float) = 3
        _Inflow ("Inflow Speed", Float) = 0.8
        _Contrast ("Contrast", Range(1, 6)) = 2.4
        _Doppler ("Doppler Brightness", Range(0, 1)) = 0.55
        _Intensity ("Intensity", Range(0, 3)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BlackHoleDisk"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST;
                half4 _Color;
                half4 _InnerColor;
                float _InnerRadius;
                float _Twist;
                float _Arms;
                float _Spin;
                float _Inflow;
                float _Contrast;
                float _Doppler;
                float _Intensity;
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
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                if (r > 1.0 || r < _InnerRadius * 0.9)
                {
                    return 0;
                }

                float t = _Time.y;
                float angle = atan2(p.y, p.x);
                float logR = log(max(r, 0.001));
                float q = (angle - _Twist * logR + t * _Spin) / 6.2831853;
                float2 uv1 = float2(q * _Arms, logR * 0.9 + t * _Inflow);
                float2 uv2 = float2(q * _Arms * 2.0, logR * 1.6 + t * _Inflow * 1.3 + 0.41);
                float streak = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv1).r * 0.6
                             + SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv2).r * 0.4;
                streak = pow(saturate(streak), _Contrast) * 2.6;

                float band = (r - _InnerRadius) / (1.0 - _InnerRadius);
                float falloff = pow(saturate(1.0 - band), 1.7) * smoothstep(_InnerRadius * 0.9, _InnerRadius * 1.08, r);
                float glow = exp(-band * 6.0);
                float doppler = 1.0 + _Doppler * sin(angle);

                half3 color = lerp(_Color.rgb, _InnerColor.rgb, glow) * (streak * 0.8 + glow * 0.9) * falloff * doppler * _Intensity;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
