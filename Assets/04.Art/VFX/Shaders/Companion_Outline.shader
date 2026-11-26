// 동료 몸 테두리 빛 (11/26 송재현). 몸을 법선 방향으로 조금 부풀려 뒷면만 그리는 외곽선(inverted hull).
// 색은 HDR이라 블룸이 있으면 은은하게 빛난다. CompanionOutline이 몸 렌더러에 재질을 하나 더 붙이고 색을 MaterialPropertyBlock으로 준다.
Shader "BoneBreaker/Companion_Outline"
{
    Properties
    {
        [HDR] _OutlineColor ("Outline Color", Color) = (1, 0.8, 0.4, 1)
        _OutlineWidth ("Outline Width (m)", Float) = 0.03
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                // 두께는 월드 단위(m)로 잰다 (모델 크기 단위가 달라도 같은 두께)
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                // 법선은 물체→월드 방향 변환으로 옮기고, 길이가 0인 법선은 부풀리지 않는다 (NaN이면 화면 전체를 덮는다)
                float3 normalWS = TransformObjectToWorldDir(input.normalOS, false);
                float normalLength = length(normalWS);
                normalWS = normalLength > 1e-5 ? normalWS / normalLength : float3(0, 0, 0);
                output.positionCS = TransformWorldToHClip(positionWS + normalWS * _OutlineWidth);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
}
