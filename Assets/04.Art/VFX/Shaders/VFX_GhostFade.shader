// 유령 몸 (URP). 캐릭터 메시를 반투명하게 그리고, 가장자리(프레넬)는 밝고 진하게, 아래로 갈수록 투명하게 사라진다.
// 높이는 오브젝트 원점(발밑) 기준 월드 높이로 잰다: _FadeLow 아래는 보이지 않고 _FadeHigh 위는 _Alpha만큼 보인다.
// 위로 흐르는 노이즈로 투명도를 일렁이게 해 형체가 연기처럼 흔들린다. _Alpha 0이면 보이지 않는다.
Shader "BoneBreaker/VFX/GhostFade"
{
    Properties
    {
        _Color ("Body Color", Color) = (0.03, 0.05, 0.06, 1)
        [HDR] _RimColor ("Rim Color", Color) = (0.35, 0.6, 0.7, 1)
        _RimPower ("Rim Power", Range(0.5, 8)) = 2.2
        _Alpha ("Alpha", Range(0, 1)) = 0.8
        _FadeLow ("Fade Low (m)", Float) = 0.2
        _FadeHigh ("Fade High (m)", Float) = 1.0
        _NoiseScale ("Noise Scale", Float) = 3.0
        _FlowSpeed ("Flow Speed", Float) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "GhostFade"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            // 한 겹만 보이게 깊이를 쓴다 (몸 안쪽 면이 겹쳐 진해지지 않게)
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _RimColor;
                float _RimPower;
                float _Alpha;
                float _FadeLow;
                float _FadeHigh;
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
                float height : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 originWS = TransformObjectToWorld(float3(0, 0, 0));
                output.positionWS = positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.height = positionWS.y - originWS.y;
                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            // 값 노이즈 (텍스처 없이)
            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float Noise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x),
                                 lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x),
                                 lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                float rim = pow(1.0 - saturate(dot(normalize(input.normalWS), viewDir)), _RimPower);
                float fade = smoothstep(_FadeLow, _FadeHigh, input.height);
                float flow = Noise(input.positionWS * _NoiseScale - float3(0, _Time.y * _FlowSpeed, 0));
                // 흐려지는 경계를 노이즈로 흔들어 연기처럼 끊어지게 한다
                fade = saturate(fade * (0.7 + 0.6 * flow) - (1.0 - fade) * 0.3 * flow);
                half3 color = _Color.rgb + _RimColor.rgb * rim;
                float alpha = _Alpha * fade * (0.45 + 0.55 * rim) * (0.85 + 0.15 * flow);
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
