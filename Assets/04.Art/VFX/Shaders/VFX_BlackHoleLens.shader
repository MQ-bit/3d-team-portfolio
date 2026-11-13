// 블랙홀 중력 렌즈 구체 (URP). 실제 구체 메시로 그려 입체로 보인다.
// - 굴절: 화면 사본(_CameraOpaqueTexture)을 구체 표면 법선 방향으로 비틀어 뒤의 바닥·적이 구체 안으로 휘어 빨려 드는 것처럼 보이게 한다.
//   가장자리(시선과 비스듬한 면)일수록 많이 휘고, 중심 둘레로 돌려 소용돌이친다. URP 에셋의 Opaque Texture가 켜져 있어야 한다.
// - 소용돌이: 구체 축(로컬 +Z, BlackHoleVfx가 카메라 쪽으로 돌려 둔다)을 중심으로 감겨 드는 나선 줄기를 구체 표면에 그린다.
// - 입체감: 가운데로 갈수록 어둡게 가라앉고, 가장자리는 보라로 빛나며, 주광 방향의 반사광이 맺힌다.
Shader "BoneBreaker/VFX/BlackHoleLens"
{
    Properties
    {
        _NoiseTex ("Noise", 2D) = "gray" {}
        [HDR] _Color ("Streak Color", Color) = (0.55, 0.22, 1.0, 1)
        [HDR] _RimColor ("Rim Color", Color) = (0.8, 0.35, 1.6, 1)
        _ShadowColor ("Shadow Tint", Color) = (0.08, 0.01, 0.14, 1)
        _Refraction ("Refraction", Range(0, 0.3)) = 0.12
        _SwirlAngle ("Background Swirl (rad)", Range(0, 6)) = 2.2
        _Darken ("Darken", Range(0, 1)) = 0.8
        _Twist ("Twist", Float) = 3
        _Arms ("Streak Density", Float) = 10
        _Spin ("Spin Speed", Float) = 2.4
        _Inflow ("Inflow Speed", Float) = 1
        _StreakStrength ("Streak Strength", Range(0, 2)) = 0.7
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
        _Gloss ("Gloss", Range(8, 256)) = 64
        _GlossStrength ("Gloss Strength", Range(0, 2)) = 0.6
        _HoleAmount ("Hole Amount", Range(0, 1)) = 1
        [HDR] _CoreGlow ("Core Glow", Color) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BlackHoleLens"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST;
                half4 _Color;
                half4 _RimColor;
                half4 _ShadowColor;
                float _Refraction;
                float _SwirlAngle;
                float _Darken;
                float _Twist;
                float _Arms;
                float _Spin;
                float _Inflow;
                float _StreakStrength;
                float _RimPower;
                float _Gloss;
                float _GlossStrength;
                float _HoleAmount;
                half4 _CoreGlow;
            CBUFFER_END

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
                float3 directionOS : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.directionOS = normalize(input.positionOS.xyz);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                float ndv = saturate(dot(n, v));
                float edge = 1.0 - ndv;
                float t = _Time.y;

                // 굴절: 화면에서 법선 방향으로 밀고, 중심 둘레로 돌린다 (안쪽일수록 많이 돈다)
                float3 nVS = TransformWorldToViewDir(n);
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float2 bend = nVS.xy * _Refraction * (0.4 + edge);
                float swirl = _SwirlAngle * ndv * ndv;
                float s = sin(swirl);
                float c = cos(swirl);
                bend = float2(bend.x * c - bend.y * s, bend.x * s + bend.y * c);
                half3 background = SampleSceneColor(screenUV - bend);
                float shade = _Darken * smoothstep(0.1, 0.95, ndv);
                background = lerp(background, background * _ShadowColor.rgb * 2.0, shade) * (1.0 - shade * 0.65);

                // 축(+Z)을 중심으로 감겨 드는 나선: 극점(구멍)에서 거리 r, 축 둘레 각도
                float3 d = input.directionOS;
                float r = saturate(acos(saturate(d.z)) / 1.5707963);
                float angle = atan2(d.y, d.x);
                float logR = log(max(r, 0.02));
                float q = (angle - _Twist * logR + t * _Spin) / 6.2831853;
                float streak = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(q * _Arms, logR * 0.8 + t * _Inflow)).r * 0.6
                             + SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, float2(q * _Arms * 2.0, logR * 1.4 + t * _Inflow * 1.4 + 0.3)).r * 0.4;
                streak = pow(saturate(streak), 2.6) * 2.4 * _StreakStrength * smoothstep(0.05, 0.3, r);

                float rim = pow(edge, _RimPower);
                Light light = GetMainLight();
                float3 h = normalize(light.direction + v);
                // 반사광은 구체 테두리 쪽에만 맺힌다 (가운데는 빛이 빠져나오지 못하는 구멍이다)
                float gloss = pow(saturate(dot(n, h)), _Gloss) * _GlossStrength * smoothstep(0.15, 0.6, edge);

                half3 color = background + _Color.rgb * streak + _RimColor.rgb * rim + light.color * gloss;
                // 사건의 지평선: 가운데는 완전히 검다 (_HoleAmount 0이면 구멍 없이, 대신 _CoreGlow로 가운데를 밝힐 수 있다)
                color *= 1.0 - smoothstep(0.8, 0.93, ndv) * _HoleAmount;
                color += _CoreGlow.rgb * pow(ndv, 3.0);
                // 구체 가장자리는 배경과 자연스럽게 이어지게 살짝 투명하게 한다
                float alpha = smoothstep(0.0, 0.18, ndv);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
