using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>드론 표시의 상태. 숫자는 게임 쪽 다리가 넘기는 값과 같습니다.</summary>
    public enum HbDroneState
    {
        /// <summary>드론이 없거나 이 행성에서 쓸 수 없음: 표시를 숨깁니다.</summary>
        Hidden = 0,
        /// <summary>지금 보낼 수 있음: 밝은 청록 아이콘 + 상호작용 키.</summary>
        Ready = 1,
        /// <summary>날아가는 중 또는 재사용 대기: 어두운 아이콘이 시계 방향으로 차오르고 남은 초를 적습니다.</summary>
        Busy = 2,
        /// <summary>재해 경고·진행 중이라 출격 금지: 빨간 아이콘 + 자물쇠.</summary>
        Grounded = 3,
        /// <summary>재해 중 기지에 머무는 중: 호박색 아이콘 + '대기'.</summary>
        Sheltered = 4
    }

    /// <summary>
    /// 화물 패널 바로 오른쪽의 작은 드론 표시 (그림 파일 없이 코드로 그린 쿼드콥터 아이콘).
    ///
    ///   HbDroneBadge.Set(HbDroneState.Busy, 0.4f, 18f, null);   // 매 프레임 불러도 됩니다
    ///
    /// HUD 루트(hud)의 자식이라 HbHud.SetVisible 로 HUD 가 숨을 때 함께 숨습니다. HbHud.Rebuild 뒤에는 다음 Set 에서 다시 만듭니다.
    /// </summary>
    public static class HbDroneBadge
    {
        // ── 화면에 표시되는 문구 (필요하면 바꾸세요) ──
        public static string ShelterLabel = "대기";
        public static string CarryLabel = "운반";   // 재사용 시간은 끝났지만 드론이 아직 돌아오는 중
        /// <summary>남은 재사용 시간 표기. {0} 자리에 올림한 초가 들어갑니다. 예: "29초"</summary>
        public static string SecondsFormat = "{0}초";

        /// <summary>남은 재사용 시간 글자 (예: 28.2초 → "29초"). 0 이하는 CarryLabel.</summary>
        public static string SecondsLabel(float secondsLeft)
        {
            return secondsLeft > 0f ? string.Format(SecondsFormat, Mathf.CeilToInt(secondsLeft)) : CarryLabel;
        }

        // 크기: 화물 패널(높이 84)과 같은 높이·같은 바닥선. 폭 60은 "30초"가 들어가는 폭이다.
        // 행성 이동 바는 이 표시 오른쪽 끝에서 24px 이상 떨어지게 칸 폭을 줄인다 (HbHud.NavSideClear)
        const float W = 60f, H = 84f, Icon = 44f, Pie = 50f, KeyH = 28f, Gap = 8f;

        static RectTransform rt, iconRoot, keyRt;
        static HbPanel panel;
        static Image pie, iconBase, iconFill, flash, lockIcon;
        static Text label;
        static string keyShown, labelShown;
        static HbDroneState shown = HbDroneState.Hidden;
        static bool on;
        static Sprite droneSprite;

        /// <summary>위에서 본 쿼드콥터 모양(흰색, 알파만 있음). 처음 한 번 만들어 둡니다. 색은 Image.color 로 입힙니다.</summary>
        public static Sprite DroneSprite
        {
            get
            {
                if (droneSprite == null) droneSprite = MakeDroneSprite();
                return droneSprite;
            }
        }

        /// <summary>
        /// 드론 표시를 갱신합니다. 값이 바뀐 부분만 다시 그립니다.
        /// charge01: 재사용 대기 진행(0 막 출발 → 1 준비). secondsLeft: 남은 재사용 시간(초). key: 준비 상태에서 보일 상호작용 키 글자.
        /// </summary>
        public static void Set(HbDroneState state, float charge01, float secondsLeft, string key)
        {
            if (state == HbDroneState.Hidden)
            {
                if (rt != null && on)
                {
                    on = false;
                    HbUI.Fade(panel.group, 0f, HbUI.FadeOutTime);
                }
                shown = HbDroneState.Hidden;
                return;
            }
            if (!Ensure()) return;
            if (!on)
            {
                on = true;
                HbUI.Fade(panel.group, 1f, HbUI.FadeInTime);
            }

            if (state != shown)
            {
                bool justReady = state == HbDroneState.Ready && shown != HbDroneState.Hidden;   // 대기·재해가 끝나 막 준비됨 (처음 나타날 때는 반짝이지 않는다)
                shown = state;
                Apply(state);
                if (justReady) Flash();
            }

            if (state == HbDroneState.Busy)
            {
                float k = Mathf.Clamp01(charge01);
                if (iconFill.fillAmount != k) { iconFill.fillAmount = k; pie.fillAmount = k; }
                SetLabel(SecondsLabel(secondsLeft));
            }
            else if (state == HbDroneState.Ready)
            {
                SetKey(string.IsNullOrEmpty(key) ? "F" : key);
            }
        }

        /// <summary>표시를 바로 숨깁니다.</summary>
        public static void Hide()
        {
            Set(HbDroneState.Hidden, 0f, 0f, null);
        }

        static bool Ensure()
        {
            if (rt != null) return true;
            if (!HbHud.IsBuilt) return false;
            Transform hud = HbHud.Canvas.transform.Find("hud");
            if (hud == null) return false;

            shown = HbDroneState.Hidden; on = false; keyShown = null; labelShown = null; keyRt = null;

            // 화물 패널 바로 오른쪽 (패널 크기를 읽어 붙인다: 화물 패널 폭이 바뀌어도 따라간다)
            float x = HbTheme.Margin + HbHud.CargoW + Gap;
            var cargo = hud.Find("cargo") as RectTransform;
            if (cargo != null) x = cargo.anchoredPosition.x + cargo.sizeDelta.x + Gap;

            panel = HbUI.Panel("drone", hud);
            rt = panel.rt;
            HbUI.Place(rt, HbUI.BL, HbUI.BL, new Vector2(x, HbTheme.Margin), new Vector2(W, H));
            panel.group.alpha = 0f;

            iconRoot = HbUI.Rect("icon", rt);
            HbUI.Place(iconRoot, HbUI.TC, HbUI.MC, new Vector2(0f, -6f - Icon * 0.5f), new Vector2(Icon, Icon));

            // 막 준비됐을 때 한 번 번지는 빛
            flash = HbUI.Img("flash", iconRoot, HbSprites.Soft, HbUI.A(HbTheme.Accent, 0f));
            HbUI.Place(flash.rectTransform, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(Icon * 1.8f, Icon * 1.8f));
            flash.enabled = false;

            // 원형 채움: 아이콘 뒤의 옅은 원판과 아이콘 자체가 12시부터 시계 방향으로 차오른다
            pie = HbUI.Img("pie", iconRoot, HbSprites.Dot, HbUI.A(HbTheme.Accent, 0.16f));
            HbUI.Place(pie.rectTransform, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(Pie, Pie));
            Radial(pie);

            iconBase = HbUI.Img("base", iconRoot, DroneSprite, HbTheme.TextMuted);
            HbUI.Fill(iconBase.rectTransform);
            iconFill = HbUI.Img("fill", iconRoot, DroneSprite, HbTheme.Accent);
            HbUI.Fill(iconFill.rectTransform);
            Radial(iconFill);

            // 아래 줄: 남은 초("29초") / '대기' / 자물쇠 / 키 (보조 숫자라 22px까지 허용)
            label = HbUI.Label("label", rt, "", HbTheme.SizeSmall, HbTheme.TextDim, TextAnchor.MiddleCenter, true);
            HbUI.Place(label.rectTransform, HbUI.BC, HbUI.BC, new Vector2(0f, 4f), new Vector2(W - 6f, 30f));
            // 칸 폭(60)을 넘는 글("120초", 글자 '크게'의 "30초")은 칸 안에서 줄인다: 옆 화물 패널·행성 이동 바 쪽으로 번지지 않게
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Mathf.Min(HbTheme.SizeTiny, HbTheme.SizeSmall);
            label.resizeTextMaxSize = HbTheme.SizeSmall;
            lockIcon = HbUI.Img("lock", rt, HbSprites.IconLock, HbTheme.Danger);
            HbUI.Place(lockIcon.rectTransform, HbUI.BC, HbUI.BC, new Vector2(0f, 7f), new Vector2(22f, 22f));
            return true;
        }

        static void Radial(Image img)
        {
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Radial360;
            img.fillOrigin = (int)Image.Origin360.Top;
            img.fillClockwise = true;
            img.fillAmount = 0f;
        }

        static void Apply(HbDroneState s)
        {
            Color ready = Color.Lerp(HbTheme.Accent, Color.white, 0.25f);
            bool busy = s == HbDroneState.Busy;
            Color tone = s == HbDroneState.Grounded ? HbTheme.Danger : s == HbDroneState.Sheltered ? HbTheme.Warn : HbTheme.Accent;

            iconBase.color = s == HbDroneState.Ready ? ready
                : busy ? HbUI.A(HbTheme.TextMuted, 0.7f)
                : tone;
            iconFill.enabled = busy;
            pie.enabled = s != HbDroneState.Ready;
            pie.color = HbUI.A(tone, busy ? 0.2f : 0.16f);
            if (!busy) pie.fillAmount = 1f;

            // 테두리는 상태가 '지금 할 수 있음/막힘'일 때만 색을 띤다
            panel.line.color = s == HbDroneState.Ready ? HbUI.A(HbTheme.Accent, 0.85f)
                : busy ? HbUI.A(HbTheme.Line, HbTheme.LineAlpha)
                : HbUI.A(tone, 0.75f);

            lockIcon.enabled = s == HbDroneState.Grounded;
            if (keyRt != null) keyRt.gameObject.SetActive(s == HbDroneState.Ready);
            label.enabled = busy || s == HbDroneState.Sheltered;
            label.color = s == HbDroneState.Sheltered ? HbTheme.Warn : HbTheme.Text;
            if (s == HbDroneState.Sheltered) SetLabel(ShelterLabel);
            if (s != HbDroneState.Ready) HbUI.Punch(iconRoot, 0.12f, 0.25f);
        }

        static void SetLabel(string text)
        {
            if (labelShown == text) return;
            labelShown = text;
            label.text = text;
        }

        static void SetKey(string key)
        {
            if (keyRt != null && keyShown == key) { if (!keyRt.gameObject.activeSelf) keyRt.gameObject.SetActive(true); return; }
            if (keyRt != null) HbUI.Kill(keyRt.gameObject);
            keyShown = key;
            float kw;
            keyRt = HbUI.KeyCap(rt, key, KeyH, out kw);
            HbUI.Place(keyRt, HbUI.BC, HbUI.BC, new Vector2(0f, 4f), new Vector2(kw, KeyH));
            // 긴 키 이름(예: 좌클릭)은 칸 폭에 맞춰 줄인다
            float s = Mathf.Min(1f, (W - 8f) / kw);
            keyRt.localScale = new Vector3(s, s, 1f);
        }

        static void Flash()
        {
            HbUI.Punch(iconRoot, 0.3f, 0.45f);
            flash.enabled = true;
            Image f = flash;
            HbTween.KillOwner(f);
            HbTween.Run(0.7f, k =>
            {
                if (f == null) return;
                f.color = HbUI.A(HbTheme.Accent, 0.9f * (1f - k));
                float sc = 0.7f + 0.5f * k;
                f.rectTransform.localScale = new Vector3(sc, sc, 1f);
            }, () => { if (f != null) f.enabled = false; }, HbEase.OutCubic, 0f, f);
        }

        // ── 아이콘 그리기 ─────────────────────────────────────
        // 48 캔버스 단위 = 96 픽셀 (HbSprites.Density 2). 가운데 몸체 + X자 팔 4개 + 팔 끝 프로펠러 원 4개

        static Sprite MakeDroneSprite()
        {
            const int N = 96;
            var px = new Color32[N * N];
            for (int j = 0; j < N; j++)
            {
                float y = j + 0.5f - N * 0.5f;
                for (int i = 0; i < N; i++)
                {
                    float x = i + 0.5f - N * 0.5f;
                    float a = DroneAlpha(x, y);
                    px[j * N + i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f + 0.5f));
                }
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply(false, true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.name = "hb_drone";
            var s = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f * HbSprites.Density, 0, SpriteMeshType.FullRect);
            s.name = "hb_drone";
            return s;
        }

        static float DroneAlpha(float x, float y)
        {
            const float R = 29f;          // 프로펠러 중심까지 (대각선 성분)
            const float RotorR = 15f;     // 프로펠러 원 반지름
            float ax = Mathf.Abs(x), ay = Mathf.Abs(y);

            // 팔: 가운데에서 프로펠러 중심까지 굵기 7px
            float arm = Cov(SegDist(ax, ay, 0f, 0f, R, R) - 3.5f);

            // 프로펠러: 원 테두리 + 옅은 원판(돌고 있는 날개) + 가운데 축
            float dx = ax - R, dy = ay - R;
            float dr = Mathf.Sqrt(dx * dx + dy * dy);
            float ring = Stroke(dr - RotorR, 4.5f);
            float disc = Cov(dr - RotorR) * 0.3f;
            float hub = Cov(dr - 4.5f);
            // 날개 두 장 (대각선과 직각 방향): 멈춘 모습이라도 프로펠러로 읽히게
            float blade = Cov(SegDist(dx, dy, -9.5f, 9.5f, 9.5f, -9.5f) - 2f) * 0.85f;

            // 몸체: 세로로 조금 긴 둥근 사각형 + 가운데 카메라(구멍 고리) + 앞쪽 표시
            float body = Cov(SdRound(x, y, 13f, 16f, 7f));
            float lensD = Mathf.Sqrt(x * x + (y - 3f) * (y - 3f));
            float lensCut = Mathf.Clamp01(0.5f - (Mathf.Abs(lensD - 5.5f) - 1.4f));
            body *= 1f - lensCut;
            float nose = Cov(SdRound(x, y - 21f, 4f, 2.5f, 1.5f));

            return Mathf.Max(Mathf.Max(arm, Mathf.Max(ring, disc)), Mathf.Max(Mathf.Max(hub, blade), Mathf.Max(body, nose)));
        }

        static float Cov(float d) { return Mathf.Clamp01(0.5f - d); }

        static float Stroke(float d, float t)
        {
            return Mathf.Clamp01(0.5f - (Mathf.Abs(d + t * 0.5f) - t * 0.5f));
        }

        static float SdRound(float x, float y, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(x) - hx + r, qy = Mathf.Abs(y) - hy + r;
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static float SegDist(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
            float t = Mathf.Clamp01((wx * vx + wy * vy) / (vx * vx + vy * vy));
            float ex = wx - vx * t, ey = wy - vy * t;
            return Mathf.Sqrt(ex * ex + ey * ey);
        }
    }
}
