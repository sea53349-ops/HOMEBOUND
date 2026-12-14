using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 홀로그램 패널 스킨 (코드로 만드는 9분할 틀). 강화 창(HbUpgradeBuild.cs)과 행성 이동 목록(TravelPanel.cs)이 함께 쓴다.
//  - 한 장짜리 틀 그림(안쪽 칸까지 그려진 그림)은 실제 줄 수·크기와 어긋나므로 목록 뒤에 깔지 않는다.
//    틀은 9분할 스프라이트라 크기가 바뀌어도 모서리 브래킷·테두리 두께가 그대로다.
//  - 카드 상태: 기본 / 선택 / 잠김 / 최대. 색은 그림 안에 넣었고, 잠김 빗금과 선택 주사선은 위에 겹치는 타일 그림이다.
//  - 그림 파일을 쓰지 않는다 (처음 한 번 텍스처를 만들어 계속 쓴다).
public static class HbHolo
{
    public enum Card { Normal, Selected, Locked, Maxed }

    // 색 (짙은 남색 우주 배경 #060c18 ~ #0d1b33 위의 시안 홀로그램)
    public static readonly Color NavyDeep = new Color32(0x06, 0x0c, 0x18, 0xff);
    public static readonly Color NavyLight = new Color32(0x0d, 0x1b, 0x33, 0xff);
    public static readonly Color Cyan = new Color(0.36f, 0.90f, 1f, 1f);
    public static readonly Color Gold = new Color(1f, 0.80f, 0.38f, 1f);

    // 글자 색 (리치 텍스트용)
    public const string TxtMain = "#e6f3ff";
    public const string TxtSub = "#9fb4c8";
    public const string TxtDim = "#6b7480";
    public const string TxtLockNote = "#b39a6a";
    public const string TxtGold = "#ffd76a";
    public const string TxtGood = "#8ff0c8";
    public const string TxtBad = "#ff8a70";

    static Sprite panel, slot, hex, hatch, scan, gradient;
    static readonly Dictionary<Card, Sprite> cards = new Dictionary<Card, Sprite>();

    // ── 공개: 스프라이트 ───────────────────────────────────────────

    // 큰 패널 틀: 모퉁이를 깎은 짙은 남색 판, 시안 테두리, 밝은 모서리 브래킷, 브래킷 옆 회로 점
    public static Sprite Panel()
    {
        if (panel == null)
            panel = Make(128, 14, new Color(0.035f, 0.07f, 0.13f, 0.93f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f), 1.6f,
                         new Color(Cyan.r, Cyan.g, Cyan.b, 0.10f), 10f, Cyan, 26, 3.2f, default, true, 52);
        return panel;
    }

    // 목록 줄 카드 (상태별)
    public static Sprite CardSprite(Card c)
    {
        if (cards.TryGetValue(c, out var s) && s != null) return s;
        switch (c)
        {
            case Card.Selected:   // 강한 시안 테두리, 안쪽 시안 빛, 모서리 브래킷
                s = Make(64, 8, new Color(0.05f, 0.16f, 0.24f, 0.97f), Cyan, 2.4f,
                         new Color(Cyan.r, Cyan.g, Cyan.b, 0.34f), 12f, new Color(0.85f, 1f, 1f, 1f), 14, 3.4f, default, false, 30);
                break;
            case Card.Locked:     // 가라앉은 남보라, 흐린 호박색 선
                s = Make(64, 8, new Color(0.045f, 0.05f, 0.10f, 0.92f), new Color(0.55f, 0.45f, 0.25f, 0.35f), 1.2f,
                         default, 0f, new Color(0.62f, 0.50f, 0.28f, 0.55f), 10, 2f, default, false, 30);
                break;
            case Card.Maxed:      // 금색 바깥 테두리 + 시안 안쪽 선, 굵은 금 브래킷
                s = Make(64, 8, new Color(0.08f, 0.085f, 0.07f, 0.96f), new Color(Gold.r, Gold.g, Gold.b, 0.85f), 1.8f,
                         new Color(Gold.r, Gold.g, Gold.b, 0.12f), 9f, Gold, 14, 3.6f,
                         new Color(Cyan.r, Cyan.g, Cyan.b, 0.45f), false, 30);
                break;
            default:              // 반투명 남색, 흐린 시안 테두리
                s = Make(64, 8, new Color(0.05f, 0.10f, 0.17f, 0.90f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.30f), 1.2f,
                         new Color(Cyan.r, Cyan.g, Cyan.b, 0.05f), 8f, new Color(Cyan.r, Cyan.g, Cyan.b, 0.55f), 10, 2f, default, false, 30);
                break;
        }
        cards[c] = s;
        return s;
    }

    // 경고 패널 (재해 띠): 짙은 적갈색 판, 붉은 주황 테두리, 호박색 브래킷
    static Sprite warn;
    public static Sprite Warn()
    {
        if (warn == null)
            warn = Make(64, 8, new Color(0.16f, 0.035f, 0.025f, 0.90f), new Color(1f, 0.45f, 0.30f, 0.80f), 1.8f,
                        new Color(1f, 0.35f, 0.2f, 0.16f), 10f, new Color(1f, 0.78f, 0.38f, 1f), 14, 3.4f, default, false, 30);
        return warn;
    }

    // 예전 UI 판(Image)에 홀로그램 틀을 입힌다: 틀 + 안쪽 그라데이션 + 육각 격자.
    // 레이아웃 그룹이 붙은 판이어도 장식 자식은 배치에서 빠진다(ignoreLayout). 장식은 맨 뒤(첫 자식)에 둔다.
    // borderScale: 1보다 크면 테두리를 그만큼 얇게 그린다 (작은 판에서 모서리가 눌리지 않게)
    public static void Skin(Image img, float borderScale = 1f)
    {
        if (img == null) return;
        Sliced(img, Panel());
        img.pixelsPerUnitMultiplier = borderScale;
        if (img.transform.Find("HoloShade") != null) return;
        var g = Child(img.transform, "HoloShade");
        g.sprite = Gradient();
        g.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Inset(g.rectTransform, 10f / borderScale);
        g.transform.SetAsFirstSibling();
        var h = Child(img.transform, "HoloHex");
        Tiled(h, Hex(), new Color(Cyan.r, Cyan.g, Cyan.b, 0.045f));
        h.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Inset(h.rectTransform, 12f / borderScale);
        h.transform.SetSiblingIndex(1);
    }

    // 썸네일 칸: 짙은 바탕, 깎은 모퉁이, 밝은 브래킷
    public static Sprite Slot()
    {
        if (slot == null)
            slot = Make(48, 7, new Color(0.02f, 0.04f, 0.08f, 0.95f), new Color(Cyan.r, Cyan.g, Cyan.b, 0.45f), 1.2f,
                        new Color(Cyan.r, Cyan.g, Cyan.b, 0.10f), 6f, new Color(0.7f, 0.97f, 1f, 1f), 9, 2.4f, default, false, 20);
        return slot;
    }

    // 육각 격자 (바둑판처럼 이어 붙이는 타일). Image.Type.Tiled 로, 아주 옅게 쓴다
    public static Sprite Hex()
    {
        if (hex != null) return hex;
        const int W = 26, H = 45;                 // 뾰족한 위쪽 육각형, 가로 간격 26, 두 줄이 45px 마다 반복
        float s = W / Mathf.Sqrt(3f);             // 변 길이
        float apo = W * 0.5f;                     // 중심에서 변까지
        float rowH = 1.5f * s;
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            float best = 1e9f;
            for (int j = -1; j <= 3; j++)
            for (int i = -1; i <= 2; i++)
            {
                float cx = i * W + ((j & 1) != 0 ? W * 0.5f : 0f);
                float cy = j * rowH;
                float dx = Mathf.Abs(x + 0.5f - cx), dy = Mathf.Abs(y + 0.5f - cy);
                float d = Mathf.Max(dx, dx * 0.5f + dy * 0.8660254f);
                if (d < best) best = d;
            }
            float a = Mathf.Clamp01(1.3f - Mathf.Abs(apo - best));
            px[y * W + x] = new Color(1f, 1f, 1f, a);
        }
        hex = Tile(px, W, H);
        return hex;
    }

    // 잠김 빗금 (대각선 줄무늬 타일)
    public static Sprite Hatch()
    {
        if (hatch != null) return hatch;
        const int N = 16;
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float t = ((x + y) % N) / (float)N;   // 0..1
            float a = t < 0.22f ? 1f : 0f;
            px[y * N + x] = new Color(1f, 1f, 1f, a);
        }
        hatch = Tile(px, N, N);
        return hatch;
    }

    // 선택 주사선 (가로줄 타일). HbHoloPulse 로 밝기를 천천히 오르내린다
    public static Sprite Scan()
    {
        if (scan != null) return scan;
        const int N = 4;
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
            px[y * N + x] = new Color(1f, 1f, 1f, y == 0 ? 1f : y == 1 ? 0.35f : 0f);
        scan = Tile(px, N, N);
        return scan;
    }

    // 위가 밝고 아래가 짙은 남색 그라데이션 (패널 안쪽에 겹친다)
    public static Sprite Gradient()
    {
        if (gradient != null) return gradient;
        const int H = 64;
        var px = new Color[H];
        for (int y = 0; y < H; y++)
        {
            float t = y / (float)(H - 1);                       // 0 아래 → 1 위
            var c = Color.Lerp(NavyDeep, NavyLight, t);
            px[y] = new Color(c.r, c.g, c.b, 0.55f);
        }
        var tex = new Texture2D(1, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.SetPixels(px);
        tex.Apply(false, true);
        gradient = Sprite.Create(tex, new Rect(0, 0, 1, H), new Vector2(0.5f, 0.5f), 100f);
        return gradient;
    }

    // ── 공개: 조립 도우미 ─────────────────────────────────────────

    // 패널 하나: 틀 + 안쪽 그라데이션 + 육각 격자. 반환값은 틀 Image (자식을 붙일 곳)
    public static Image BuildPanel(Transform parent, string name, bool raycast = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        Sliced(img, Panel());
        img.raycastTarget = raycast;

        var g = Child(go.transform, "Shade");
        g.sprite = Gradient();
        g.type = Image.Type.Simple;
        Inset(g.rectTransform, 10f);

        var h = Child(go.transform, "Hex");
        Tiled(h, Hex(), new Color(Cyan.r, Cyan.g, Cyan.b, 0.045f));
        Inset(h.rectTransform, 12f);
        return img;
    }

    // 카드 위에 겹치는 빗금·주사선 (상태에 따라 켜고 끈다)
    public static Image Overlay(Transform card, string name, Sprite tile, Color color, float inset = 3f)
    {
        var img = Child(card, name);
        Tiled(img, tile, color);
        Inset(img.rectTransform, inset);
        return img;
    }

    public static void Sliced(Image img, Sprite sp)
    {
        img.sprite = sp;
        img.type = Image.Type.Sliced;
        img.fillCenter = true;
        img.pixelsPerUnitMultiplier = 1f;
        img.color = Color.white;
    }

    public static void Tiled(Image img, Sprite sp, Color color)
    {
        img.sprite = sp;
        img.type = Image.Type.Tiled;
        img.pixelsPerUnitMultiplier = 1f;
        img.color = color;
        img.raycastTarget = false;
    }

    public static Image Child(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.raycastTarget = false;
        return img;
    }

    public static void Inset(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
    }

    // 가는 강조선 (머리글 아래 등)
    public static Image Line(Transform parent, string name, float alpha = 0.35f)
    {
        var img = Child(parent, name);
        img.color = new Color(Cyan.r, Cyan.g, Cyan.b, alpha);
        return img;
    }

    // ── 텍스처 생성 ───────────────────────────────────────────────

    // size: 정사각 텍스처 한 변, cut: 모퉁이 깎는 길이, fill: 안쪽 색, edge/edgeW: 테두리,
    // glow/glowW: 테두리에서 안쪽으로 번지는 빛, bracket/bracketLen/bracketW: 모서리 브래킷,
    // trim: 테두리 안쪽 두 번째 선(없으면 default), ticks: 브래킷 옆 회로 점, border: 9분할 테두리 폭
    static Sprite Make(int size, float cut, Color fill, Color edge, float edgeW, Color glow, float glowW,
                       Color bracket, int bracketLen, float bracketW, Color trim, bool ticks, int border)
    {
        var px = new Color[size * size];
        float reach = cut + bracketLen;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float fx = x + 0.5f, fy = y + 0.5f;
            float d = Inside(fx, fy, size, cut);
            if (d <= -1f) { px[y * size + x] = new Color(0, 0, 0, 0); continue; }

            Color c = fill;
            if (glowW > 0f && glow.a > 0f)
            {
                float t = 1f - Mathf.Clamp01(d / glowW);
                c = Over(c, glow, t * t);
            }
            if (trim.a > 0f)
            {
                float td = Mathf.Abs(d - (edgeW + 3.5f));
                c = Over(c, trim, Mathf.Clamp01(1.1f - td));
            }
            if (ticks)
            {
                // 위·아래 가장자리를 따라 브래킷 바로 옆에 작은 점 두 개 (회로 장식)
                float along = Mathf.Min(fx, size - fx);
                bool nearTopBottom = Mathf.Min(fy, size - fy) < Mathf.Min(fx, size - fx);
                float band = Mathf.Abs(d - (edgeW + 5f));
                if (nearTopBottom && band < 1.4f)
                {
                    float p = along - (reach + 6f);
                    if ((p > 0f && p < 3f) || (p > 7f && p < 10f)) c = Over(c, bracket, 0.8f);
                }
            }
            // 테두리
            c = Over(c, edge, Mathf.Clamp01(edgeW - d + 0.5f));
            // 모서리 브래킷: 모퉁이에서 reach 안쪽의 테두리를 굵고 밝게
            bool corner = (Mathf.Min(fx, size - fx) < reach) && (Mathf.Min(fy, size - fy) < reach);
            if (corner) c = Over(c, bracket, Mathf.Clamp01(bracketW - d + 0.5f));

            // 바깥 가장자리 안티에일리어싱
            c.a *= Mathf.Clamp01(d + 1f);
            px[y * size + x] = c;
        }
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        tex.SetPixels(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(border, border, border, border));
    }

    // 모퉁이를 깎은 사각형 안쪽까지의 거리 (안이면 양수)
    static float Inside(float x, float y, int size, float cut)
    {
        float box = Mathf.Min(Mathf.Min(x, size - x), Mathf.Min(y, size - y));
        const float r = 0.70710678f;
        float c1 = (x + y - cut) * r;
        float c2 = ((size - x) + y - cut) * r;
        float c3 = (x + (size - y) - cut) * r;
        float c4 = ((size - x) + (size - y) - cut) * r;
        return Mathf.Min(box, Mathf.Min(Mathf.Min(c1, c2), Mathf.Min(c3, c4)));
    }

    // 덮어 그리기 (src 를 a 만큼 dst 위에)
    static Color Over(Color dst, Color src, float a)
    {
        float sa = Mathf.Clamp01(src.a * a);
        if (sa <= 0f) return dst;
        float oa = sa + dst.a * (1f - sa);
        if (oa <= 0f) return new Color(0, 0, 0, 0);
        float k = dst.a * (1f - sa);
        return new Color((src.r * sa + dst.r * k) / oa, (src.g * sa + dst.g * k) / oa, (src.b * sa + dst.b * k) / oa, oa);
    }

    static Sprite Tile(Color[] px, int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        tex.SetPixels(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }
}
