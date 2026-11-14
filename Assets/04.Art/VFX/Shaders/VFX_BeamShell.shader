// 광선 껍질 (URP, Additive). 광선을 감싼 원통 메시에 그려 굵고 입체적인 빛기둥으로 보이게 한다.
// 메시 UV: x는 길이 방향(0 구슬 쪽 → 1 바닥 쪽), y는 둘레 방향.
// 가장자리(프레넬)가 밝고 가운데는 옅어 속이 빈 에너지 관처럼 보이며, 길이 방향으로 흐르는 결과 맥박이 있다.
Shader "BoneBreaker/VFX/BeamShell"
{
    Properties
    {
        _NoiseTex ("Noise", 2D) = "gray" {}
        [HDR] _Color ("Color", Color) = (0.6, 0.18, 1.3, 1)
        [HDR] _CoreColor ("Core Color", Color) = (1.2, 0.8, 2, 1)
        _Intensity ("Intensity", Range(0, 4)) = 1
        _RimPower ("Rim Power", Range(0.5, 8)) = 1.6
        _FlowSpeed ("Flow Speed", Float) = 3
        _FlowScale ("Flow Scale", Float) = 3
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BeamShell"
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
                half4 _CoreColor;
                float _Intensity;
                float _RimPower;
                float _FlowSpeed;
                float _FlowScale;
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
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                float facing = abs(dot(n, v));
                float rim = pow(1.0 - facing, _RimPower);
                float core = pow(facing, 6.0);

                float t = _Time.y * _FlowSpeed;
                float2 uv = float2(input.uv.x * _FlowScale - t, input.uv.y * 2.0);
                float flow = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv).r;
                float flow2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv * 1.9 + float2(-t * 0.6, 0.3)).r;
                float grain = saturate(flow * 0.8 + flow2 * 0.6);

                // 구슬 쪽 끝은 부드럽게 시작하고, 바닥 쪽으로 갈수록 밝아진다
                float along = smoothstep(0.0, 0.12, input.uv.x) * lerp(0.7, 1.2, input.uv.x);
                float pulse = 0.85 + 0.15 * sin(_Time.y * 20.0 - input.uv.x * 12.0);
                half3 color = (_Color.rgb * rim * (0.5 + grain) + _CoreColor.rgb * core * 0.35) * along * pulse * _Intensity;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
