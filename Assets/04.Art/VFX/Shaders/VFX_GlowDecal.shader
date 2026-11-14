// 빛나는 바닥 데칼 (URP, Additive). 단위 큐브(-0.5~0.5)에 붙여 그리면, 큐브 안에 들어온 바닥 표면에만 텍스처를 투영한다.
// 화면 깊이(_CameraDepthTexture)로 바닥의 월드 위치를 되살려 큐브의 로컬 XZ를 UV로 쓴다. 바닥 높이가 달라도 Z-파이팅이 없다.
// URP 데칼(Shader Graphs/Decal)은 조명을 받아 어두운 씬에서 빛나지 않으므로, 불씨처럼 스스로 빛나야 하는 층에 쓴다.
// URP 에셋의 Depth Texture가 켜져 있어야 한다 (PC_RPAsset은 켜져 있음). _Opacity로 사라지게 한다.
Shader "BoneBreaker/VFX/GlowDecal"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _Color ("Color", Color) = (2, 0.8, 0.3, 1)
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Flicker ("Flicker", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "GlowDecal"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float _Opacity;
                float _Flicker;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 screenPos : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.screenPos.xy / input.screenPos.w;
                #if UNITY_REVERSED_Z
                    float depth = SampleSceneDepth(uv);
                #else
                    float depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, SampleSceneDepth(uv));
                #endif
                float3 positionWS = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 positionOS = TransformWorldToObject(positionWS);
                clip(0.5 - abs(positionOS));

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, positionOS.xz + 0.5);
                float flicker = 1.0 - _Flicker + _Flicker * (0.5 + 0.5 * sin(_Time.y * 23.0 + positionWS.x * 3.1 + positionWS.z * 2.3));
                return half4(tex.rgb * tex.a * _Color.rgb * _Opacity * flicker, 1.0);
            }
            ENDHLSL
        }
    }
}
