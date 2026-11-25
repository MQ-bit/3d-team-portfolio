// 굴절 궤적 띠 (URP). 메시 띠(소용돌이 궤적 등)에 쓰며, 띠 안에서 뒤쪽 화면을 노이즈 방향으로 밀어 그려 공간이 휘어 보이게 한다.
// VFX_DistortionRing과 같은 방식: 화면 사본(_CameraOpaqueTexture)을 쓰므로 URP 에셋의 Opaque Texture가 켜져 있어야 한다 (PC_RPAsset은 켜져 있음).
// 정점 색의 알파가 휘는 세기를 곱한다 (띠 가장자리 0 → 가운데 1, 수명이 다할수록 0).
// UV: u는 띠를 따라, v는 폭을 가로지른다. _NoiseTex(결 무늬)를 u 방향으로 흘려 휘는 방향이 물결치게 한다.
// 화면 사본에는 반투명이 없으므로, 머티리얼 렌더 큐를 2501로 두어 다른 반투명보다 먼저 그린다.
Shader "BoneBreaker/VFX/DistortionTrail"
{
    Properties
    {
        _NoiseTex ("Noise (grayscale)", 2D) = "gray" {}
        _Strength ("Distortion Strength", Range(0, 0.1)) = 0.055
        _NoiseScale ("Noise Scale (u, v)", Vector) = (1.5, 1, 0, 0)
        _ScrollSpeed ("Noise Scroll Speed (u per second)", Float) = 1.5
        _EdgeTint ("Edge Tint (alpha = amount)", Color) = (1, 0.3, 0.25, 0.05)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "DistortionTrail"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _NoiseTex_ST;
                float _Strength;
                float4 _NoiseScale;
                float _ScrollSpeed;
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
                // 폭 방향 굴곡: 가운데에서 가장 세고 가장자리에서 0 (정점 알파와 곱해 더 부드럽게)
                float across = sin(saturate(input.uv.y) * PI);
                float amount = across * input.color.a;

                // 두 번 읽은 노이즈로 휘는 방향(x, y)을 만든다. u 방향으로 흘러 물결이 궤적을 따라 지나간다
                float2 noiseUV = input.uv * _NoiseScale.xy + float2(_Time.y * _ScrollSpeed, 0);
                float nx = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV).r;
                float ny = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV * 1.37 + float2(0.31, 0.57)).r;
                float2 offset = (float2(nx, ny) - 0.5) * 2.0 * _Strength * amount;

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                half3 bent = SampleSceneColor(screenUV + offset);

                // 아주 옅은 붉은 테두리 빛만 더해, 굴곡이 보이되 불투명한 띠가 되지 않게 한다
                bent += _EdgeTint.rgb * (_EdgeTint.a * amount);
                return half4(bent, saturate(amount * 1.5));
            }
            ENDHLSL
        }
    }
}
