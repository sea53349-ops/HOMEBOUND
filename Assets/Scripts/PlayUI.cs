using UnityEngine;
using UnityEngine.UI;

// 플레이 화면 UI 다듬기
//  - 화물: 인벤토리(I 키) 창의 화물 줄 뒤에 채움 게이지 (가득 차면 주황)
//  - 키캡 그림, 연료 줄 글자(새 UI에서는 꺼 둔다)
//  - 예전 강화 창(칸·레벨 게이지·펼친 설명)은 2026-12-15에 뺐다. 원문: Backup_Code/옛UI_2026-12-15/
public partial class GameManager
{
    static readonly Color CargoFillNormal = new Color(0.25f, 0.72f, 0.95f, 0.55f);
    static readonly Color CargoFillFull = new Color(1f, 0.6f, 0.3f, 0.6f);
    static readonly Color HudLabelColor = new Color(0.62f, 0.91f, 1f);   // 왼쪽 위 줄 이름(화물·창고·연료) 색

    // 강화 창 치수 (1920x1080 기준). 글자 칸 높이는 글자 크기의 1.6배 이상으로 둔다 (본문 폰트는 줄 높이가 커서 낮으면 글자가 통째로 안 보인다)
    Image cargoFillImg;
    RectTransform cargoFillRt;

    // ---------- 화물 게이지 ----------

    void BuildCargoBar(Transform H, float x, float w, float yPos = -110f, float anchorY = 1f)
    {
        var bgGo = new GameObject("CargoBar", typeof(RectTransform), typeof(Image));
        bgGo.transform.SetParent(H, false);
        var bg = bgGo.GetComponent<Image>();
        bg.color = new Color(0.06f, 0.1f, 0.16f, 0.85f);
        bg.raycastTarget = false;
        Place(bgGo.GetComponent<RectTransform>(), new Vector2(x - 6f, yPos), new Vector2(w + 12f, 30f), new Vector2(0, anchorY));

        var fillGo = new GameObject("CargoFill", typeof(RectTransform), typeof(Image));
        fillGo.transform.SetParent(bgGo.transform, false);
        cargoFillImg = fillGo.GetComponent<Image>();
        cargoFillImg.color = CargoFillNormal;
        cargoFillImg.raycastTarget = false;
        cargoFillRt = fillGo.GetComponent<RectTransform>();
        cargoFillRt.anchorMin = Vector2.zero;
        cargoFillRt.anchorMax = new Vector2(0f, 1f);
        cargoFillRt.offsetMin = cargoFillRt.offsetMax = Vector2.zero;
    }

    void UpdateCargoBar(bool full)
    {
        if (cargoFillRt == null) return;
        double cap = state.CargoCap;
        float r = cap > 0 ? Mathf.Clamp01((float)(state.CargoTotal / cap)) : 0f;
        cargoFillRt.anchorMax = new Vector2(r, 1f);
        cargoFillImg.color = full ? CargoFillFull : CargoFillNormal;
    }

    // 설명 앞의 [기지] [탐사선] 표시는 묶음 제목과 겹치므로 뺀다 (HbInput.cs HbUpDesc)
    static string ShortDesc(string desc)
    {
        if (!string.IsNullOrEmpty(desc) && desc[0] == '[')
        {
            int end = desc.IndexOf("] ");
            if (end > 0) return desc.Substring(end + 2);
        }
        return desc;
    }

    static Sprite keycapSprite;

    // 키보드 키캡: 밝은 윗면 + 아래쪽 두꺼운 옆면 + 둥근 모서리 (코드로 그린다)
    static Sprite KeycapSprite()
    {
        if (keycapSprite != null) return keycapSprite;
        const int W = 48, H = 52, R = 9, side = 6;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "Keycap", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                // 전체 키 몸통 (둥근 사각형) 안인지: 가장자리 1px은 부드럽게
                float a = RoundRectAlpha(x, y, 0, 0, W, H, R);
                if (a <= 0f) { px[y * W + x] = new Color32(0, 0, 0, 0); continue; }
                Color c;
                float top = RoundRectAlpha(x, y, 2, side, W - 2, H - 1, R - 2);   // 윗면 (아래로 side만큼 올라가 있다)
                if (top > 0f)
                {
                    // 윗면: 위가 조금 더 밝은 은은한 그라데이션
                    float g = Mathf.Lerp(0.82f, 0.95f, (y - side) / (float)(H - side));
                    c = Color.Lerp(new Color(0.55f, 0.6f, 0.68f), new Color(g, g + 0.01f, g + 0.03f), top);
                }
                else c = new Color(0.5f, 0.55f, 0.63f);   // 옆면·테두리
                if (y < side) c *= 0.8f;                    // 아래 옆면은 더 어둡게
                c.a = a;
                px[y * W + x] = c;
            }
        tex.SetPixels32(px);
        tex.Apply();
        keycapSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        return keycapSprite;
    }

    static float RoundRectAlpha(int x, int y, int x0, int y0, int x1, int y1, int r)
    {
        float px = x + 0.5f, py = y + 0.5f;
        float cx = Mathf.Clamp(px, x0 + r, x1 - r), cy = Mathf.Clamp(py, y0 + r, y1 - r);
        float d = Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy));
        if (px < x0 || px > x1 || py < y0 || py > y1) return 0f;
        return Mathf.Clamp01(r - d + 0.5f);
    }

    // ---------- 연료 줄 글자 (라벨 · 퍼센트) ----------

    Text fuelRowLabel, fuelRowPct;

    void BuildFuelRowText(Transform H, float x, float y, float w)
    {
        // 화물 글자와 같은 방식(같은 크기·정렬·높이)으로 만든다
        fuelRowLabel = MakeText(H, 18, TextAnchor.MiddleLeft);
        Place(fuelRowLabel.rectTransform, new Vector2(x, y + 4f), new Vector2(60, 30), new Vector2(0, 1));
        fuelRowPct = MakeText(H, 18, TextAnchor.MiddleRight);
        Place(fuelRowPct.rectTransform, new Vector2(x + w - 66f, y + 4f), new Vector2(66, 30), new Vector2(0, 1));
        fuelRowLabel.transform.SetAsLastSibling();
        fuelRowPct.transform.SetAsLastSibling();
        // Story.cs의 원래 연료 글자는 칸이 낮아 보이지 않는다. 겹쳐 그려지지 않게 끈다 (갱신 코드는 그대로 둔다)
        if (fuelLabel != null) fuelLabel.enabled = false;
        if (fuelPctText != null) fuelPctText.enabled = false;
    }

}
