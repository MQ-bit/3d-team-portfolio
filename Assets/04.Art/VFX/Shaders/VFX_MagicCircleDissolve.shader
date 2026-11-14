// 마법진 디졸브 (Blit 전용). 마법진 문양(_MainTex 알파)을 노이즈 + 중심에서 바깥으로 번지는 기울기로 드러낸다.
// 결과를 RenderTexture에 그리고, 데칼(DecalProjector) 머티리얼의 Base_Map이 그 RT를 쓴다 (데칼 셰이더를 고치지 않으려고).
// _Progress 0 = 아무것도 안 보임, 1 = 다 그려짐. 드러나는 경계에는 밝은 테두리(_EdgeColor)가 붙어 그려지는 느낌을 준다.
// 색은 RT에 직접 굽는다 (데칼 셰이더에 색 곱하기가 없다).
Shader "Hidden/BoneBreaker/VFX/MagicCircleDissolve"
{
    Properties
    {
        _MainTex ("Pattern (alpha)", 2D) = "white" {}
        _NoiseTex ("Noise", 2D) = "gray" {}
        _Progress ("Progress", Range(0, 1)) = 1
        _EdgeWidth ("Edge Width", Range(0.01, 0.5)) = 0.12
        _RadialWeight ("Radial Weight", Range(0, 1)) = 0.6
        _BaseColor ("Base Color", Color) = (0.42, 0.05, 0.68, 1)
        _CoreColor ("Core Color", Color) = (0.78, 0.6, 1, 1)
        _EdgeColor ("Edge Color", Color) = (1, 0.92, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 1
    }

    SubShader
    {
        ZTest Always Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _NoiseTex;
            float _Progress;
            float _EdgeWidth;
            float _RadialWeight;
            float4 _BaseColor;
            float4 _CoreColor;
            float4 _EdgeColor;
            float _Opacity;

            float4 frag(v2f_img i) : SV_Target
            {
                float4 pattern = tex2D(_MainTex, i.uv);
                float noise = tex2D(_NoiseTex, i.uv).r;
                float radius = saturate(length(i.uv - 0.5) * 2.0);

                // 0..1 사이의 "언제 드러나는가" 값: 중심이 먼저, 노이즈로 경계를 흩뜨린다
                float reveal = lerp(noise, radius, _RadialWeight);
                float front = _Progress * (1.0 + _EdgeWidth) - reveal;
                float visible = smoothstep(0.0, 0.015, front);
                float edge = 1.0 - smoothstep(0.0, _EdgeWidth, front);

                // 문양의 진한 선 중심은 밝은 라벤더, 옅은 가장자리는 보라
                float3 color = lerp(_BaseColor.rgb, _CoreColor.rgb, smoothstep(0.55, 1.0, pattern.a));
                color = lerp(color, _EdgeColor.rgb, edge * visible);

                return float4(color, pattern.a * visible * _Opacity);
            }
            ENDCG
        }
    }
}
