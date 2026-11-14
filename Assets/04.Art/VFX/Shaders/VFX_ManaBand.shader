// 마력 띠 (URP, Additive). 구체 둘레를 도는 리본 메시(호 모양 띠)에 그린다.
// 메시 UV: x는 띠 길이 방향(0 꼬리 → 1 머리), y는 띠 폭 방향(0~1).
// 머리 쪽이 밝고 꼬리로 갈수록 옅어지며, 띠를 따라 흐르는 노이즈 결이 있다. 폭 가장자리는 부드럽게 사라진다.
// _Intensity로 진하기를 바꾼다 (ArcaneStormVfx가 띠마다 MaterialPropertyBlock으로 넣는다).
Shader "BoneBreaker/VFX/ManaBand"
{
    Properties
    {
        _NoiseTex ("Noise", 2D) = "gray" {}
        [HDR] _Color ("Color", Color) = (0.55, 0.15, 1.2, 1)
        [HDR] _HeadColor ("Head Color", Color) = (1.1, 0.6, 2.0, 1)
        _Intensity ("Intensity", Range(0, 4)) = 1
        _FlowSpeed ("Flow Speed", Float) = 2
        _FlowScale ("Flow Scale", Float) = 4
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ManaBand"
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
                half4 _HeadColor;
                float _Intensity;
                float _FlowSpeed;
                float _FlowScale;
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
                float u = input.uv.x;
                float v = input.uv.y;
                float t = _Time.y * _FlowSpeed;
                float flow = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(u * _FlowScale - t, v * 0.6)).r;
                float flow2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(u * _FlowScale * 2.3 - t * 1.6, v * 1.3 + 0.4)).r;
                float grain = saturate(flow * 0.7 + flow2 * 0.6);

                float along = smoothstep(0.0, 0.75, u) * (1.0 - smoothstep(0.93, 1.0, u));
                float across = sin(v * 3.14159);
                float edgeGlow = pow(across, 0.6) * 0.5 + pow(across, 6.0) * 0.8;
                half3 color = lerp(_Color.rgb, _HeadColor.rgb, smoothstep(0.6, 1.0, u));
                color *= along * edgeGlow * (0.45 + grain * 1.2) * _Intensity;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
