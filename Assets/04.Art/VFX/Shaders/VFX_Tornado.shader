// 회오리 메시 (URP). 위로 넓어지는 원뿔 메시(uv.x = 둘레, uv.y = 높이)에 쓴다.
// 정점: 높이에 따라 비틀고(_Twist) 시간에 따라 흔들어(_Wobble) 휘몰아치는 실루엣을 만든다.
// 픽셀: 기울인 UV로 노이즈 두 장을 다른 속도로 흘려 나선 띠를 만들고, _Erode 아래는 깎아 낸다.
// 위아래 끝과 옆면 가장자리(시선과 비스듬한 면)는 흐리게 해 원통 티가 나지 않게 한다.
// _Fade(0~1)는 TornadoMeshVfx가 MaterialPropertyBlock으로 넣어 나타나고 사라지게 한다.
Shader "BoneBreaker/VFX/Tornado"
{
    Properties
    {
        _NoiseTex ("Noise (tileable, R)", 2D) = "white" {}
        [HDR] _ColorDark ("Color Dark", Color) = (0.25, 0.02, 0.02, 1)
        [HDR] _ColorBright ("Color Bright", Color) = (1.6, 0.25, 0.18, 1)
        _Tiling ("Noise Tiling (around, up)", Vector) = (2, 1, 0, 0)
        _Scroll ("Scroll Speed (around, up)", Vector) = (0.9, 0.6, 0, 0)
        _Skew ("Spiral Skew", Float) = 0.8
        _Erode ("Erode", Range(0, 1)) = 0.35
        _Softness ("Erode Softness", Range(0.01, 0.5)) = 0.15
        _EdgePower ("Edge Fade Power", Range(0.1, 4)) = 1.2
        _Twist ("Twist (rad over height)", Float) = 1.2
        _Wobble ("Wobble (m at top)", Float) = 0.15
        _Opacity ("Opacity", Range(0, 1)) = 0.8
        _Fade ("Fade", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Tornado"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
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
                half4 _ColorDark;
                half4 _ColorBright;
                float4 _Tiling;
                float4 _Scroll;
                float _Skew;
                float _Erode;
                float _Softness;
                float _EdgePower;
                float _Twist;
                float _Wobble;
                float _Opacity;
                float _Fade;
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

            float2 Rotate(float2 v, float angle)
            {
                float s = sin(angle);
                float c = cos(angle);
                return float2(c * v.x - s * v.y, s * v.x + c * v.y);
            }

            Varyings Vert(Attributes input)
            {
                float h = input.uv.y;
                float t = _Time.y;

                // twist more toward the top, with a little breathing so it never looks rigid
                float angle = _Twist * h + sin(t * 3.0 + h * 4.0) * 0.15;
                float3 p = input.positionOS.xyz;
                p.xz = Rotate(p.xz, angle);
                p.xz += float2(sin(t * 2.3 + h * 3.0), cos(t * 1.7 + h * 2.5)) * (_Wobble * h);

                float3 n = input.normalOS;
                n.xz = Rotate(n.xz, angle);

                Varyings output;
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(n);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float2 uv = input.uv;

                // skewed UVs turn horizontal streaks into a spiral; two layers at different speeds break repetition
                float2 uv1 = float2(uv.x * _Tiling.x + uv.y * _Skew + t * _Scroll.x, uv.y * _Tiling.y - t * _Scroll.y);
                float2 uv2 = float2(uv.x * _Tiling.x * 1.7 - uv.y * _Skew * 0.6 + t * _Scroll.x * 1.4,
                                    uv.y * _Tiling.y * 0.8 - t * _Scroll.y * 0.7 + 0.37);
                float n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv1).r;
                float n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv2).r;
                float noise = n1 * 0.65 + n2 * 0.55;

                float heightMask = smoothstep(0.0, 0.12, uv.y) * (1.0 - smoothstep(0.8, 1.0, uv.y));
                float shape = noise * heightMask;
                float alpha = smoothstep(_Erode, _Erode + _Softness, shape);

                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                float facing = abs(dot(normalize(input.normalWS), viewDir));
                alpha *= pow(saturate(facing), _EdgePower);

                half3 color = lerp(_ColorDark.rgb, _ColorBright.rgb, saturate((shape - _Erode) * 2.5));
                return half4(color, saturate(alpha * _Opacity * _Fade));
            }
            ENDHLSL
        }
    }
}
