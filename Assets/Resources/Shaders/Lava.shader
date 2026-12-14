// HOMEBOUND 용암 셰이더 (LavaFx3D.cs): 분출 기둥, 튀는 용암 덩어리, 메시 파티클 방울.
//  - 검은 껍질은 햇빛·주변광을 받고, 노이즈 균열 사이로 용암이 스스로 빛난다
//  - 식는 정도 = _Heat × 정점 알파 (파티클은 수명에 따라 알파를 내려 식힌다). 1 = 전체가 흰 주황, 0 = 검은 껍질
//  - _Flow: 노이즈가 흐르는 방향 (기둥은 위로 솟아 보이게 y를 음수로)
//  - 안개는 키워드 없이 직접 계산한다 (_FogMul 0 = 안개 없음: 수백 m 밖 화산용). 행성 안개는 ExponentialSquared
//  - 키워드·변형이 없어 빌드에서 빠질 변형이 없다. Resources에 있어 빌드에 항상 들어간다
Shader "Homebound/Lava"
{
    Properties
    {
        _CoreColor ("Core (hottest)", Color) = (1, 0.92, 0.55, 1)
        _HotColor ("Hot", Color) = (1, 0.42, 0.07, 1)
        _CrustColor ("Crust", Color) = (0.07, 0.05, 0.045, 1)
        _Heat ("Heat", Range(0, 1)) = 1
        _Glow ("Glow", Range(0, 6)) = 2
        _NoiseScale ("Noise Scale", Float) = 3
        _Flow ("Flow", Vector) = (0, -1.5, 0, 0)
        _FogMul ("Fog Amount", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Cull Off
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            fixed4 _CoreColor, _HotColor, _CrustColor;
            float _Heat, _Glow, _NoiseScale, _FogMul;
            float4 _Flow;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 np : TEXCOORD0;     // 노이즈 좌표 (물체 공간)
                float3 wn : TEXCOORD1;     // 월드 법선
                float2 misc : TEXCOORD2;   // x = 가장자리(림), y = 안개 남김 비율
                fixed4 color : COLOR;
            };

            float hash3 (float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }
            float noise3 (float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                float a = lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y);
                float b = lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y);
                return lerp(a, b, f.z);
            }
            float fbm (float3 p) { return noise3(p) * 0.6 + noise3(p * 2.13 + 7.1) * 0.3 + noise3(p * 4.37 + 3.3) * 0.1; }

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.np = v.vertex.xyz * _NoiseScale;
                o.wn = UnityObjectToWorldNormal(v.normal);
                float3 vd = normalize(ObjSpaceViewDir(v.vertex));
                o.misc.x = 1.0 - abs(dot(vd, normalize(v.normal + 1e-5)));
                float d = length(UnityObjectToViewPos(v.vertex));
                float f = unity_FogParams.x * d;
                o.misc.y = lerp(1.0, saturate(exp2(-f * f)), _FogMul);
                o.color = v.color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float n = fbm(i.np + _Flow.xyz * _Time.y);
                float h = saturate(_Heat * i.color.a);
                // 식을수록 빛나는 틈이 좁아진다
                float thr = lerp(1.05, -0.15, h);
                float hot = smoothstep(thr, thr + 0.18, n);
                float core = smoothstep(thr + 0.2, thr + 0.55, n) * h;
                float3 glow = lerp(_HotColor.rgb, _CoreColor.rgb, core) * hot * _Glow * (0.35 + 0.65 * h);
                glow += _HotColor.rgb * (i.misc.x * i.misc.x) * h * 0.6 * _Glow;   // 가장자리 빛 테
                float3 wn = normalize(i.wn);
                float ndl = saturate(dot(wn, normalize(_WorldSpaceLightPos0.xyz + 1e-5)));
                float3 lit = _LightColor0.rgb * ndl + ShadeSH9(float4(wn, 1));
                float3 crust = _CrustColor.rgb * i.color.rgb * lit;
                float3 col = crust * (1.0 - hot) + glow;
                col = lerp(unity_FogColor.rgb, col, i.misc.y);
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
    FallBack "Legacy Shaders/Diffuse"
}
