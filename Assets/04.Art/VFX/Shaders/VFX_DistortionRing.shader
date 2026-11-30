// 굴절 충격파 링 (URP). 파티클(Horizontal Billboard)에 쓰며, 링 띠 안에서 뒤쪽 화면을 링 중심 쪽으로 당겨 그려
// 공간이 휘어 보이게 한다. 색은 거의 없고 아주 옅은 테두리 빛만 더한다.
// 화면 사본(_CameraOpaqueTexture)을 쓰므로 URP 에셋의 Opaque Texture가 켜져 있어야 한다 (PC_RPAsset은 켜져 있음).
// 파티클 색의 알파가 휘는 세기를 곱한다 (Color over Lifetime으로 퍼지며 약해지게).
// 화면 사본에는 반투명(먼지·균열 등)이 없으므로, 머티리얼 렌더 큐를 2501로 두어 다른 반투명보다 먼저 그린다.
Shader "BoneBreaker/VFX/DistortionRing"
{
    Properties
    {
        _Strength ("Distortion Strength", Range(0, 0.15)) = 0.085
        _RingRadius ("Ring Radius (UV)", Range(0.05, 0.5)) = 0.4
        _RingWidth ("Ring Width (UV)", Range(0.02, 0.4)) = 0.065
        _EdgeTint ("Edge Tint (alpha = amount)", Color) = (0.9, 0.95, 1, 0.04)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" }

        Pass
        {
            Name "DistortionRing"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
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
                half4 _EdgeTint;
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

            half4 Frag(Varyings input) : SV_Target
            {
                float2 fromCenter = input.uv - 0.5;
                float r = length(fromCenter);
                float2 dir = r > 1e-4 ? fromCenter / r : float2(0, 0);

                // ring profile: 1 on the ring line, 0 at +/- width (smooth bump)
                float x = (r - _RingRadius) / _RingWidth;
                float ring = saturate(1.0 - x * x);
                ring *= ring;

                // lens: pull the background toward the centre on the ring, a touch more on the outer side
                float lens = ring * (0.75 + 0.25 * saturate(x + 0.5));
                float2 offset = -dir * lens * _Strength * input.color.a;

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                half3 bent = SampleSceneColor(screenUV + offset);

                // faint rim light on the leading edge only, so the wave reads without becoming an opaque ring
                float rim = saturate(1.0 - abs(x - 0.6) * 2.5) * ring;
                bent += _EdgeTint.rgb * (_EdgeTint.a * rim * input.color.a);

                return half4(bent, ring * input.color.a);
            }
            ENDHLSL
        }
    }
}
