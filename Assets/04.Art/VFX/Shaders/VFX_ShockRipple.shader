// 굴곡진 파장 충격파 (URP). 파티클(Horizontal Billboard)에 쓴다.
// 링 테두리가 각도마다 다르게 출렁이며(Lobes·Wobble) 퍼지고, 앞머리 파장 뒤로 잔물결(Ripples)이 따라온다.
// 마루에서는 뒤쪽 화면을 바깥으로, 골에서는 안쪽으로 밀어 그려 공간이 물결처럼 휘어 보이게 하고,
// 기본은 색 없이 공기만 휘게 한다. 필요하면 마루에 색 빛(_CrestTint 알파)을 더하거나 골을 어둡게(_TroughDarken) 할 수 있다.
// 화면 사본(_CameraOpaqueTexture)을 쓰므로 URP 에셋의 Opaque Texture가 켜져 있어야 한다 (PC_RPAsset은 켜져 있음).
// 파티클 색의 알파가 휘는 세기·색 세기를 곱한다 (Color over Lifetime으로 퍼지며 약해지게).
// 깊이 검사를 하지 않으므로(ZTest Always) 바닥 높낮이와 상관없이 링 전체가 보인다.
// 머티리얼 렌더 큐를 2501로 두어 다른 반투명보다 먼저 그린다 (화면 사본에는 반투명이 없다).
Shader "BoneBreaker/VFX/ShockRipple"
{
    Properties
    {
        _Strength ("Distortion Strength", Range(0, 0.15)) = 0.07
        _RingRadius ("Ring Radius (UV)", Range(0.05, 0.5)) = 0.38
        _RingWidth ("Ring Width (UV)", Range(0.01, 0.2)) = 0.05
        _Wobble ("Wobble (radius ratio)", Range(0, 0.3)) = 0.08
        _Lobes ("Lobes", Range(1, 12)) = 5
        _WobbleSpeed ("Wobble Speed", Range(0, 20)) = 6
        _Ripples ("Trailing Ripples", Range(0, 4)) = 2
        _CrestTint ("Crest Tint (alpha = amount)", Color) = (1, 1, 1, 0)
        _TroughDarken ("Trough Darken", Range(0, 0.6)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "ShockRipple"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            // 울퉁불퉁한 바닥 타일이 납작한 링을 가리지 않게 깊이 검사를 하지 않는다 (잠깐 지나가는 화면 굴절이라 캐릭터 위에 그려져도 괜찮다)
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
                float _RingRadius;
                float _RingWidth;
                float _Wobble;
                float _Lobes;
                float _WobbleSpeed;
                float _Ripples;
                half4 _CrestTint;
                float _TroughDarken;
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
                float seed : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.color = input.color;
                // 이펙트마다 굴곡 모양이 다르게: 오브젝트 위치로 위상을 정한다
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                output.seed = frac(sin(dot(origin, float3(12.9898, 78.233, 37.719))) * 43758.5453) * 6.2831853;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 fromCenter = input.uv - 0.5;
                float r = length(fromCenter);
                float2 dir = r > 1e-4 ? fromCenter / r : float2(0, 0);
                float angle = atan2(fromCenter.y, fromCenter.x);

                // 각도마다 반지름이 출렁인다. 두 겹의 물결을 서로 다른 속도로 돌려 모양이 계속 바뀐다
                float t = _Time.y * _WobbleSpeed;
                float bend = sin(angle * _Lobes + input.seed + t) * 0.6
                           + sin(angle * (_Lobes * 2.0 + 1.0) - input.seed * 1.7 - t * 1.3) * 0.4;
                float radius = _RingRadius * (1.0 + bend * _Wobble);

                // s: 앞머리 파장에서 떨어진 거리(링 폭 단위). 0이 마루, 안쪽이 음수
                float s = (r - radius) / _RingWidth;
                // 앞쪽은 빨리 사라지고, 안쪽으로 Ripples개의 잔물결이 점점 약해지며 남는다
                float front = saturate(1.0 - s);
                float back = saturate(1.0 + s / (2.0 * max(_Ripples, 0.01) + 1.0));
                float envelope = s > 0.0 ? front * front : back * back;
                // 잔물결 진폭은 안쪽으로 갈수록 작아진다
                float wave = cos(s * PI) * envelope;

                float strength = input.color.a;
                float2 offset = -dir * wave * _Strength * strength;
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                half3 bent = SampleSceneColor(screenUV + offset);

                // 마루는 고유색 빛, 골은 살짝 어둡게
                float crest = saturate(wave);
                float trough = saturate(-wave);
                bent *= 1.0 - trough * _TroughDarken * strength;
                bent += _CrestTint.rgb * (_CrestTint.a * crest * crest * strength);

                return half4(bent, saturate(envelope * 1.5) * strength);
            }
            ENDHLSL
        }
    }
}
