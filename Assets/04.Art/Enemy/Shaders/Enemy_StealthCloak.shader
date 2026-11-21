// 로그 은신 (URP). 몸 모양대로 뒤쪽 화면을 비틀어 그려 공기가 일렁이는 것처럼 보이게 하고, 윤곽선만 희미하게 빛낸다.
// 광전사 내려찍기 충격파(VFX_ShockRipple)와 같은 화면 굴절 방식이다.
// _Cloak 0 = 원래 몸(간단한 조명), 1 = 완전 은신. 그 사이는 노이즈 경계로 몸이 군데군데 투명해지며 바뀌고 경계가 빛난다.
// 화면 사본(_CameraOpaqueTexture)을 쓰므로 URP 에셋의 Opaque Texture가 켜져 있어야 한다 (PC_RPAsset은 켜져 있음).
// 화면 사본에는 불투명만 있으므로 렌더 큐를 2501(반투명 맨 앞)로 둔다. 은신 중 그림자가 생기지 않게 ShadowCaster 패스를 두지 않는다.
// RogueStealthView가 렌더러마다 사본을 만들어 원래 재질의 색 텍스처(_BaseMap·_BaseColor)를 옮겨 담는다.
Shader "BoneBreaker/Enemy/StealthCloak"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _Cloak ("Cloak (0 visible, 1 cloaked)", Range(0, 1)) = 1
        _Strength ("Distortion Strength", Range(0, 0.1)) = 0.025
        _WobbleScale ("Wobble Scale (per m)", Range(0.5, 20)) = 6
        _WobbleSpeed ("Wobble Speed", Range(0, 10)) = 2.5
        _RimColor ("Rim Color (alpha = amount)", Color) = (0.7, 0.85, 1, 0.22)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
        _EdgeColor ("Transition Edge Color", Color) = (0.6, 0.9, 1, 1)
        _EdgeWidth ("Transition Edge Width", Range(0, 0.3)) = 0.08
        _NoiseScale ("Transition Noise Scale (per m)", Range(0.5, 20)) = 5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-499" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "StealthCloak"
            Tags { "LightMode" = "UniversalForward" }
            // 굴절 색은 뒤 화면 그 자체라 섞지 않고 덮어쓴다. 몸끼리 앞뒤가 맞게 깊이를 쓴다
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float _Cloak;
                float _Strength;
                float _WobbleScale;
                float _WobbleSpeed;
                half4 _RimColor;
                float _RimPower;
                half4 _EdgeColor;
                float _EdgeWidth;
                float _NoiseScale;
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
                // 오브젝트 기준 위치: 움직여도 전환 노이즈 무늬가 몸에 붙어 있게
                float3 localPos : TEXCOORD3;
            };

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float ValueNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x),
                                 lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                                 lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.localPos = output.positionWS - TransformObjectToWorld(float3(0, 0, 0));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));

                // 원래 몸: 기본 텍스처 × (주 광원 + 주변광). 전환 중에만 보인다
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                Light light = GetMainLight();
                half3 lit = albedo * (saturate(dot(n, light.direction)) * light.color + SampleSH(n));

                // 은신: 화면 법선 방향으로 뒤 화면을 밀어 그리고, 시간에 따라 출렁이게 한다
                float2 screenUV = input.positionCS.xy / _ScaledScreenParams.xy;
                float3 normalVS = TransformWorldToViewDir(n);
                float t = _Time.y * _WobbleSpeed;
                float3 p = input.localPos * _WobbleScale;
                float2 wobble = float2(ValueNoise(p + float3(t, 0, 0)), ValueNoise(p + float3(0, t, 7.3))) - 0.5;
                float2 offset = (normalVS.xy + wobble * 1.5) * _Strength;
                half3 refracted = SampleSceneColor(screenUV + offset);
                float rim = pow(1.0 - saturate(dot(n, viewDir)), _RimPower);
                refracted += _RimColor.rgb * _RimColor.a * rim;

                // 전환: 노이즈 값이 _Cloak보다 작은 곳부터 은신한다. 0과 1에서는 경계가 남지 않게 끝을 넓힌다
                float noise = ValueNoise(input.localPos * _NoiseScale);
                float threshold = _Cloak * (1.0 + _EdgeWidth * 2.0) - _EdgeWidth;
                float cloaked = step(noise, threshold);
                float edge = (1.0 - smoothstep(0.0, _EdgeWidth, abs(noise - threshold))) * step(0.001, _Cloak) * step(_Cloak, 0.999);

                half3 color = lerp(lit, refracted, cloaked);
                color += _EdgeColor.rgb * edge;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
