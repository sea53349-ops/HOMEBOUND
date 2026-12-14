using System;

// 지면 잔자갈 무늬 (EnvDetail.cs의 지면 셰이더 _GrainTex).
// 모래 바탕(고운 알갱이 + 완만한 얼룩) 위에 크기가 다른 돌 알갱이를 드문드문 흩고, 돌마다 밝기를 조금씩 다르게 하고
// 볼록한 음영과 발밑의 옅은 그림자를 준다. 가장자리가 반대편과 이어지게 만들어 반복해 깔아도 이음매가 없다.
// 평균 밝기를 0.5로 맞춰 셰이더에서 2배로 곱하면 원래 땅 색이 그대로 유지된다.
// UnityEngine을 쓰지 않아서 에디터 밖에서도 미리 볼 수 있다.
public static class GroundGrain
{
    // n x n 회색 값 (0~255). contrast: 0.5 기준 표준편차
    public static byte[] Make(int n, int seed, float contrast)
    {
        var v = new float[n * n];
        SoftNoise(v, n, 6, seed + 3, 0.10f);    // 흙 바탕의 완만한 얼룩
        SoftNoise(v, n, 24, seed + 5, 0.05f);
        var r = new Random(seed + 101);
        for (int i = 0; i < v.Length; i++) v[i] += (float)(r.NextDouble() - 0.5) * 0.10f;   // 고운 모래알
        Pebbles(v, n, 30, seed + 11, 0.55f, 0.22f, 0.42f);   // 잔돌 (2.4m 반복이면 약 3~7cm)
        Pebbles(v, n, 11, seed + 23, 0.30f, 0.18f, 0.36f);   // 굵은 돌 (약 8~16cm)

        double mean = 0; foreach (var x in v) mean += x; mean /= v.Length;
        double var2 = 0; foreach (var x in v) var2 += (x - mean) * (x - mean);
        double sd = Math.Sqrt(var2 / v.Length);
        var o = new byte[n * n];
        for (int i = 0; i < v.Length; i++)
        {
            double t = 0.5 + (v[i] - mean) / Math.Max(1e-6, sd) * contrast;
            o[i] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(t * 255)));
        }
        return o;
    }

    // 이음매 없는 완만한 노이즈: cells x cells 격자의 난수를 부드럽게 보간한다
    static void SoftNoise(float[] v, int n, int cells, int seed, float amp)
    {
        var r = new Random(seed);
        var g = new float[cells * cells];
        for (int i = 0; i < g.Length; i++) g[i] = (float)r.NextDouble() - 0.5f;
        float cs = n / (float)cells;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float px = x / cs, py = y / cs;
                int x0 = (int)px, y0 = (int)py;
                float tx = px - x0, ty = py - y0;
                tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
                int x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
                x0 %= cells; y0 %= cells;
                float a = g[y0 * cells + x0] + (g[y0 * cells + x1] - g[y0 * cells + x0]) * tx;
                float b = g[y1 * cells + x0] + (g[y1 * cells + x1] - g[y1 * cells + x0]) * tx;
                v[y * n + x] += (a + (b - a) * ty) * amp * 2f;
            }
    }

    // 셀마다 fill 확률로 돌 하나. 반지름은 셀 크기의 rMin~rMax. 왼쪽 위에서 빛이 오는 볼록한 음영 + 바깥쪽 옅은 그림자
    static void Pebbles(float[] v, int n, int cells, int seed, float fill, float rMin, float rMax)
    {
        var r = new Random(seed);
        int cc = cells * cells;
        var fx = new float[cc]; var fy = new float[cc]; var rad = new float[cc]; var shade = new float[cc]; var has = new bool[cc];
        var ph1 = new float[cc]; var ph2 = new float[cc];
        for (int i = 0; i < cc; i++)
        {
            fx[i] = (float)r.NextDouble();
            fy[i] = (float)r.NextDouble();
            rad[i] = rMin + (rMax - rMin) * (float)r.NextDouble();
            shade[i] = (float)r.NextDouble() - 0.5f;
            has[i] = r.NextDouble() < fill;
            ph1[i] = (float)(r.NextDouble() * Math.PI * 2);
            ph2[i] = (float)(r.NextDouble() * Math.PI * 2);
        }
        float cs = n / (float)cells;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float px = x / cs, py = y / cs;
                int cx = (int)Math.Floor(px), cy = (int)Math.Floor(py);
                float best = -1f, val = 0f, shadow = 0f;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int gx = cx + dx, gy = cy + dy;
                        int k = (((gy % cells) + cells) % cells) * cells + (((gx % cells) + cells) % cells);   // 가장자리는 반대편 셀
                        if (!has[k]) continue;
                        float qx = px - (gx + fx[k]), qy = py - (gy + fy[k]);
                        // 둥근 원이 아니라 울퉁불퉁한 돌 모양: 각도에 따라 반지름을 흔든다
                        float ang = (float)Math.Atan2(qy, qx);
                        float wob = 1f + 0.12f * (float)Math.Sin(2f * ang + ph1[k]) + 0.08f * (float)Math.Sin(3f * ang + ph2[k]) + 0.05f * (float)Math.Sin(5f * ang + ph1[k] * 1.7f);
                        float d = (float)Math.Sqrt(qx * qx + qy * qy) / (rad[k] * wob);
                        if (d < 1f)
                        {
                            float dome = (float)Math.Sqrt(1f - d * d);
                            if (dome > best)
                            {
                                best = dome;
                                float light = (-qx * 0.6f - qy * 0.8f) / rad[k];   // -1..1, 빛을 받는 쪽이 밝다
                                val = 0.22f * shade[k] + 0.16f * dome + 0.10f * light * dome;
                            }
                        }
                        else if (d < 1.4f)
                        {
                            float t = (d - 1f) / 0.4f;
                            shadow = Math.Min(shadow, -0.10f * (1f - t) * (1f - t));
                        }
                    }
                v[y * n + x] += best >= 0f ? val : shadow;
            }
        }
    }
}
