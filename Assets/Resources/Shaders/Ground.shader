// 행성 지면 셰이더 (EnvDetail.cs, GroundSurface.cs). 땅과 잔돌이 함께 쓴다.
// 기존 Standard 재질과 같은 이름의 속성(_MainTex, _Color, _DetailAlbedoMap, _Glossiness)을 쓰고, 다음을 더한다:
//  - _GrainTex: 절차로 만든 잔자갈 무늬 (회색 0.5 기준, 2배 곱). 발밑을 가까이서 봐도 땅이 뭉개져 보이지 않는다.
//  - 정점 색: 땅은 수십 m 크기의 넓은 얼룩, 잔돌은 돌마다 다른 밝기 (0.5 기준, 2배 곱).
//  - 정점 알파 x _EmissionColor: 결정 싹·불씨 돌의 빛.
//  - _BumpMap: 지표 그림의 밝기를 높이로 보고 코드로 만든 요철(노멀) 지도. 햇빛이 알갱이마다 그늘을 만든다.
//  - _GrainBump: 잔자갈 무늬로 만든 잔요철 (발밑 2~10m에만). 2.4m 한 주기만 쓰면 물결처럼 줄지어 보여서
//    돌리고 키운 둘째 좌표(주기 약 4.5m)와 반씩 섞어 줄무늬를 깬다.
//  - _AntiTile: 같은 그림을 돌리고 키운 두 번째 사본을 잡음(_NoiseTex)으로 섞어 24m마다 같은 무늬가 반복되는 느낌을 깬다.
//  잔돌 재질은 요철·섞기를 쓰지 않는다 (기본값: 평평한 노멀, _AntiTile 0).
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
        [Normal] _BumpMap ("Normal (from albedo)", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 2)) = 1
        [Normal] _GrainBump ("Grain Normal", 2D) = "bump" {}
        _GrainBumpScale ("Grain Normal Strength", Range(0, 2)) = 0
        _GrainBumpNear ("Grain Normal Fade Start (m)", Float) = 2
        _GrainBumpFar ("Grain Normal Fade End (m)", Float) = 10
        _NoiseTex ("Anti-tile Noise", 2D) = "grey" {}
        _AntiTile ("Anti-tile Mix", Range(0, 1)) = 0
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
        sampler2D _BumpMap;
        sampler2D _GrainBump;
        sampler2D _NoiseTex;
        fixed4 _Color;
        half _GrainStrength;
        float _GrainNear;
        float _GrainFar;
        half _MacroStrength;
        half _Glossiness;
        fixed4 _EmissionColor;
        half _BumpScale;
        half _GrainBumpScale;
        float _GrainBumpNear;
        float _GrainBumpFar;
        half _AntiTile;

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
            float2 uv = IN.uv_MainTex;
            // 반복 깨기: 37도 돌리고 0.61배로 키운 두 번째 좌표. 섞는 비율은 약 9m 크기의 잡음 얼룩
            const float cs = 0.7986, sn = 0.6018;
            float2 uv2 = float2(uv.x * cs - uv.y * sn, uv.x * sn + uv.y * cs) * 0.61 + float2(0.37, 0.71);
            half mixT = 0;
            if (_AntiTile > 0.001)
                mixT = smoothstep(0.38, 0.62, tex2D(_NoiseTex, uv * 0.37).r) * _AntiTile;

            fixed3 c = lerp(tex2D(_MainTex, uv).rgb, tex2D(_MainTex, uv2).rgb, mixT) * _Color.rgb;
            c *= tex2D(_DetailAlbedoMap, IN.uv_DetailAlbedoMap).rgb * 2.0;
            fixed3 g = tex2D(_GrainTex, IN.uv_GrainTex).rgb * 2.0;
            // 잔자갈 무늬는 2.4m마다 반복되므로 먼 언덕에서는 격자처럼 보인다: 가까운 곳에만 입히고 멀어질수록 흐리게
            float camDist = distance(IN.worldPos, _WorldSpaceCameraPos);
            half fade = saturate((_GrainFar - camDist) / max(_GrainFar - _GrainNear, 0.01));
            c *= lerp(fixed3(1, 1, 1), g, _GrainStrength * fade);
            c *= lerp(fixed3(1, 1, 1), IN.color.rgb * 2.0, _MacroStrength);

            // 요철: 지표 그림에서 만든 노멀(두 좌표를 같은 비율로 섞는다) + 가까운 곳의 잔자갈 노멀
            half3 n1 = UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale);
            half3 n2 = UnpackScaleNormal(tex2D(_BumpMap, uv2), _BumpScale);
            half3 n = normalize(lerp(n1, n2, mixT));
            half gb = _GrainBumpScale * saturate((_GrainBumpFar - camDist) / max(_GrainBumpFar - _GrainBumpNear, 0.01));
            if (gb > 0.001)
            {
                // 두 주기를 섞는다: 원래 좌표(2.4m) + 53도 돌리고 0.53배(약 4.5m) 좌표. 접선 공간 노멀을 돌린 만큼 되돌려 빛 방향이 맞게
                const float gc = 0.6018, gs = 0.7986;
                float2 ug = IN.uv_GrainTex;
                float2 ug2 = float2(ug.x * gc - ug.y * gs, ug.x * gs + ug.y * gc) * 0.53 + float2(0.21, 0.57);
                half3 ga = UnpackScaleNormal(tex2D(_GrainBump, ug), gb * 0.6);
                half3 gr = UnpackScaleNormal(tex2D(_GrainBump, ug2), gb * 0.6);
                gr.xy = float2(gr.x * gc + gr.y * gs, -gr.x * gs + gr.y * gc);
                n = BlendNormals(n, normalize(half3(ga.xy + gr.xy, ga.z * gr.z)));
            }

            o.Albedo = c;
            o.Normal = n;
            o.Metallic = 0;
            o.Smoothness = _Glossiness;
            o.Emission = _EmissionColor.rgb * (IN.color.a * 2.0);   // 잔돌 중 결정 싹·불씨 돌만 정점 알파로 빛난다 (땅은 발광색이 검정)
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
