// 부드러운 연기·안개 입자 (URP). 사각 판(Quad)에 가운데가 진하고 가장자리로 갈수록 사라지는 둥근 덩어리를 그린다.
// 노이즈로 가장자리를 울퉁불퉁하게 깎아 연기처럼 보이게 한다. _SrcBlend/_DstBlend를 SrcAlpha/One으로 두면 더해지는 빛(불꽃·혼불),
// SrcAlpha/OneMinusSrcAlpha(기본)면 덮는 연기.
// 최종 색 = _Color × 정점 색. 파티클 시스템에서는 Start Color·Color over Lifetime이 정점 색으로 들어온다.
// 렌더러마다 바꿀 때는 MaterialPropertyBlock(_Color, _Seed)을 쓴다. 텍스처가 필요 없다.
Shader "BoneBreaker/VFX/SoftPuff"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.4, 0.5, 0.6, 0.5)
        _Softness ("Softness", Range(0.5, 4)) = 1.8
        _NoiseScale ("Noise Scale", Float) = 3.0
        _Seed ("Seed", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 10
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SoftPuff"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Softness;
                float _NoiseScale;
                float _Seed;
                float _SrcBlend;
                float _DstBlend;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                return output;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float n = Noise(p * _NoiseScale + _Seed) * 0.6 + Noise(p * _NoiseScale * 2.3 - _Seed) * 0.4;
                float d = length(p) + (n - 0.5) * 0.55;
                float a = pow(saturate(1.0 - d), _Softness);
                half4 tint = _Color * input.color;
                return half4(tint.rgb, tint.a * a);
            }
            ENDHLSL
        }
    }
}
