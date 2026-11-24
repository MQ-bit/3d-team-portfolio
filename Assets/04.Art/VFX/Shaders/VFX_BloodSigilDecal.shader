// 피의 문양 바닥 데칼 (URP). 단위 큐브(-0.5~0.5)에 붙여 그리면, 큐브 안에 들어온 바닥 표면에 문양을 투영한다 (VFX_GlowDecal과 같은 방식).
// 화면 깊이(_CameraDepthTexture)로 표면의 월드 위치를 되살려 큐브의 로컬 XZ를 UV로 쓴다. 상자의 위쪽(투영 축)을 마주 보는 면에만 그린다.
// _GroundOnly면 바닥 렌더링 레이어(Ground)가 붙은 표면에만 그리고, 끄면 상자 안의 몸 표면(광전사 등)에도 그린다.
// 두 패스로 그린다: 피(곱하기, 바닥 색에 핏빛과 그을음이 스며든다) + 빛(가산, 문양이 은은하게 일렁이고 타는 경계에 불씨가 붙는다).
// _MainTex: R = 문양 줄, G = 문양 둘레로 번지는 빛(줄에서 멀어질수록 0), B = 나타나는 순서(가운데부터), A = 타들어가는 노이즈(이음매 없음).
// 정형화된 문양이 낡아 보이게: 노이즈로 UV를 휘어 줄이 구불거리고 굵기가 군데군데 달라진다.
// _Dissolve(0~1): 나타나기. 노이즈가 이 값보다 작은 곳부터 불씨와 함께 그려진다.
// _Age(0~1): 타들어가기. 타는 노이즈가 이 값보다 작은 곳은 타서 사라지고(그을음만 남는다), 타는 경계에 불씨가 빛난다.
// URP 에셋의 Depth Texture가 켜져 있어야 한다 (PC_RPAsset은 켜져 있음).
Shader "BoneBreaker/VFX/BloodSigilDecal"
{
    Properties
    {
        _MainTex ("Sigil (R line, G glow, B reveal, A burn)", 2D) = "black" {}
        _BloodColor ("Blood Color (multiply)", Color) = (0.45, 0.05, 0.06, 0.85)
        _CharColor ("Char Color (multiply)", Color) = (0.25, 0.18, 0.16, 0.7)
        [HDR] _GlowColor ("Glow Color", Color) = (0.55, 0.04, 0.03, 1)
        [HDR] _EmberColor ("Ember Color", Color) = (1.1, 0.24, 0.05, 1)
        _Dissolve ("Reveal (0 hidden - 1 shown)", Range(0, 1)) = 1
        _Age ("Burn Age (0 fresh - 1 burned away)", Range(0, 1.2)) = 0
        _EdgeWidth ("Reveal Edge Width", Range(0.01, 0.3)) = 0.08
        _EmberWidth ("Ember Band Width", Range(0.005, 0.2)) = 0.05
        _CharWidth ("Char Band Width", Range(0.01, 0.5)) = 0.18
        _Warp ("Line Warp (UV)", Range(0, 0.05)) = 0.012
        _Thickness ("Line Thickness Variation", Range(0, 1)) = 0.5
        _Opacity ("Opacity", Range(0, 1)) = 1
        _ShimmerSpeed ("Shimmer Speed", Float) = 2.2
        _ShimmerRings ("Shimmer Rings", Float) = 6
        _ShimmerAmount ("Shimmer Amount", Range(0, 1)) = 0.35
        _Wear ("Wear (blood breakup by noise)", Range(0, 1)) = 0.45
        _FloorBlend ("Floor Blend (follow floor brightness)", Range(0, 1)) = 0.7
        _EdgeSoftness ("Outer Edge Softness", Range(0, 0.6)) = 0.35
        [Toggle] _GroundOnly ("Ground Only (floor decal)", Float) = 1
        _FacingMin ("Facing Min (dot with projector axis)", Range(0, 0.95)) = 0.55
        [Toggle] _CircleMask ("Circle Mask (round emblem)", Float) = 1
        _UnderInk ("Under Ink (dark layer under the lines)", Range(0, 1)) = 0
        _UnderWidth ("Under Ink Width (halo threshold)", Range(0.05, 1)) = 0.35
        _InkStrength ("Ink Strength", Range(0.5, 3)) = 1
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareRenderingLayerTexture.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

    // 바닥 렌더링 레이어 마스크 (GameLayers가 전역으로 넘긴다). 0이면(플레이 전 등) 거르지 않는다
    int _GroundRenderingLayerMask;

    TEXTURE2D(_MainTex);
    SAMPLER(sampler_MainTex);

    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        half4 _BloodColor;
        half4 _CharColor;
        half4 _GlowColor;
        half4 _EmberColor;
        float _Dissolve;
        float _Age;
        float _EdgeWidth;
        float _EmberWidth;
        float _CharWidth;
        float _Warp;
        float _Thickness;
        float _Opacity;
        float _ShimmerSpeed;
        float _ShimmerRings;
        float _ShimmerAmount;
        float _Wear;
        float _FloorBlend;
        float _EdgeSoftness;
        float _GroundOnly;
        float _FacingMin;
        float _CircleMask;
        float _UnderInk;
        float _UnderWidth;
        float _InkStrength;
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

    // 한 픽셀의 문양 상태
    struct Sigil
    {
        float strand;     // 문양 줄 (굵기가 들쭉날쭉)
        float halo;       // 줄 둘레로 번진 정도
        float inside;     // 문양 원 안 (가장자리로 갈수록 0)
        float shown;      // 나타난 정도 (나타나기)
        float revealEdge; // 막 나타나는 경계
        float remain;     // 아직 타지 않은 정도 (1 = 그대로, 0 = 타서 사라짐)
        float ember;      // 지금 타는 경계 (불씨)
        float charred;    // 타고 남은 그을음
        float wear;       // 핏자국이 닳은 정도
        float reveal;     // 나타나는 순서 값 (일렁임 흔들림에 쓴다)
        float floorLum;   // 바닥의 밝기 (0~1, 화면 사본에서 읽는다)
        float2 uv;
        float facingUp;
    };

    Varyings Vert(Attributes input)
    {
        Varyings output;
        output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
        output.screenPos = ComputeScreenPos(output.positionCS);
        return output;
    }

    // 이음매 없는 타는 노이즈 (A). 반복되는 UV라 밉맵 이음이 생기지 않게 0레벨로 읽는다
    float BurnNoise(float2 uv, float scale, float2 offset)
    {
        return SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, frac(uv * scale + offset), 0).a;
    }

    // 바닥 표면의 문양 좌표와 상태를 구한다. 큐브 밖·바닥이 아닌 표면이면 버린다
    Sigil Evaluate(Varyings input)
    {
        Sigil s;
        float2 screenUV = input.screenPos.xy / input.screenPos.w;
        #if UNITY_REVERSED_Z
            float depth = SampleSceneDepth(screenUV);
        #else
            float depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, SampleSceneDepth(screenUV));
        #endif
        float3 positionWS = ComputeWorldSpacePosition(screenUV, depth, UNITY_MATRIX_I_VP);
        float3 positionOS = TransformWorldToObject(positionWS);
        clip(0.5 - abs(positionOS));

        // 바닥 데칼이면 바닥 렌더링 레이어가 붙은 표면에만 (몸에 그릴 때는 상자 안의 몸 표면에 그린다)
        uint groundMask = (uint)_GroundRenderingLayerMask;
        if (_GroundOnly > 0.5 && groundMask != 0)
        {
            clip((LoadSceneRenderingLayer((uint2)input.positionCS.xy) & groundMask) != 0 ? 1 : -1);
        }

        float3 normalWS = normalize(cross(ddy(positionWS), ddx(positionWS)));
        // 투영 축(상자의 위쪽)을 마주 보는 면에만 그린다: 바닥이면 위를 보는 면, 등이면 뒤를 보는 면 (옆면·계단 턱 제외)
        float3 axisWS = normalize(mul((float3x3)UNITY_MATRIX_M, float3(0, 1, 0)));
        s.facingUp = saturate((abs(dot(normalWS, axisWS)) - _FacingMin) / 0.25);

        float2 uv = positionOS.xz + 0.5;
        s.uv = uv;

        // 정형화된 줄이 손으로 그은 것처럼 구불거리게 UV를 노이즈로 휜다
        float2 warp = float2(BurnNoise(uv, 1.7, float2(0.13, 0.71)), BurnNoise(uv, 1.7, float2(0.57, 0.29))) - 0.5;
        half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + warp * 2.0 * _Warp);

        // 줄 굵기가 군데군데 달라진다: 둘레 빛(G)을 노이즈마다 다른 문턱으로 잘라 줄에 덧붙인다
        float thick = BurnNoise(uv, 3.1, float2(0.41, 0.05));
        float threshold = lerp(0.97, 0.72, thick * _Thickness);
        s.strand = max(tex.r, smoothstep(threshold, threshold + 0.06, tex.g));
        s.halo = tex.g;
        s.reveal = tex.b;
        float r = length(uv - 0.5) * 2.0;
        // 바깥 경계는 원으로 딱 자르지 않고 노이즈를 따라 들쭉날쭉 옅어지며 바닥에 스며든다
        float edgeNoise = BurnNoise(uv, 2.2, float2(0.71, 0.37));
        float circle = 1.0 - smoothstep(1.0 - _EdgeSoftness * lerp(0.4, 1.4, edgeNoise), 1.0, r);
        // 띠 문신(원이 아닌 무늬)은 상자 끝에서만 노이즈를 따라 옅어진다
        float2 box = abs(uv - 0.5) * 2.0;
        float square = 1.0 - smoothstep(1.0 - _EdgeSoftness * lerp(0.4, 1.4, edgeNoise), 1.0, max(box.x, box.y));
        s.inside = lerp(square, circle, _CircleMask);

        // 바닥 밝기: 어두운 던전 바닥이라 밝기를 키워 0~1로 쓴다 (화면 사본이 없으면 회색이라 0.5 근처)
        half3 floorColor = SampleSceneColor(screenUV);
        s.floorLum = saturate(dot(floorColor, half3(0.2126, 0.7152, 0.0722)) * 4.0);

        // 나타나기: 가운데부터 노이즈를 따라 그려진다
        float shownAt = _Dissolve * (1.0 + _EdgeWidth);
        s.shown = saturate((shownAt - tex.b) / max(_EdgeWidth * 0.25, 1e-4));
        s.revealEdge = saturate(1.0 - abs(shownAt - tex.b - _EdgeWidth * 0.5) / (_EdgeWidth * 0.5))
                       * step(0.001, _Dissolve) * step(_Dissolve, 0.999);

        // 타들어가기: 큰 얼룩 + 잔 결의 노이즈가 _Age보다 작은 곳은 타서 사라진다
        float burn = BurnNoise(uv, 1.0, float2(0, 0)) * 0.65 + BurnNoise(uv, 2.6, float2(0.33, 0.61)) * 0.35;
        s.remain = smoothstep(_Age, _Age + 0.02, burn);
        s.ember = saturate(1.0 - abs(burn - _Age - _EmberWidth * 0.5) / (_EmberWidth * 0.5)) * step(0.001, _Age);
        // 탄 자리는 그을음이 남고, 타는 경계에 가까울수록 진하다
        float burned = 1.0 - s.remain;
        s.charred = burned * lerp(0.35, 1.0, saturate(1.0 - (_Age - burn) / _CharWidth));

        s.wear = lerp(1.0 - _Wear, 1.0, BurnNoise(uv, 3.7, float2(0.21, 0.21)));
        return s;
    }

    half4 FragBlood(Varyings input) : SV_Target
    {
        Sigil s = Evaluate(input);
        float fade = _Opacity * s.facingUp * s.inside;

        // 남아 있는 문양 줄은 진한 피, 둘레는 옅게 번진 피 (군데군데 닳는다)
        // 줄 밑에 한 겹 더 넓고 옅은 먹을 깔아(_UnderInk) 문신이 번진 듯 어둡게 가라앉게 한다
        float under = smoothstep(1.0 - _UnderWidth, 1.0, s.halo) * _UnderInk;
        float blood = saturate(max(s.strand * 0.9 + s.halo * 0.25, under)) * s.wear * s.remain * s.shown;
        // 탄 자리: 문양이 있던 곳 주변에 그을음이 남는다
        float soot = s.charred * saturate(s.strand + s.halo * 0.8 + 0.15) * s.shown;

        // 바닥을 따라 스민다: 어두운 틈·홈에는 더 진하게 고이고, 밝게 드러난 면에는 옅게 묻는다
        float seep = lerp(1.0, lerp(1.3, 0.65, s.floorLum), _FloorBlend);
        blood = saturate(blood * seep);
        soot = saturate(soot * seep);

        half3 color = lerp(half3(1, 1, 1), _BloodColor.rgb, saturate(_BloodColor.a * blood * fade * _InkStrength));
        color *= lerp(half3(1, 1, 1), _CharColor.rgb, _CharColor.a * soot * fade);
        // 곱하기 혼합: 바닥 무늬·조명이 그대로 비친다 (덧칠이 아니라 스며든 얼룩·그을음)
        return half4(color, 1.0);
    }

    half4 FragGlow(Varyings input) : SV_Target
    {
        Sigil s = Evaluate(input);
        float fade = _Opacity * s.facingUp * s.inside;

        // 일렁임: 중심에서 바깥으로 퍼지는 빛의 물결 + 노이즈로 흔들리는 밝기
        float r = length(s.uv - 0.5) * 2.0;
        float wave = 0.5 + 0.5 * sin((r * _ShimmerRings - _Time.y * _ShimmerSpeed) * 6.2832 + s.reveal * 3.0);
        float flicker = 0.85 + 0.15 * sin(_Time.y * 17.0 + s.reveal * 12.0);
        float shimmer = lerp(1.0, wave, _ShimmerAmount) * flicker;

        // 남은 줄은 은은하게, 타는 경계와 나타나는 경계에는 불씨가 붙는다 (줄 근처에서 더 밝게)
        float glow = (s.strand * 0.6 + s.halo * 0.3) * shimmer * s.shown * s.remain;
        float near = saturate(s.strand + s.halo * 0.6 + 0.12);
        float emberFlicker = 0.7 + 0.3 * sin(_Time.y * 23.0 + s.reveal * 40.0);
        float ember = (s.ember * s.shown + s.revealEdge) * near * emberFlicker;
        // 빛도 바닥을 따른다: 바닥이 밝게 드러난 면에서 빛나고 틈에서는 잦아들어, 바닥 무늬 위로 배어 나온다
        float lit = lerp(1.0, saturate(0.25 + s.floorLum * 1.1), _FloorBlend);
        glow *= lit;
        ember *= lerp(1.0, saturate(0.5 + s.floorLum * 0.8), _FloorBlend);
        half3 color = _GlowColor.rgb * glow + _EmberColor.rgb * ember;
        return half4(color * fade, 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        // 피·그을음: 바닥 색에 곱해 바닥에 스며든 얼룩처럼 묻는다
        Pass
        {
            Name "Blood"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend DstColor Zero
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlood
            ENDHLSL
        }

        // 빛: 문양이 은은하게 일렁이고, 나타나는·타는 경계에 불씨가 빛난다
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
