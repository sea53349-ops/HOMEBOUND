// 행성 지면 셰이더 (EnvDetail.cs). 땅과 잔돌이 함께 쓴다.
// 기존 Standard 재질과 같은 이름의 속성(_MainTex, _Color, _DetailAlbedoMap, _Glossiness)을 쓰고, 세 가지를 더한다:
//  - _GrainTex: 절차로 만든 잔자갈 무늬 (회색 0.5 기준, 2배 곱). 발밑을 가까이서 봐도 땅이 뭉개져 보이지 않는다.
//  - 정점 색: 땅은 수십 m 크기의 넓은 얼룩, 잔돌은 돌마다 다른 밝기 (0.5 기준, 2배 곱).
//  - 정점 알파 x _EmissionColor: 결정 싹·불씨 돌의 빛.
Shader "Homebound/Ground"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _DetailAlbedoMap ("Detail (x2)", 2D) = "grey" {}
        _GrainTex ("Grain (x2)", 2D) = "grey" {}
        _GrainStrength ("Grain Strength", Range(0, 1)) = 1
        _GrainNear ("Grain Fade Start (m)", Float) = 12
        _GrainFar ("Grain Fade End (m)", Float) = 36
        _MacroStrength ("Macro Strength", Range(0, 1)) = 1
        _Glossiness ("Smoothness", Range(0, 1)) = 0.08
        _EmissionColor ("Emission (x vertex alpha x2)", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _DetailAlbedoMap;
        sampler2D _GrainTex;
        fixed4 _Color;
        half _GrainStrength;
        float _GrainNear;
        float _GrainFar;
        half _MacroStrength;
        half _Glossiness;
        fixed4 _EmissionColor;

        struct Input
        {
            float2 uv_MainTex;
            float2 uv_DetailAlbedoMap;
            float2 uv_GrainTex;
            float4 color : COLOR;
            float3 worldPos;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 c = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb;
            c *= tex2D(_DetailAlbedoMap, IN.uv_DetailAlbedoMap).rgb * 2.0;
            fixed3 g = tex2D(_GrainTex, IN.uv_GrainTex).rgb * 2.0;
            // 잔자갈 무늬는 2.4m마다 반복되므로 먼 언덕에서는 격자처럼 보인다: 가까운 곳에만 입히고 멀어질수록 흐리게
            half fade = saturate((_GrainFar - distance(IN.worldPos, _WorldSpaceCameraPos)) / max(_GrainFar - _GrainNear, 0.01));
            c *= lerp(fixed3(1, 1, 1), g, _GrainStrength * fade);
            c *= lerp(fixed3(1, 1, 1), IN.color.rgb * 2.0, _MacroStrength);
            o.Albedo = c;
            o.Metallic = 0;
            o.Smoothness = _Glossiness;
            o.Emission = _EmissionColor.rgb * (IN.color.a * 2.0);   // 잔돌 중 결정 싹·불씨 돌만 정점 알파로 빛난다 (땅은 발광색이 검정)
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
