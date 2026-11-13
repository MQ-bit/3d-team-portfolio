// 마법 오라 껍질 (URP). 캐릭터 메시를 법선 방향으로 살짝 부풀려 한 번 더 그리고, 가장자리(프레넬)만 빛나게 한다.
// 위로 흐르는 노이즈로 밝기를 흔들고, 정점도 시간에 따라 꿈틀대 일렁이는 느낌을 준다. Additive라 겹칠수록 밝아진다.
// _Intensity 0이면 보이지 않는다 (MageAuraVfx가 켜고 끈다).
Shader "BoneBreaker/VFX/AuraShell"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1.2, 0.35, 2.4, 1)
        _NoiseTex ("Noise", 2D) = "gray" {}
        _Intensity ("Intensity", Range(0, 2)) = 1
        _Width ("Shell Width", Range(0, 0.1)) = 0.035
        _Wobble ("Wobble", Range(0, 0.1)) = 0.02
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.2
        _NoiseScale ("Noise Scale", Float) = 1.6
        _FlowSpeed ("Flow Speed", Float) = 1.4
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "AuraShell"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _NoiseTex_ST;
                float _Intensity;
                float _Width;
                float _Wobble;
                float _RimPower;
                float _NoiseScale;
                float _FlowSpeed;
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
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                // 높이와 시간에 따라 부풀기가 출렁인다
                float wave = sin(positionWS.y * 9.0 - _Time.y * 6.0 + positionWS.x * 4.0) * 0.5 + 0.5;
                positionWS += normalWS * (_Width + _Wobble * wave) * saturate(_Intensity);
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = normalWS;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                float rim = pow(1.0 - saturate(dot(n, v)), _RimPower);

                // 위로 흐르는 불꽃 같은 얼룩
                float2 uv = float2(input.positionWS.x + input.positionWS.z, input.positionWS.y) * _NoiseScale;
                float flow = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv + float2(0.0, -_Time.y * _FlowSpeed)).r;
                float flow2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv * 0.6 + float2(_Time.y * 0.3, -_Time.y * _FlowSpeed * 0.7)).r;
                float flicker = saturate(flow * flow2 * 2.6);

                half3 color = _Color.rgb * (rim * (0.35 + flicker * 1.4) + rim * rim * 0.4) * _Intensity;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
