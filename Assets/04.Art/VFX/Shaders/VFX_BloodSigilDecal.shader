// 피의 문양 바닥 데칼 (URP). 단위 큐브(-0.5~0.5)에 붙여 그리면, 큐브 안에 들어온 바닥 표면에 문양을 투영한다 (VFX_GlowDecal과 같은 방식).
// 화면 깊이(_CameraDepthTexture)로 바닥의 월드 위치를 되살려 큐브의 로컬 XZ를 UV로 쓴다. 바닥 렌더링 레이어(Ground)·위를 보는 면에만 그린다.
// 두 패스로 그린다: 피(반투명, 바닥 위에 어두운 핏빛으로 묻는다) + 빛(가산, 문양을 따라 일렁인다).
// _MainTex: R = 문양 줄, G = 문양 둘레로 번지는 빛, B = 디졸브 노이즈.
// _Dissolve(0~1): 노이즈가 이 값보다 작은 곳부터 나타난다. 나타나는 경계는 _EdgeColor로 밝게 탄다.
// URP 에셋의 Depth Texture가 켜져 있어야 한다 (PC_RPAsset은 켜져 있음).
Shader "BoneBreaker/VFX/BloodSigilDecal"
{
    Properties
    {
        _MainTex ("Sigil (R line, G glow, B noise)", 2D) = "black" {}
        _BloodColor ("Blood Color", Color) = (0.28, 0.01, 0.03, 0.9)
        [HDR] _GlowColor ("Glow Color", Color) = (2.2, 0.15, 0.1, 1)
        [HDR] _EdgeColor ("Dissolve Edge Color", Color) = (4, 0.8, 0.4, 1)
        _Dissolve ("Dissolve (0 hidden - 1 shown)", Range(0, 1)) = 1
        _EdgeWidth ("Dissolve Edge Width", Range(0.01, 0.3)) = 0.08
        _Opacity ("Opacity", Range(0, 1)) = 1
        _ShimmerSpeed ("Shimmer Speed", Float) = 2.2
        _ShimmerRings ("Shimmer Rings", Float) = 6
        _ShimmerAmount ("Shimmer Amount", Range(0, 1)) = 0.6
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareRenderingLayerTexture.hlsl"

    // 바닥 렌더링 레이어 마스크 (GameLayers가 전역으로 넘긴다). 0이면(플레이 전 등) 거르지 않는다
    int _GroundRenderingLayerMask;

    TEXTURE2D(_MainTex);
    SAMPLER(sampler_MainTex);

    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        half4 _BloodColor;
        half4 _GlowColor;
        half4 _EdgeColor;
        float _Dissolve;
        float _EdgeWidth;
        float _Opacity;
        float _ShimmerSpeed;
        float _ShimmerRings;
        float _ShimmerAmount;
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

    // 바닥 표면의 문양 좌표를 구한다. 큐브 밖·바닥이 아닌 표면·옆면이면 버린다
    float2 SigilUV(Varyings input, out float facingUp)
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

        uint groundMask = (uint)_GroundRenderingLayerMask;
        if (groundMask != 0)
        {
            clip((LoadSceneRenderingLayer((uint2)input.positionCS.xy) & groundMask) != 0 ? 1 : -1);
        }

        float3 normalWS = normalize(cross(ddy(positionWS), ddx(positionWS)));
        facingUp = saturate((abs(normalWS.y) - 0.55) / 0.25);
        return positionOS.xz + 0.5;
    }

    // 디졸브: 노이즈가 _Dissolve보다 작은 곳이 보인다. edge = 막 나타나는 경계 (0~1)
    float Reveal(float noise, out float edge)
    {
        float shown = _Dissolve * (1.0 + _EdgeWidth);
        float visible = saturate((shown - noise) / max(_EdgeWidth * 0.25, 1e-4));
        edge = saturate(1.0 - abs(shown - noise - _EdgeWidth * 0.5) / (_EdgeWidth * 0.5)) * step(0.001, _Dissolve) * step(_Dissolve, 0.999);
        return visible;
    }

    half4 FragBlood(Varyings input) : SV_Target
    {
        float facingUp;
        float2 uv = SigilUV(input, facingUp);
        half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
        float edge;
        float visible = Reveal(tex.b, edge);
        // 문양 줄은 진한 피, 둘레는 옅게 번진 피
        float blood = saturate(tex.r + tex.g * 0.35);
        return half4(_BloodColor.rgb, _BloodColor.a * blood * visible * _Opacity * facingUp);
    }

    half4 FragGlow(Varyings input) : SV_Target
    {
        float facingUp;
        float2 uv = SigilUV(input, facingUp);
        half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
        float edge;
        float visible = Reveal(tex.b, edge);

        // 일렁임: 중심에서 바깥으로 퍼지는 빛의 물결 + 노이즈로 흔들리는 밝기
        float r = length(uv - 0.5) * 2.0;
        float wave = 0.5 + 0.5 * sin((r * _ShimmerRings - _Time.y * _ShimmerSpeed) * 6.2832 + tex.b * 3.0);
        float flicker = 0.85 + 0.15 * sin(_Time.y * 17.0 + tex.b * 12.0);
        float shimmer = lerp(1.0, wave, _ShimmerAmount) * flicker;

        float glow = (tex.r * 0.8 + tex.g * 0.6) * shimmer * visible;
        half3 color = _GlowColor.rgb * glow + _EdgeColor.rgb * edge * saturate(tex.r + tex.g);
        return half4(color * _Opacity * facingUp, 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        // 피: 바닥 위에 어두운 핏빛으로 묻는다
        Pass
        {
            Name "Blood"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlood
            ENDHLSL
        }

        // 빛: 문양을 따라 일렁이고, 나타나는 경계가 밝게 탄다
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragGlow
            ENDHLSL
        }
    }
}
