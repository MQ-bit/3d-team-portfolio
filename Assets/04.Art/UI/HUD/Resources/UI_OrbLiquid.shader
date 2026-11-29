// HUD 구슬 액체: Image(Simple)를 _Level 높이까지만 그리고, 윗선을 물결 모양으로 일렁이게 한다.
// Image의 Filled(세로) 방식은 윗선이 반듯한 가로선이라 이 셰이더로 대신 자른다. 값은 UI_OrbRefill이 매 프레임 넣는다.
// 수면은 원근 없는 2D 물결선이고, 액체 무늬가 천천히 소용돌이친다 (디아블로 구슬 참고).
// 액체 질감(얼룩·입자)은 원래 쓰던 UI/HUD Frame Grayscale의 _LiquidDetail과 같은 계산이다 (HUD_OrbLiquidDetail 재질).
// 나머지(스텐실·클립·미리 곱한 알파)는 그 셰이더와 같다.
Shader "BoneBreaker/UI/OrbLiquid"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Level ("Level", Range(0, 1)) = 1
        _Amp ("Wave Amplitude", Float) = 0.01
        _Phase ("Wave Phase", Float) = 0
        _Freq ("Wave Frequency", Float) = 9
        _LiquidDetail ("Liquid Detail", Range(0, 1)) = 1
        _LiquidPatternScale ("Liquid Pattern Scale", Vector) = (1, 1, 0, 0)
        _Swirl ("Liquid Swirl Speed (rad/s)", Float) = 0.12
        _SurfaceColor ("Surface Color", Color) = (1, 1, 1, 0)
        _SurfaceGlow ("Surface Front Glow", Float) = 0

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;
            float _Level;
            float _Amp;
            float _Phase;
            float _Freq;
            float _LiquidDetail;
            float4 _LiquidPatternScale;
            float _Swirl;
            fixed4 _SurfaceColor;
            float _SurfaceGlow;

            // 액체 질감 노이즈 (UI/HUD Frame Grayscale와 같다)
            float Grain(float2 coordinate)
            {
                float3 cell = frac(float3(coordinate.xyx) * 0.1031);
                cell += dot(cell, cell.yzx + 33.33);
                return frac((cell.x + cell.y) * cell.z);
            }

            float Mottle(float2 coordinate)
            {
                float2 cell = floor(coordinate);
                float2 t = frac(coordinate);
                t = t * t * (3.0 - 2.0 * t);
                return lerp(lerp(Grain(cell), Grain(cell + float2(1, 0)), t.x),
                    lerp(Grain(cell + float2(0, 1)), Grain(cell + 1), t.x), t.y);
            }

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                half4 color = (tex2D(_MainTex, IN.texcoord) + _TextureSampleAdd) * IN.color;

                // 액체 질감: 얼룩(세 겹)과 미세 입자로 밝기를 흔든다.
                // 큰 얼룩 두 겹은 구슬 중심을 축으로 서로 반대로 천천히 돌아 액체가 소용돌이치는 것처럼 보인다 (디아블로 구슬 참고)
                [branch]
                if (_LiquidDetail > 0)
                {
                    float2 local = (IN.texcoord - 0.5) * _LiquidPatternScale.xy;
                    float2 uv = local + 0.5;
                    float swirlSin, swirlCos;
                    sincos(_Time.y * _Swirl, swirlSin, swirlCos);
                    float2 uvA = float2(local.x * swirlCos - local.y * swirlSin, local.x * swirlSin + local.y * swirlCos) + 0.5;
                    float2 uvB = float2(local.x * swirlCos + local.y * swirlSin * 0.7, -local.x * swirlSin * 0.7 + local.y * swirlCos) + 0.5;
                    float mottle = Mottle(uvA * 18.0) * 0.62 + Mottle(uvB * 47.0) * 0.28 + Mottle(uv * 110.0) * 0.10;
                    float grain = Grain(floor(uv * 215.0));
                    float density = lerp(0.58, 1.14, mottle) + (grain - 0.5) * 0.12;
                    color.rgb *= lerp(1.0, density, _LiquidDetail);
                }

                // 두 사인파를 겹친 물결. 가득 찼거나 비었을 때는 물결을 없앤다.
                // 수면은 2D 평면 구슬답게 원근 없이 가로 물결선 하나로만 그린다 (디아블로 구슬 참고)
                float x = IN.texcoord.x;
                float ends = saturate(min(_Level, 1.0 - _Level) / 0.05);
                float wave = (sin(x * _Freq + _Phase) * 0.6 + sin(x * _Freq * 2.3 - _Phase * 1.3) * 0.4) * _Amp * ends;
                float edge = _Level + wave;
                // 윗선의 실제 기울기로 부드럽게 한다 (세로만 보면 물결 비탈이 계단처럼 깨진다)
                float aa = clamp(fwidth(edge - IN.texcoord.y), 0.0005, 0.01);
                color.a *= saturate((edge - IN.texcoord.y) / aa + 0.5);

                // 몸통 부피감: 구슬 가장자리와 아래쪽은 어둡게, 왼쪽 위는 은은하게 밝게
                float2 p = IN.texcoord * 2.0 - 1.0;
                float shade = lerp(1.0, 0.62, smoothstep(0.25, 1.0, dot(p, p))) * lerp(0.82, 1.0, IN.texcoord.y);
                float2 toLight = p - float2(-0.4, 0.25);
                shade += exp(-dot(toLight, toLight) * 3.0) * 0.12;
                color.rgb *= shade;

                // 수면: 물결선을 따라 가는 밝은 선과, 그 아래로 짧게 번지는 빛 띠 (판처럼 칠하지 않고 질감 위에 빛만 더한다).
                // 물결 마루(볼록한 곳)일수록 더 반짝이고, 출렁이는 동안 더 밝다
                float waveN = wave / max(_Amp * ends, 0.00001);   // -1 ~ 1
                float crest = saturate(waveN * 0.5 + 0.5);
                float depth = max(edge - IN.texcoord.y, 0.0);
                float3 surfaceLight = lerp(_SurfaceColor.rgb, 1.0, 0.2);
                float surfaceLine = saturate(1.0 - depth / 0.010) * lerp(0.7, 1.4, crest * crest) * (0.9 * _SurfaceColor.a + _SurfaceGlow);
                float surfaceBand = exp(-depth / 0.045) * (0.16 * _SurfaceColor.a + _SurfaceGlow * 0.25);
                color.rgb = saturate(color.rgb + surfaceLight * (surfaceLine + surfaceBand));

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}
