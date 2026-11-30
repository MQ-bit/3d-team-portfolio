// 바닥 범위 표시(인디케이터) 데칼 (URP, 반투명). GroundIndicator가 단위 큐브(-0.5~0.5)에 붙여 그린다.
// VFX_GlowDecal과 같은 방식: 화면 깊이(_CameraDepthTexture)로 바닥의 월드 위치를 되살려 큐브 안에 든 바닥에만 그린다.
// 바닥 높이가 달라도 Z-파이팅이 없고, 바닥 렌더링 레이어(Ground)가 붙은 위를 보는 면에만 그려 캐릭터 몸·벽·소품에는 묻지 않는다.
// 렌더링 레이어 텍스처는 렌더러의 Decal 기능에서 Use Rendering Layers가 켜져 있어야 만들어진다.
// 도형(사각형·원·부채꼴)은 텍스처가 아니라 거리 함수로 그려 크기·각도가 바뀌어도 테두리 두께가 일정하다.
// 질감: 월드에 고정된 노이즈로 붓질 얼룩·돌 균열을 얹고 테두리를 거칠게 깎아, 손으로 칠한 동굴 그림체에 맞춘다.
// 도형·색·투명도는 MaterialPropertyBlock으로 GroundIndicator가 매 프레임 넘긴다. URP 에셋의 Depth Texture가 켜져 있어야 한다.
Shader "BoneBreaker/Indicator/Ground"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Noise (R 얼룩, G 균열, B 결)", 2D) = "gray" {}
        _NoiseScale ("Noise Tile (m)", Float) = 2.5
        _EdgeRough ("Edge Roughness (m)", Range(0, 0.3)) = 0.09
        _CrackStrength ("Crack Strength", Range(0, 1)) = 0.45
        _InnerFade ("Inner Fade (m)", Float) = 1.2
        _OutlineWidth ("Outline Width (m)", Range(0, 0.2)) = 0.06
        _OutlineAlpha ("Outline Alpha", Range(0, 1)) = 0.45

        // 아래는 GroundIndicator가 PropertyBlock으로 덮어쓴다
        [HideInInspector] _Color ("Color", Color) = (1, 0.2, 0.1, 1)
        [HideInInspector] _Shape ("Shape (type, fill, edge width, -)", Vector) = (1, 0, 0.12, 0)
        [HideInInspector] _Dims ("Dims (a, b, box x, box z)", Vector) = (1, 1, 2, 2)
        [HideInInspector] _BoxCenter ("Box Center (x, z, 안쪽 부채꼴 반지름, 반각)", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Alphas ("Alphas (area, fill, edge, front)", Vector) = (0.2, 0.45, 0.85, 0.6)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "GroundIndicator"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareRenderingLayerTexture.hlsl"

            // 바닥 렌더링 레이어 마스크 (GameLayers가 전역으로 넘긴다). 0이면(플레이 전 등) 거르지 않는다
            int _GroundRenderingLayerMask;

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _NoiseScale;
                float _EdgeRough;
                float _CrackStrength;
                float _InnerFade;
                float _OutlineWidth;
                float _OutlineAlpha;
                half4 _Color;
                float4 _Shape;
                float4 _Dims;
                float4 _BoxCenter;
                float4 _Alphas;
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

            // 도형 공간(미터, 원점 = 시작점·중심·꼭짓점, +Y = 앞)에서의 부호 거리. 안쪽이 음수
            float SdRect(float2 p, float width, float len)
            {
                float2 q = abs(p - float2(0, len * 0.5)) - float2(width * 0.5, len * 0.5);
                return length(max(q, 0)) + min(max(q.x, q.y), 0);
            }

            // 부채꼴 (Inigo Quilez sdPie). c = (sin 반각, cos 반각)
            float SdSector(float2 p, float radius, float halfAngle)
            {
                float2 c = float2(sin(halfAngle), cos(halfAngle));
                p.x = abs(p.x);
                float l = length(p) - radius;
                float m = length(p - c * clamp(dot(p, c), 0, radius));
                return max(l, m * sign(c.y * p.x - c.x * p.y));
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

                // 바닥 렌더링 레이어가 붙은 표면에만 (벽·소품·캐릭터 제외). 덕분에 투영 높이를 경사·계단만큼 넉넉히 잡을 수 있다
                uint groundMask = (uint)_GroundRenderingLayerMask;
                if (groundMask != 0)
                {
                    clip((LoadSceneRenderingLayer((uint2)input.positionCS.xy) & groundMask) != 0 ? 1 : -1);
                }

                // 위를 보는 면에만 (캐릭터 몸·벽 옆면 제외). 화면 미분으로 표면 법선을 구한다
                float3 normalWS = normalize(cross(ddy(positionWS), ddx(positionWS)));
                float facingUp = saturate((abs(normalWS.y) - 0.55) / 0.25);

                float2 p = positionOS.xz * _Dims.zw + _BoxCenter.xy;
                int type = (int)round(_Shape.x);
                float fill = _Shape.y;
                float edgeWidth = _Shape.z;

                float d;
                float progress;
                float innerMask = 1;
                if (type == 0)
                {
                    d = SdRect(p, _Dims.x, _Dims.y);
                    progress = p.y / max(_Dims.y, 0.001);
                }
                else if (type == 1)
                {
                    d = length(p) - _Dims.x;
                    progress = length(p) / max(_Dims.x, 0.001);
                }
                else if (type == 2)
                {
                    d = _Dims.y >= PI - 0.001 ? length(p) - _Dims.x : SdSector(p, _Dims.x, _Dims.y);
                    progress = length(p) / max(_Dims.x, 0.001);
                }
                else
                {
                    // 11/29 (송재현) 부채꼴 둘의 합집합 (SectorPair): 윤곽이 하나라 겹친 곳에 테두리가 이중으로 생기지 않는다.
                    // 차오름은 안쪽 부채꼴 안에서만, 안쪽 반지름 기준으로. 안쪽 경계는 부드럽게 흐려 바깥 범위로 자연스럽게 넘어간다
                    float dOuter = _Dims.y >= PI - 0.001 ? length(p) - _Dims.x : SdSector(p, _Dims.x, _Dims.y);
                    float dInner = _BoxCenter.w >= PI - 0.001 ? length(p) - _BoxCenter.z : SdSector(p, _BoxCenter.z, _BoxCenter.w);
                    d = min(dOuter, dInner);
                    progress = length(p) / max(_BoxCenter.z, 0.001);
                    innerMask = 1 - smoothstep(-0.12, 0.12, dInner);
                }

                // 노이즈는 월드에 고정 (표시가 움직여도 무늬가 따라 미끄러지지 않아 바닥에 칠한 것처럼 보인다)
                float2 noiseUV = positionWS.xz / max(_NoiseScale, 0.01);
                half4 n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV);
                half4 n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, noiseUV * 2.7 + 0.37);

                // 테두리를 노이즈로 깎아 손으로 칠한 듯 거칠게
                float rough = d + (n1.r - 0.5) * 2.0 * _EdgeRough + (n2.b - 0.5) * 0.4 * _EdgeRough;
                float aa = clamp(fwidth(d), 0.002, 0.05);
                float inside = 1 - smoothstep(-aa, aa, rough);
                float rim = inside * (1 - smoothstep(edgeWidth * 0.55, edgeWidth, -rough));
                // 가장자리로 갈수록 진하게 (가운데는 바닥이 보이게)
                float towardEdge = saturate(1 + rough / max(_InnerFade, 0.01));

                float crack = n2.g * _CrackStrength;
                float paint = lerp(0.6, 1.2, n1.r) * (1 - crack);

                float areaA = _Alphas.x * paint * lerp(0.55, 1.0, towardEdge);

                // 차오르는 부분: 사각형은 시작점에서 앞으로, 원·부채꼴은 가운데서 바깥으로
                float fillEdge = progress + (n1.b - 0.5) * 0.04;
                float filled = (fill > 0.0001 ? 1 - smoothstep(fill - 0.015, fill, fillEdge) : 0) * innerMask;
                float fillA = _Alphas.y * filled * lerp(0.75, 1.15, n1.r) * (1 - crack * 0.6);
                // 차오르는 앞머리 띠 (다 차면 사라진다)
                float frontBand = fill > 0.0001 && fill < 0.999 ? saturate(1 - abs(fillEdge - fill) * 18) : 0;
                float frontA = _Alphas.w * frontBand;

                float rimA = rim * _Alphas.z * lerp(0.75, 1.1, n2.r);
                float alpha = saturate(max(areaA, fillA) + rimA + frontA) * inside;

                // 테두리 바깥의 얇은 어두운 선 (만화풍 외곽선. 밝은 바닥에서도 범위가 읽히게)
                float outline = (1 - inside) * (1 - smoothstep(_OutlineWidth * 0.4, _OutlineWidth, rough));
                float outlineA = outline * _Alphas.z * _OutlineAlpha;

                // 균열은 어둡게, 테두리·앞머리는 밝게
                half3 color = _Color.rgb * (1 - crack * 0.6) * (1 + rim * 0.35 + frontBand * 0.6);
                half3 dark = _Color.rgb * 0.25;
                float totalA = alpha + outlineA;
                color = totalA > 0.0001 ? (color * alpha + dark * outlineA) / totalA : color;
                return half4(color, saturate(totalA) * facingUp * _Color.a);
            }
            ENDHLSL
        }
    }
}
