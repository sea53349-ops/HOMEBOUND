// HOMEBOUND 절차적 스카이박스: 그림 대신 시선 방향으로 계산해 해상도와 상관없이 선명하다.
//  - 하늘 그라데이션 (천정 / 지평선 / 지평선 아래)
//  - 별 3겹 (3D 격자 해시: 셀마다 별 하나, 크기·밝기·색이 다르고 천천히 반짝인다)
//  - 성운 (3D fBm 노이즈 두 색) + 은하수 띠 (큰 원을 따라 진하게)
//  - 큰 행성 하나 (해 방향으로 음영, 표면 무늬, 가장자리 대기 빛) + 작은 위성
//  - 해 빛무리
//  - 지평선 연무: 안개색과 같아서 땅 끝이 하늘로 녹아든다
Shader "Homebound/ProceduralSky"
{
    Properties
    {
        _ZenithColor ("Zenith", Color) = (0.01, 0.015, 0.04, 1)
        _HorizonColor ("Horizon", Color) = (0.12, 0.14, 0.22, 1)
        _GroundColor ("Below Horizon", Color) = (0.03, 0.03, 0.05, 1)
        _HorizonHeight ("Horizon Haze Height", Range(0.02, 0.6)) = 0.22
        _StarDensity ("Star Density", Range(0, 2)) = 1
        _StarBrightness ("Star Brightness", Range(0, 4)) = 1.4
        _NebulaColorA ("Nebula A", Color) = (0.25, 0.1, 0.45, 1)
        _NebulaColorB ("Nebula B", Color) = (0.05, 0.3, 0.5, 1)
        _NebulaStrength ("Nebula Strength", Range(0, 2)) = 0.6
        _NebulaScale ("Nebula Scale", Range(0.5, 6)) = 2.2
        _BandAxis ("Milky Band Axis", Vector) = (0.3, 0.9, 0.2, 0)
        _BandStrength ("Milky Band Strength", Range(0, 2)) = 0.7
        _SunDir ("Sun Direction", Vector) = (0.4, 0.25, 0.85, 0)
        _SunColor ("Sun Color", Color) = (1, 0.85, 0.65, 1)
        _SunSize ("Sun Glow Size", Range(0, 1)) = 0.25
        _PlanetDir ("Planet Direction", Vector) = (-0.6, 0.35, 0.7, 0)
        _PlanetRadius ("Planet Angular Radius", Range(0, 0.6)) = 0.18
        _PlanetColorA ("Planet Color A", Color) = (0.35, 0.45, 0.6, 1)
        _PlanetColorB ("Planet Color B", Color) = (0.15, 0.2, 0.3, 1)
        _PlanetRim ("Planet Rim Color", Color) = (0.5, 0.8, 1, 1)
        _MoonDir ("Moon Direction", Vector) = (-0.3, 0.55, 0.78, 0)
        _MoonRadius ("Moon Angular Radius", Range(0, 0.2)) = 0.04
        _Seed ("Seed", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ SKY_SPACE
            #include "UnityCG.cginc"

            float4 _ZenithColor, _HorizonColor, _GroundColor;
            float _HorizonHeight, _StarDensity, _StarBrightness;
            float4 _NebulaColorA, _NebulaColorB;
            float _NebulaStrength, _NebulaScale, _BandStrength;
            float4 _BandAxis, _SunDir, _SunColor, _PlanetDir, _PlanetColorA, _PlanetColorB, _PlanetRim, _MoonDir;
            float _SunSize, _PlanetRadius, _MoonRadius, _Seed;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            // ---- 해시·노이즈 ----
            float3 hash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973) + _Seed * 0.137);
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }
            float hash13(float3 p)
            {
                p = frac(p * 0.1031 + _Seed * 0.071);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }
            float noise3(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = hash13(i), n100 = hash13(i + float3(1,0,0)), n010 = hash13(i + float3(0,1,0)), n110 = hash13(i + float3(1,1,0));
                float n001 = hash13(i + float3(0,0,1)), n101 = hash13(i + float3(1,0,1)), n011 = hash13(i + float3(0,1,1)), n111 = hash13(i + float3(1,1,1));
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                            lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }
            float fbm(float3 p)
            {
                float v = 0.0, a = 0.5;
                for (int k = 0; k < 5; k++) { v += a * noise3(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return v;
            }

            // 별 한 겹: 방향을 scale 격자로 나눠 셀마다 별 하나 (확률 density)
            float3 starLayer(float3 d, float scale, float density, float sizeMul)
            {
                float3 p = d * scale;
                float3 cell = floor(p);
                float3 col = 0;
                // 이웃 셀까지 봐서 경계에서 별이 잘리지 않게
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    float3 c = cell + float3(x, y, z);
                    float3 h = hash33(c);
                    if (h.x > density) continue;
                    float3 sp = c + 0.15 + 0.7 * hash33(c + 7.7);
                    // 별 위치를 구면으로 투영해 거리 계산 (scale 공간)
                    float3 sd = normalize(sp) * scale;
                    float dist = length(p - sd);
                    float size = (0.03 + 0.09 * h.y * h.y) * sizeMul;
                    float core = smoothstep(size, 0.0, dist);
                    float glow = 0.12 * smoothstep(size * 4.0, 0.0, dist);
                    float tw = 0.75 + 0.25 * sin(_Time.y * (1.0 + 3.0 * h.z) + h.y * 40.0);
                    // 별색: 푸른빛 ~ 흰빛 ~ 노란빛
                    float3 sc = lerp(float3(0.7, 0.82, 1.0), float3(1.0, 0.9, 0.75), h.z);
                    col += sc * (core + glow) * tw * (0.5 + h.y);
                }
                return col;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = d.y;

                // 하늘 그라데이션
                float t = saturate(up / max(0.001, _HorizonHeight));
                float3 sky = lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(t, 0.6));
                if (up < 0) sky = lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-up * 6.0));

                // 지평선 가까이일수록 별·성운이 연무에 가려진다
                #ifdef SKY_SPACE
                float clearSky = 1.0;
                sky = _HorizonColor.rgb;
                #else
                float clearSky = smoothstep(-0.02, _HorizonHeight * 0.9, up);
                #endif

                // 성운 + 은하수 띠
                float3 band = normalize(_BandAxis.xyz);
                float bandMask = exp(-pow(dot(d, band) * 3.2, 2.0));
                float n1 = fbm(d * _NebulaScale + 3.1);
                float n2 = fbm(d * _NebulaScale * 2.1 + 11.7);
                float neb = smoothstep(0.42, 0.85, n1) * (0.55 + 0.45 * n2);
                float3 nebCol = lerp(_NebulaColorA.rgb, _NebulaColorB.rgb, smoothstep(0.3, 0.7, n2));
                float bandDust = bandMask * smoothstep(0.35, 0.75, fbm(d * 7.0 + 5.0));
                sky += nebCol * neb * _NebulaStrength * clearSky;
                sky += lerp(nebCol, float3(0.8, 0.82, 0.95), 0.5) * bandDust * 0.25 * _BandStrength * clearSky;

                // 별 3겹 (은하수 띠에는 작은 별이 더 많다)
                float3 stars = 0;
                stars += starLayer(d, 60.0, 0.10 * _StarDensity, 1.0);
                stars += starLayer(d, 140.0, (0.10 + 0.25 * bandMask * _BandStrength) * _StarDensity, 0.8) * 0.7;
                stars += starLayer(d, 26.0, 0.05 * _StarDensity, 1.3) * 1.2;
                sky += stars * _StarBrightness * clearSky;

                // 해 빛무리
                float3 sunD = normalize(_SunDir.xyz);
                float sd = saturate(dot(d, sunD));
                sky += _SunColor.rgb * (pow(sd, 900.0) * 6.0 + pow(sd, 40.0) * _SunSize + pow(sd, 6.0) * _SunSize * 0.25);

                // 큰 행성: 각반경 _PlanetRadius 안이면 원판
                float3 pD = normalize(_PlanetDir.xyz);
                float cosA = dot(d, pD);
                float ang = acos(clamp(cosA, -1.0, 1.0));
                if (_PlanetRadius > 0.001)
                {
                    float r = ang / _PlanetRadius;            // 0 = 중심, 1 = 가장자리
                    // 행성 표면의 법선: 원판 위 위치로 구를 복원
                    float3 right = normalize(cross(pD, float3(0, 1, 0.001)));
                    float3 upv = cross(right, pD);
                    float2 uv = float2(dot(d - pD * cosA, right), dot(d - pD * cosA, upv)) / max(0.0001, sin(_PlanetRadius));
                    float zz = sqrt(saturate(1.0 - dot(uv, uv)));
                    float3 nrm = normalize(right * uv.x + upv * uv.y - pD * zz);
                    float lit = saturate(dot(nrm, sunD)) * 0.95 + 0.05;
                    float surf = fbm(float3(uv * 3.0, 1.7) + _Seed);
                    float bands = 0.5 + 0.5 * sin(uv.y * 9.0 + surf * 4.0);
                    float3 pc = lerp(_PlanetColorB.rgb, _PlanetColorA.rgb, saturate(surf * 0.8 + bands * 0.4));
                    float3 planet = pc * lit;
                    float rim = pow(saturate(r), 6.0) * (0.35 + lit);
                    planet += _PlanetRim.rgb * rim * 0.8;
                    float edge = smoothstep(1.0, 0.985, r);
                    #ifdef SKY_SPACE
                    float vis = edge;
                    #else
                    float vis = edge * smoothstep(-0.05, 0.05, up + _PlanetRadius);
                    #endif   // 지평선 아래로 지면 가려진다
                    sky = lerp(sky, planet, vis);
                    // 대기 빛무리 (원판 바깥 살짝)
                    float halo = smoothstep(1.25, 1.0, r) * (1.0 - edge);
                    sky += _PlanetRim.rgb * halo * 0.35 * clearSky;
                }

                // 작은 위성
                if (_MoonRadius > 0.001)
                {
                    float3 mD = normalize(_MoonDir.xyz);
                    float mang = acos(clamp(dot(d, mD), -1.0, 1.0));
                    float mr = mang / _MoonRadius;
                    float medge = smoothstep(1.0, 0.95, mr);
                    float mlit = 0.25 + 0.75 * saturate(dot(normalize(d - mD), sunD) * 0.5 + 0.5);
                    float3 moon = float3(0.75, 0.75, 0.78) * mlit * (0.8 + 0.2 * fbm(d * 80.0));
                    sky = lerp(sky, moon, medge * clearSky);
                }

                return float4(sky, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
