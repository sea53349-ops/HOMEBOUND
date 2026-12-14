// HOMEBOUND 오로라 (PlanetFx.cs, 얼음 행성): 하늘에 걸린 빛의 커튼.
//  - 메시: 플레이어를 둘러싼 큰 호 모양 띠. uv.x = 띠를 따라, uv.y = 아래(0) → 위(1)
//  - 정점 셰이더가 띠를 안팎으로 천천히 물결치게 하고(커튼이 바람에 흔들리듯), 위로 갈수록 더 크게 흔든다
//  - 조각 셰이더: 세로 빛줄기(가는 노이즈) × 큰 밝기 덩어리(굵은 노이즈)가 띠를 따라 흘러간다.
//    아래쪽 가장자리가 가장 밝고 날카롭고, 위로 갈수록 색이 바뀌며 흐려진다
//  - 더하기 섞기, 안개 없음 (수백 m 밖이라 안개를 받으면 사라진다)
Shader "Homebound/Aurora"
{
    Properties
    {
        _ColorA ("Lower Color", Color) = (0.2, 1, 0.55, 1)
        _ColorB ("Upper Color", Color) = (0.45, 0.3, 1, 1)
        _Intensity ("Intensity", Range(0, 3)) = 1
        _Speed ("Speed", Range(0, 3)) = 1
        _Wave ("Wave Amplitude (m)", Float) = 30
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _ColorA, _ColorB;
            float _Intensity, _Speed, _Wave, _Seed;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            float hash (float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise (float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }

            v2f vert (appdata v)
            {
                v2f o;
                float t = _Time.y * _Speed + _Seed;
                float x = v.uv.x;
                // 커튼 물결: 긴 파도 + 짧은 파도. 위쪽일수록 크게 흔든다
                float w = sin(x * 9.0 + t * 0.35) * 0.6 + sin(x * 23.0 - t * 0.6 + 1.7) * 0.3 + sin(x * 3.0 + t * 0.12) * 0.8;
                float3 p = v.vertex.xyz + v.normal * (w * _Wave * (0.35 + v.uv.y));
                o.pos = UnityObjectToClipPos(float4(p, 1));
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y * _Speed + _Seed;
                float x = i.uv.x, y = i.uv.y;
                // 세로 빛줄기: 띠를 따라 촘촘한 노이즈 (아래로 갈수록 가늘게 보이도록 y로 살짝 비튼다)
                float rays = noise(float2(x * 70.0 + t * 0.5 + y * 2.0, t * 0.15)) * 0.6
                           + noise(float2(x * 190.0 - t * 0.9, 7.0 + t * 0.05)) * 0.4;
                rays = pow(rays, 1.6);
                // 큰 밝기 덩어리가 띠를 따라 흘러간다
                float body = noise(float2(x * 5.0 + t * 0.07, t * 0.05 + _Seed));
                body = smoothstep(0.2, 0.85, body);
                // 아래 가장자리가 물결친다 (띠마다 다르게)
                float edge = 0.05 + 0.08 * noise(float2(x * 14.0 + t * 0.2, 3.0 + _Seed));
                float bottom = smoothstep(edge - 0.04, edge + 0.03, y);
                float top = pow(saturate(1.0 - y), 1.8);
                float ends = smoothstep(0.0, 0.15, x) * smoothstep(1.0, 0.85, x);
                float a = bottom * top * ends * (0.25 + 0.95 * rays) * (0.15 + 1.0 * body);
                float3 col = lerp(_ColorA.rgb, _ColorB.rgb, smoothstep(0.3, 0.95, y));
                col += _ColorA.rgb * exp(-(y - edge) * 18.0) * bottom * 0.8;   // 밝은 아래 가장자리
                return fixed4(col * a * _Intensity, 1);
            }
            ENDCG
        }
    }
}
