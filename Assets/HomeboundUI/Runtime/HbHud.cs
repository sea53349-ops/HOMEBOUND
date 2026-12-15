using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>목표 한 줄. 예: new HbGoal("금빛 광석", 0, 1200)</summary>
    public struct HbGoal
    {
        public string label;
        public long current;
        public long target;
        /// <summary>값 표시를 직접 정하고 싶을 때(예: "Lv 8"). 비우면 "현재 / 목표"로 표시합니다.</summary>
        public string valueText;

        public HbGoal(string label, long current, long target, string valueText = null)
        {
            this.label = label;
            this.current = current;
            this.target = target;
            this.valueText = valueText;
        }

        public bool Done { get { return current >= target; } }
        public float Ratio { get { return target <= 0 ? 1f : Mathf.Clamp01((float)current / target); } }
    }

    /// <summary>행성 이동 바의 한 칸.</summary>
    public struct HbPlanet
    {
        public string name;
        public bool unlocked;
        /// <summary>잠긴 행성의 해금 조건(예: "기지 3단계 필요"). 가장 가까운 잠긴 행성에만 표시됩니다.</summary>
        public string lockHint;

        public HbPlanet(string name, bool unlocked, string lockHint = null)
        {
            this.name = name;
            this.unlocked = unlocked;
            this.lockHint = lockHint;
        }
    }

    /// <summary>키 안내 한 개. 예: new HbKeyHint("Space", "채굴")</summary>
    public struct HbKeyHint
    {
        public string key;
        public string label;

        public HbKeyHint(string key, string label)
        {
            this.key = key;
            this.label = label;
        }
    }

    public enum HbHudSection { Objective, Fuel, Ore, Cargo, Nav, Prompts, Legend }

    /// <summary>
    /// 탐사 화면 HUD.
    ///
    ///   왼쪽 위  : 목표          SetObjective
    ///   위 중앙  : 귀환 연료      SetFuel
    ///   오른쪽 위: 광물 보유량    SetOre
    ///   왼쪽 아래: 화물           SetCargo
    ///   아래 중앙: 행성 이동      SetPlanets  /  그 위에 상황별 키 안내  SetPrompts
    ///   오른쪽 아래: 조작 요약    SetLegend
    ///
    /// 모든 Set 함수는 매 프레임 불러도 됩니다. 값이 바뀌었을 때만 다시 그리고 애니메이션합니다.
    /// 처음 부르는 순간 HUD가 자동으로 만들어집니다.
    /// </summary>
    public static class HbHud
    {
        // ── 화면에 표시되는 문구 (필요하면 바꾸세요) ──
        public static string ObjectiveCaption = "현재 목표";
        public static string FuelLabel = "귀환 연료";
        public static string FuelReadyLabel = "귀환 준비 완료";
        public static string CargoLabel = "화물";
        public static string CargoNearLabel = "곧 가득 참";
        public static string CargoFullLabel = "가득 참 · 기지로 귀환";
        public static string LockedName = "???";

        /// <summary>연료가 25, 50, 75, 100%를 넘을 때 한 번씩 불립니다. (연출을 붙이기 좋은 지점)</summary>
        public static event Action<int> FuelMilestone;
        /// <summary>화물이 가득 찬 순간 한 번 불립니다.</summary>
        public static event Action CargoBecameFull;

        const float M = HbTheme.Margin, P = HbTheme.Pad;
        const int OreCount = 4;

        static Canvas canvas;
        static RectTransform root, overlay, fxLayer;
        static CanvasGroup rootGroup;
        static bool built;
        static readonly RectTransform[] sections = new RectTransform[7];

        public static Canvas Canvas { get { Ensure(); return canvas; } }
        /// <summary>HUD를 숨겨도 남는 층. 알림과 대사가 여기에 그려집니다.</summary>
        public static RectTransform OverlayLayer { get { Ensure(); return overlay; } }
        /// <summary>날아가는 아이콘, 떠오르는 숫자가 그려지는 맨 위 층.</summary>
        public static RectTransform FxLayer { get { Ensure(); return fxLayer; } }
        public static bool IsBuilt { get { return built && canvas != null; } }

        static void Ensure()
        {
            if (built && canvas != null) return;
            ClearState();
            Build();
        }

        static void Build()
        {
            built = true;
            canvas = HbUI.CreateCanvas("HbHudCanvas", HbTheme.HudSortingOrder);
            root = HbUI.Rect("hud", canvas.transform);
            HbUI.Fill(root);
            rootGroup = root.gameObject.AddComponent<CanvasGroup>();
            rootGroup.blocksRaycasts = false;
            rootGroup.interactable = false;

            // 위아래를 살짝 어둡게 눌러 밝은 배경에서도 글자가 읽히게 합니다.
            var top = HbUI.Img("shadeTop", root, HbSprites.GradV, new Color(0f, 0f, 0f, 0.4f));
            var trt = top.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f); trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = new Vector2(0f, -90f); trt.sizeDelta = new Vector2(0f, 180f);
            trt.localScale = new Vector3(1f, -1f, 1f);
            var bottom = HbUI.Img("shadeBottom", root, HbSprites.GradV, new Color(0f, 0f, 0f, 0.55f));
            var brt = bottom.rectTransform;
            brt.anchorMin = new Vector2(0f, 0f); brt.anchorMax = new Vector2(1f, 0f); brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = Vector2.zero; brt.sizeDelta = new Vector2(0f, 220f);

            BuildObjective();
            BuildFuel();
            BuildOre();
            BuildCargo();
            BuildNav();
            BuildPrompts();
            BuildLegend();
            BuildHazard();

            overlay = HbUI.Rect("overlay", canvas.transform);
            HbUI.Fill(overlay);
            fxLayer = HbUI.Rect("fx", canvas.transform);
            HbUI.Fill(fxLayer);

            HbRuntime.AddTicker(Tick);
        }

        static Canvas overlayCanvas;
        static int overlayOrder;

        /// <summary>
        /// 알림·대사 층을 다른 화면(강화 창, 고르기 카드 등) 위로 올립니다. order 가 0 이면 HUD 캔버스 순서로 돌아갑니다.
        /// 전체 화면 창이 떠 있는 동안 알림과 노바 대사가 창 뒤에 가려 읽히지 않던 것을 막습니다.
        /// </summary>
        public static void SetOverlayOnTop(int order)
        {
            if (!IsBuilt) return;
            if (order == overlayOrder && (overlayCanvas != null) == (order != 0)) return;
            overlayOrder = order;
            if (overlayCanvas == null)
            {
                if (order == 0) return;
                overlayCanvas = overlay.gameObject.AddComponent<Canvas>();
            }
            overlayCanvas.overrideSorting = order != 0;
            overlayCanvas.sortingOrder = order;
            HbDialogue.SetSolid(order != 0);   // 다른 창 위에서는 말풍선 바탕을 불투명하게 (밑의 글자가 비쳐 섞이지 않게)
        }

        /// <summary>알림·대사 층이 다른 창 위로 올라가 있는가 (SetOverlayOnTop). 알림 카드는 이때 바탕을 불투명하게 그립니다.</summary>
        public static bool OverlayRaised { get { return overlayCanvas != null && overlayCanvas.overrideSorting; } }

        // ── 가운데 창 피하기 (강화 창·연구 창) ──
        static float centerWindowPx;
        /// <summary>창 바깥 자리와 창 사이의 간격(캔버스 단위).</summary>
        public const float SideGap = 16f;

        /// <summary>
        /// 화면 가운데에 폭 screenPixels(화면 픽셀)인 창이 떠 있다고 알립니다. 0 이면 창이 없습니다. 매 프레임 불러도 됩니다.
        /// 알림(HbToast)은 창 오른쪽 바깥, 노바 말풍선(HbDialogue)은 창 왼쪽 바깥으로 옮깁니다.
        /// 바깥 자리가 모자라면(16:10의 강화 창 등) 말풍선과 알림을 창이 닫힐 때까지 잠시 미룹니다. 창의 목록·설명을 가리지 않게 하기 위함입니다.
        /// </summary>
        public static void SetCenterWindow(float screenPixels)
        {
            centerWindowPx = Mathf.Max(0f, screenPixels);
        }

        /// <summary>가운데 창 한쪽 바깥에서 쓸 수 있는 폭(이 캔버스 단위. 화면 가장자리 여백 Margin과 창과의 간격 SideGap을 뺀 값). 창이 없으면 -1.</summary>
        public static float SideRoom
        {
            get
            {
                if (centerWindowPx <= 0f || !IsBuilt) return -1f;
                float sf = canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
                return Mathf.Max(0f, (Screen.width - centerWindowPx) * 0.5f / sf - M - SideGap);
            }
        }

        /// <summary>HUD 전체를 보이거나 숨깁니다. (알림과 대사는 남습니다)</summary>
        public static void SetVisible(bool visible, float duration = 0.25f)
        {
            Ensure();
            HbUI.Fade(rootGroup, visible ? 1f : 0f, duration);
        }

        public static void SetSectionVisible(HbHudSection section, bool visible)
        {
            Ensure();
            var rt = sections[(int)section];
            if (rt != null) HbUI.SetShown(rt.gameObject, visible, HbUI.FadeOutTime, HbUI.FadeInTime);   // 바로 끄지 않고 서서히
        }

        /// <summary>테마(HbTheme)를 바꾼 뒤 HUD를 새로 만들 때 부릅니다. 값은 다시 Set 해 주어야 합니다.</summary>
        public static void Rebuild()
        {
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            canvas = null;
            built = false;
        }

        // ══ 목표 (왼쪽 위) ════════════════════════════════════

        const float ObjW = 440f, ObjMaxW = 600f, RowH = 50f, ObjHead = 86f;
        static float objW = ObjW;   // 지금 목표 패널 폭 (이름과 값이 길면 넓힌다, FitObjective)

        sealed class GoalRow
        {
            public RectTransform rt;
            public Image icon;
            public Text label, value;
            public HbBar bar;
            public bool done, hasData;
            public long cur, tgt;
            public string lab, val;
        }

        static HbPanel objPanel;
        static Text objTitle;
        static string objTitleStr;
        static int objRowCount = -1;
        static readonly List<GoalRow> rows = new List<GoalRow>();

        static void BuildObjective()
        {
            objPanel = HbUI.Panel("objective", root, true);
            sections[(int)HbHudSection.Objective] = objPanel.rt;
            HbUI.Place(objPanel.rt, HbUI.TL, HbUI.TL, new Vector2(M, -M), new Vector2(ObjW, ObjHead + 8f));
            // 캡션은 보조 글자 크기(22px): 18px 캡션은 밝은 하늘 위에서 16px 안팎으로 보여 읽기 어려웠다
            var cap = HbUI.Label("caption", objPanel.rt, ObjectiveCaption, HbTheme.SizeSmall, HbTheme.TextDim);
            HbUI.Place(cap.rectTransform, HbUI.TL, HbUI.TL, new Vector2(P, -10f), new Vector2(ObjW - 2f * P, 26f));
            objTitle = HbUI.Label("title", objPanel.rt, "", HbTheme.SizeTitle, HbTheme.Gold, TextAnchor.MiddleLeft, true);
            HbUI.Place(objTitle.rectTransform, HbUI.TL, HbUI.ML, new Vector2(P, -58f), new Vector2(ObjW - 2f * P, 38f));
        }

        static GoalRow GetRow(int i)
        {
            while (rows.Count <= i)
            {
                int idx = rows.Count;
                var r = new GoalRow();
                r.rt = HbUI.Rect("goal" + idx, objPanel.rt);
                HbUI.Place(r.rt, HbUI.TL, HbUI.TL, new Vector2(P, -ObjHead - idx * RowH), new Vector2(objW - 2f * P, RowH - 8f));
                r.icon = HbUI.Img("icon", r.rt, HbSprites.IconDiamond, HbTheme.TextDim);
                HbUI.Place(r.icon.rectTransform, HbUI.TL, HbUI.MC, new Vector2(11f, -16f), new Vector2(22f, 22f));
                r.label = HbUI.Label("label", r.rt, "", HbTheme.SizeBody, HbTheme.Text);
                HbUI.Place(r.label.rectTransform, HbUI.TL, HbUI.TL, new Vector2(32f, 0f), new Vector2(220f, 32f));
                r.value = HbUI.Label("value", r.rt, "", HbTheme.SizeBody, HbTheme.Text, TextAnchor.MiddleRight, true);
                HbUI.Place(r.value.rectTransform, HbUI.TR, HbUI.TR, Vector2.zero, new Vector2(200f, 32f));
                r.bar = HbUI.Bar("bar", r.rt, HbTheme.Accent, false);
                var b = r.bar.rt;
                b.anchorMin = new Vector2(0f, 0f); b.anchorMax = new Vector2(1f, 0f); b.pivot = new Vector2(0.5f, 0f);
                b.offsetMin = new Vector2(32f, 1f); b.offsetMax = new Vector2(0f, 5f);
                rows.Add(r);
            }
            return rows[i];
        }

        /// <summary>
        /// 목표 패널을 갱신합니다.
        /// 예: HbHud.SetObjective("2단계 · 얼음 탐사", new HbGoal("금빛 광석", 0, 1200), new HbGoal("탐사선 레벨", 8, 3, "Lv 8 / 3"));
        /// </summary>
        public static void SetObjective(string title, params HbGoal[] goals)
        {
            Ensure();
            title = title ?? "";
            bool titleChanged = objTitleStr != title;
            if (titleChanged)
            {
                bool first = objTitleStr == null;
                objTitleStr = title;
                objTitle.text = title;
                if (!first)
                {
                    HbUI.Punch(objTitle.transform, 0.06f, 0.4f);
                    FlashLine(objPanel);
                }
            }

            int n = goals == null ? 0 : goals.Length;
            for (int i = 0; i < n; i++)
            {
                HbGoal g = goals[i];
                GoalRow r = GetRow(i);
                if (!r.rt.gameObject.activeSelf) r.rt.gameObject.SetActive(true);
                if (r.lab != g.label) { r.lab = g.label; r.label.text = g.label ?? ""; }
                if (r.hasData && r.cur == g.current && r.tgt == g.target && r.val == g.valueText) continue;

                bool fresh = !r.hasData || titleChanged;
                r.hasData = true;
                r.cur = g.current; r.tgt = g.target; r.val = g.valueText;
                r.value.text = !string.IsNullOrEmpty(g.valueText)
                    ? g.valueText
                    : HbUI.Num(g.current) + " / " + HbUI.Num(g.target);
                r.bar.Set(g.Ratio, !fresh);
                bool done = g.Done;
                if (fresh || done != r.done)
                {
                    r.done = done;
                    r.icon.sprite = done ? HbSprites.IconCheck : HbSprites.IconDiamond;
                    r.icon.color = done ? HbTheme.Good : HbTheme.TextDim;
                    r.label.color = done ? HbTheme.TextDim : HbTheme.Text;
                    r.value.color = done ? HbTheme.Good : HbTheme.Text;
                    r.bar.SetColor(done ? HbTheme.Good : HbTheme.Accent);
                    if (done && !fresh)
                    {
                        HbUI.Punch(r.icon.transform, 0.8f, 0.45f);
                        r.bar.Flash(Color.white, 0.6f);
                        HbTheme.Sfx(HbSfx.GoalDone);
                    }
                }
            }
            for (int i = n; i < rows.Count; i++)
            {
                rows[i].hasData = false;
                if (rows[i].rt.gameObject.activeSelf) rows[i].rt.gameObject.SetActive(false);
            }
            if (n != objRowCount)
            {
                objRowCount = n;
                objPanel.rt.sizeDelta = new Vector2(objW, ObjHead + n * RowH + 8f);
            }
            FitObjective(n);
        }

        // 목표 줄의 이름(왼쪽)과 값(오른쪽)이 겹치지 않게: 값은 글 폭만큼, 이름은 남은 폭을 쓴다.
        // 둘을 합친 폭이 패널보다 길면 패널을 ObjMaxW까지 넓히고, 그래도 넘치면 이름 글자를 한 단계(SizeSmall)까지만 줄인다
        static void FitObjective(int n)
        {
            const float iconW = 32f, gap = 16f;
            float need = 0f;
            for (int i = 0; i < n; i++)
            {
                GoalRow r = rows[i];
                need = Mathf.Max(need, iconW + Mathf.Ceil(r.label.preferredWidth) + gap + Mathf.Ceil(r.value.preferredWidth));
            }
            float titleNeed = objTitle != null ? Mathf.Ceil(objTitle.preferredWidth) : 0f;
            float w = Mathf.Clamp(Mathf.Max(need, titleNeed) + 2f * P, ObjW, ObjMaxW);
            if (!Mathf.Approximately(w, objW))
            {
                objW = w;
                objPanel.rt.sizeDelta = new Vector2(objW, objPanel.rt.sizeDelta.y);
                objTitle.rectTransform.sizeDelta = new Vector2(objW - 2f * P, objTitle.rectTransform.sizeDelta.y);
            }
            float rowW = objW - 2f * P;
            for (int i = 0; i < n; i++)
            {
                GoalRow r = rows[i];
                r.rt.sizeDelta = new Vector2(rowW, r.rt.sizeDelta.y);
                float vw = Mathf.Min(Mathf.Ceil(r.value.preferredWidth) + 2f, rowW * 0.5f);
                r.value.rectTransform.sizeDelta = new Vector2(vw, r.value.rectTransform.sizeDelta.y);
                float lw = rowW - iconW - gap - vw;
                r.label.rectTransform.sizeDelta = new Vector2(lw, r.label.rectTransform.sizeDelta.y);
                r.label.resizeTextForBestFit = false;
                bool tight = r.label.preferredWidth > lw;
                r.label.resizeTextForBestFit = tight;
                if (tight) { r.label.resizeTextMinSize = HbTheme.SizeSmall; r.label.resizeTextMaxSize = HbTheme.SizeBody; }
            }
        }

        static void FlashLine(HbPanel p)
        {
            if (p == null || p.line == null) return;
            HbTween.KillOwner(p.line);
            HbTween.Run(0.8f, k => p.line.color = HbUI.A(HbTheme.Line, Mathf.Lerp(1f, HbTheme.LineAlpha, k)),
                null, HbEase.OutQuad, 0f, p.line);
        }

        // ══ 귀환 연료 (위 중앙) ═══════════════════════════════

        static RectTransform fuelRt;
        static HbBar fuelBar;
        static Text fuelCaption, fuelPct;
        static float fuelVal = -1f;
        static int fuelPctShown = -1;
        static bool fuelReady;

        static void BuildFuel()
        {
            var panel = HbUI.Panel("fuel", root);
            fuelRt = panel.rt;
            sections[(int)HbHudSection.Fuel] = fuelRt;
            HbUI.Place(fuelRt, HbUI.TC, HbUI.TC, new Vector2(0f, -M), new Vector2(660f, 66f));
            fuelCaption = HbUI.Label("caption", fuelRt, FuelLabel, HbTheme.SizeSmall, HbTheme.TextDim);
            HbUI.Place(fuelCaption.rectTransform, HbUI.TL, HbUI.TL, new Vector2(P, -8f), new Vector2(360f, 28f));
            fuelPct = HbUI.Label("pct", fuelRt, "0%", HbTheme.SizeHeading, HbTheme.Text, TextAnchor.MiddleRight, true);
            HbUI.Place(fuelPct.rectTransform, HbUI.TR, HbUI.MR, new Vector2(-P, -22f), new Vector2(160f, 30f));
            fuelBar = HbUI.Bar("bar", fuelRt, HbTheme.Accent);
            var b = fuelBar.rt;
            b.anchorMin = new Vector2(0f, 0f); b.anchorMax = new Vector2(1f, 0f); b.pivot = new Vector2(0.5f, 0f);
            b.offsetMin = new Vector2(P, 13f); b.offsetMax = new Vector2(-P, 27f);
            for (int i = 1; i <= 3; i++)
            {
                var tick = HbUI.Img("tick" + i, fuelBar.rt, HbSprites.White, new Color(0f, 0f, 0f, 0.5f));
                HbUI.Place(tick.rectTransform, new Vector2(i * 0.25f, 0.5f), HbUI.MC, Vector2.zero, new Vector2(2f, 14f));
            }
        }

        /// <summary>귀환 연료(0~1). 25/50/75/100%를 넘는 순간 막대가 번쩍이고 FuelMilestone 이 불립니다.</summary>
        public static void SetFuel(float value01)
        {
            Ensure();
            value01 = Mathf.Clamp01(value01);
            if (Mathf.Abs(value01 - fuelVal) < 0.00005f) return;
            float old = fuelVal;
            fuelVal = value01;
            fuelBar.Set(value01, old >= 0f);

            int pct = Mathf.FloorToInt(value01 * 100f + 0.0001f);
            if (pct != fuelPctShown)
            {
                bool up = fuelPctShown >= 0 && pct > fuelPctShown;
                fuelPctShown = pct;
                fuelPct.text = pct + "%";
                if (up) HbUI.Punch(fuelPct.transform, 0.14f, 0.25f);
            }

            if (old >= 0f && value01 > old)
            {
                int crossed = 0;
                for (int m = 25; m <= 100; m += 25)
                    if (old * 100f < m - 0.0001f && value01 * 100f >= m - 0.0001f) crossed = m;
                if (crossed > 0)
                {
                    fuelBar.Flash(HbTheme.Gold, 1f);
                    HbUI.Punch(fuelPct.transform, 0.4f, 0.55f);
                    HbTheme.Sfx(HbSfx.Milestone);
                    if (FuelMilestone != null) FuelMilestone(crossed);
                }
            }

            bool ready = value01 >= 0.9999f;
            if (ready != fuelReady)
            {
                fuelReady = ready;
                fuelCaption.text = ready ? FuelReadyLabel : FuelLabel;
                fuelCaption.color = ready ? HbTheme.Gold : HbTheme.TextDim;
                fuelBar.SetColor(ready ? HbTheme.Gold : HbTheme.Accent);
            }
        }

        // ══ 광물 (오른쪽 위) ══════════════════════════════════

        const float ChipW = 124f;

        sealed class OreChip
        {
            public RectTransform rt;
            public CanvasGroup group;
            public Image icon, shape;
            public Text count, delta;
            public long value = long.MinValue, deltaSum;
            public bool deltaGain;   // 지금 떠 있는 글자가 늘어난 양("+N")인가 (쓴 양 "-N"이면 false)
            public HbTweenHandle deltaTween;
        }

        static HbPanel orePanel;
        static readonly OreChip[] chips = new OreChip[OreCount];
        static readonly Color[] oreFallback =
        {
            new Color32(80, 170, 255, 255), new Color32(255, 200, 64, 255),
            new Color32(180, 110, 255, 255), new Color32(255, 120, 60, 255)
        };

        static void BuildOre()
        {
            orePanel = HbUI.Panel("ore", root);
            sections[(int)HbHudSection.Ore] = orePanel.rt;
            HbUI.Place(orePanel.rt, HbUI.TR, HbUI.TR, new Vector2(-M, -M), new Vector2(ChipW * OreCount + 20f, 58f));
            for (int i = 0; i < OreCount; i++)
            {
                var c = new OreChip();
                c.rt = HbUI.Rect("ore" + i, orePanel.rt);
                HbUI.Place(c.rt, HbUI.ML, HbUI.ML, new Vector2(10f + i * ChipW, 0f), new Vector2(ChipW, 46f));
                c.group = c.rt.gameObject.AddComponent<CanvasGroup>();
                c.group.alpha = 0.45f;
                Sprite sp = HbSprites.LoadStreaming("Art/UI/ore_icon_" + i + ".png");
                c.icon = HbUI.Img("icon", c.rt, sp != null ? sp : HbSprites.Dot, sp != null ? Color.white : oreFallback[i]);
                c.icon.preserveAspect = true;
                HbUI.Place(c.icon.rectTransform, HbUI.ML, HbUI.MC, new Vector2(26f, 0f), new Vector2(42f, 42f));
                // 색만으로 구분하지 않도록, 광물마다 다른 모양 표시를 아이콘 귀퉁이에 답니다(SetOreShapes 로 켭니다).
                Sprite mark = i == 0 ? HbSprites.IconDiamond : i == 1 ? HbSprites.Dot : i == 2 ? HbSprites.IconTri : HbSprites.White;
                c.shape = HbUI.Img("shape", c.rt, mark, Color.white);
                HbUI.Place(c.shape.rectTransform, HbUI.ML, HbUI.MC, new Vector2(40f, -14f), i == 3 ? new Vector2(11f, 11f) : new Vector2(15f, 15f));
                if (i == 2) c.shape.rectTransform.localEulerAngles = new Vector3(0f, 0f, 90f);
                c.shape.enabled = oreShapes;
                c.count = HbUI.Label("count", c.rt, "0", HbTheme.SizeBody, HbTheme.Text, TextAnchor.MiddleLeft, true);
                HbUI.Place(c.count.rectTransform, HbUI.ML, HbUI.ML, new Vector2(54f, 0f), new Vector2(ChipW - 56f, 30f));
                chips[i] = c;
            }
        }

        /// <summary>광물 보유량. index 는 0~3 (ore_icon_0~3 과 같은 순서). 늘어나면 숫자가 튀고 "+N"이 뜹니다.</summary>
        public static void SetOre(int index, long count)
        {
            Ensure();
            if (index < 0 || index >= OreCount) return;
            OreChip c = chips[index];
            if (c.value == count) return;
            long old = c.value;
            c.value = count;
            c.count.text = Compact(count);
            HbUI.Fade(c.group, count > 0 ? 1f : 0.45f, 0.2f);
            if (old != long.MinValue && count > old)
            {
                HbUI.Punch(c.count.transform, 0.3f, 0.3f);
                ShowDelta(c, count - old);
            }
        }

        static bool oreShapes;

        /// <summary>
        /// 광물 아이콘 귀퉁이에 종류별 모양 표시(마름모, 원, 삼각, 네모)를 켜거나 끕니다. 색을 구분하기 어려운 사람을 위한 설정입니다.
        /// HUD 가 아직 없으면 값만 기억해 두고, 만들어질 때 적용합니다.
        /// </summary>
        public static void SetOreShapes(bool on)
        {
            oreShapes = on;
            if (!IsBuilt) return;
            for (int i = 0; i < OreCount; i++) if (chips[i] != null && chips[i].shape != null) chips[i].shape.enabled = on;
        }

        public static void SetOreIcon(int index, Sprite sprite)
        {
            Ensure();
            if (index < 0 || index >= OreCount || sprite == null) return;
            chips[index].icon.sprite = sprite;
            chips[index].icon.color = Color.white;
        }

        /// <summary>광물 아이콘을 한 번 튕깁니다. (날아온 광물이 도착했을 때)</summary>
        public static void PulseOre(int index)
        {
            Ensure();
            if (index < 0 || index >= OreCount) return;
            HbUI.Punch(chips[index].icon.transform, 0.35f, 0.25f);
        }

        internal static RectTransform OreIconRect(int index)
        {
            Ensure();
            if (index < 0 || index >= OreCount) return null;
            return chips[index].icon.rectTransform;
        }

        static void ShowDelta(OreChip c, long delta)
        {
            // 늘어난 양은 떠 있는 동안 합친다. 방금 쓴 양("-N")이 떠 있었다면 그것을 바꿔 쓴다 (한 자리에 한 글자만)
            if (c.deltaTween != null && c.deltaTween.Alive && c.delta != null && c.deltaGain) c.deltaSum += delta;
            else c.deltaSum = delta;
            PlayDelta(c, "+" + Compact(c.deltaSum), HbTheme.Gold, true);
        }

        /// <summary>
        /// 광물을 쓴 양("-4.92K")을 그 광물 칸 바로 아래 자리에 잠깐 보입니다. 늘어날 때의 "+N"과 같은 자리·같은 움직임(아래로 조금)이라
        /// 옆 칸 숫자나 위의 패널에 겹치지 않습니다. text 는 게임 표기 그대로 넘기세요 (예: "-" + Balance.Format(cost)).
        /// </summary>
        public static void ShowOreSpent(int index, string text)
        {
            Ensure();
            if (index < 0 || index >= OreCount || string.IsNullOrEmpty(text)) return;
            PlayDelta(chips[index], text, HbTheme.Warn, false);
        }

        // 광물 칸 아래 한 자리 (칸 폭 ChipW 안, 칸 아래 6px에서 시작해 20px 내려가며 사라진다). 알림 카드(HbToast)는 이보다 아래에서 시작한다
        static void PlayDelta(OreChip c, string text, Color color, bool gain)
        {
            if (c.deltaTween != null) c.deltaTween.Kill();
            c.deltaGain = gain;
            if (c.delta == null)
            {
                c.delta = HbUI.Label("delta", c.rt, "", HbTheme.SizeSmall, HbTheme.Gold, TextAnchor.MiddleCenter, true);
                HbUI.Place(c.delta.rectTransform, HbUI.BC, HbUI.TC, new Vector2(0f, -6f), new Vector2(ChipW, 24f));
            }
            Text t = c.delta;
            t.text = text;
            t.enabled = true;
            // 칸 폭보다 긴 글(큰 수·글자 '크게')은 칸 안에 들어가게 줄인다: 옆 칸 아래로 번지지 않게
            t.fontSize = HbTheme.SizeSmall;
            float pw = t.preferredWidth;
            if (pw > ChipW - 4f) t.fontSize = Mathf.Max(HbTheme.SizeTiny, Mathf.FloorToInt(HbTheme.SizeSmall * (ChipW - 4f) / pw));
            RectTransform rt = t.rectTransform;
            c.deltaTween = HbTween.Run(1.1f, k =>
            {
                rt.anchoredPosition = new Vector2(0f, -6f - 20f * k);
                t.color = HbUI.A(color, 1f - k * k * k);
            }, () => t.enabled = false, HbEase.OutCubic);
        }

        /// 게임 쪽 큰 수 표기 (예: Balance.Format). 비우면 키트 HbUI.Num (Balance.Format과 같은 글자)
        public static System.Func<long, string> NumberFormat;

        static string Compact(long n)
        {
            if (NumberFormat != null) return NumberFormat(n);
            return HbUI.Num(n); // 키트·게임 모두 같은 규칙 (Balance.Format == HbUI.Num)
        }

        // ══ 화물 (왼쪽 아래) ══════════════════════════════════

        /// <summary>화물 상태 문구가 캡션과 값 사이에 다 들어가지 않을 때 쓰는 짧은 문구. 이것도 안 들어가면 문구를 비운다(막대·값 색이 같은 뜻을 보인다).</summary>
        public static string CargoNearShortLabel = "곧 가득";
        public static string CargoFullShortLabel = "가득 참";

        // 화물 패널 크기. 드론 표시(HbDroneBadge)와 행성 이동 바(NavSideClear)가 이 폭을 기준으로 자리를 잡는다
        public const float CargoW = 400f, CargoH = 84f;
        const float CargoGap = 16f;   // 캡션 · 상태 · 값 사이 간격

        static HbPanel cargoPanel;
        static HbBar cargoBar;
        static Text cargoCaption, cargoValue, cargoStatus;
        static int cargoCur = -1, cargoMax = -1;
        static bool cargoFull, cargoNear;
        static string cargoLaid;   // 마지막으로 자리를 맞춘 값 글자 (다리가 SetKitText로 글자를 바꿔도 Tick이 다시 맞춘다)

        static void BuildCargo()
        {
            cargoPanel = HbUI.Panel("cargo", root, false, true);
            sections[(int)HbHudSection.Cargo] = cargoPanel.rt;
            HbUI.Place(cargoPanel.rt, HbUI.BL, HbUI.BL, new Vector2(M, M), new Vector2(CargoW, CargoH));
            cargoCaption = HbUI.Label("caption", cargoPanel.rt, CargoLabel, HbTheme.SizeSmall, HbTheme.TextDim);
            HbUI.Place(cargoCaption.rectTransform, HbUI.TL, HbUI.TL, new Vector2(P, -10f), new Vector2(Mathf.Ceil(cargoCaption.preferredWidth) + 4f, 28f));
            // 상태 문구와 값은 한 줄에 나란히 놓인다. 폭은 LayoutCargo가 글 길이에 맞춰 나눈다 (예전: 상태 230 + 값 170 고정이라 '가득 참 · 기지로 귀환'과 '1.07K / 1.07K'가 겹쳤다)
            cargoStatus = HbUI.Label("status", cargoPanel.rt, "", HbTheme.SizeSmall, HbTheme.Warn);
            HbUI.Place(cargoStatus.rectTransform, HbUI.TL, HbUI.TL, new Vector2(P + Mathf.Ceil(cargoCaption.preferredWidth) + CargoGap, -10f), new Vector2(10f, 28f));
            cargoValue = HbUI.Label("value", cargoPanel.rt, "0 / 0", HbTheme.SizeHeading, HbTheme.Text, TextAnchor.MiddleRight, true);
            HbUI.Place(cargoValue.rectTransform, HbUI.TR, HbUI.MR, new Vector2(-P, -24f), new Vector2(170f, 30f));
            cargoBar = HbUI.Bar("bar", cargoPanel.rt, HbTheme.Accent);
            var b = cargoBar.rt;
            b.anchorMin = new Vector2(0f, 0f); b.anchorMax = new Vector2(1f, 0f); b.pivot = new Vector2(0.5f, 0f);
            b.offsetMin = new Vector2(P, 16f); b.offsetMax = new Vector2(-P, 32f);
        }

        /// <summary>화물 적재량. 80%부터 주황, 가득 차면 빨강으로 바뀌고 CargoBecameFull 이 불립니다.</summary>
        public static void SetCargo(int current, int max)
        {
            Ensure();
            if (current == cargoCur && max == cargoMax) return;
            bool first = cargoCur < 0;
            bool increased = current > cargoCur;
            cargoCur = current; cargoMax = max;
            float ratio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
            bool full = max > 0 && current >= max;
            bool near = !full && ratio >= 0.8f;

            cargoValue.text = HbUI.Num(current) + " / " + HbUI.Num(max);
            cargoBar.Set(ratio, !first);
            Color col = full ? HbTheme.Danger : near ? HbTheme.Warn : HbTheme.Accent;
            cargoBar.SetColor(col);
            cargoValue.color = full ? HbTheme.Danger : near ? HbTheme.Warn : HbTheme.Text;
            cargoNear = near;
            cargoStatus.color = full ? HbTheme.Danger : HbTheme.Warn;
            cargoPanel.line.color = full ? HbUI.A(HbTheme.Danger, 0.9f)
                : near ? HbUI.A(HbTheme.Warn, 0.7f) : HbUI.A(HbTheme.Line, HbTheme.LineAlpha);
            if (!first && increased) HbUI.Punch(cargoValue.transform, 0.12f, 0.2f);

            if (full && !cargoFull && !first)
            {
                cargoBar.Flash(Color.white, 0.7f);
                HbUI.Punch(cargoPanel.rt, 0.05f, 0.4f);
                HbTheme.Sfx(HbSfx.CargoFull);
                if (CargoBecameFull != null) CargoBecameFull();
            }
            cargoFull = full;
            if (!full && cargoPanel.glow != null) cargoPanel.glow.color = HbUI.A(HbTheme.Danger, 0f);
            LayoutCargo();
        }

        // 화물 한 줄(캡션 · 상태 · 값)이 겹치지 않게 폭을 나눈다.
        //   값: 제 글 폭만큼 오른쪽에 붙인다. 캡션 옆 자리를 넘으면(큰 수·글자 '크게') 글자를 SizeSmall까지 줄인다.
        //   상태: 캡션과 값 사이에 남은 폭에 들어가는 문구만 쓴다 (긴 문구 → 짧은 문구 → 비움).
        // 매 프레임 부르지 않는다: SetCargo와, 값 글자가 바뀐 프레임(Tick)에만.
        static void LayoutCargo()
        {
            if (cargoValue == null || cargoStatus == null || cargoCaption == null) return;
            float inner = CargoW - 2f * P;
            float capW = Mathf.Ceil(cargoCaption.preferredWidth);

            int big = HbTheme.SizeHeading;
            if (cargoValue.fontSize != big) cargoValue.fontSize = big;
            float valMax = inner - capW - CargoGap;
            float vw = Mathf.Ceil(cargoValue.preferredWidth);
            if (vw > valMax && vw > 0f)
            {
                cargoValue.fontSize = Mathf.Max(HbTheme.SizeSmall, Mathf.FloorToInt(big * valMax / vw));
                vw = Mathf.Ceil(cargoValue.preferredWidth);
            }
            vw = Mathf.Min(vw, valMax);
            cargoValue.rectTransform.sizeDelta = new Vector2(vw + 2f, 30f);
            cargoLaid = cargoValue.text;

            float room = Mathf.Max(0f, inner - capW - CargoGap - vw - CargoGap);
            string want = cargoFull ? CargoFullLabel : cargoNear ? CargoNearLabel : "";
            string brief = cargoFull ? CargoFullShortLabel : cargoNear ? CargoNearShortLabel : "";
            cargoStatus.text = want ?? "";
            if (cargoStatus.text.Length > 0 && cargoStatus.preferredWidth > room)
            {
                cargoStatus.text = brief ?? "";
                if (cargoStatus.preferredWidth > room) cargoStatus.text = "";
            }
            cargoStatus.rectTransform.anchoredPosition = new Vector2(P + capW + CargoGap, -10f);
            cargoStatus.rectTransform.sizeDelta = new Vector2(room, 28f);
        }

        /// <summary>화물 숫자를 한 번 튕깁니다. (날아온 광물이 화물칸에 도착했을 때)</summary>
        public static void PulseCargo()
        {
            Ensure();
            HbUI.Punch(cargoValue.transform, 0.16f, 0.2f);
        }

        internal static RectTransform CargoRect()
        {
            Ensure();
            return cargoBar != null ? cargoBar.rt : null;
        }

        // ══ 행성 이동 (아래 중앙) ═════════════════════════════

        const float NodeW = 150f, NodeMinW = 128f, NodeH = 46f, NodeGap = 8f;
        // 행성 이동 바 양옆에 비워 둘 자리: 왼쪽 아래 화물 패널(400) + 드론 표시(HbDroneBadge, 간격 8 + 폭 60) + 간격 24
        const float NavSideClear = M + CargoW + 8f + 60f + 24f;
        static RectTransform navRt;
        static HbPlanet[] navCache;
        static int navCurrent = int.MinValue;
        static float navWidth = -1f;   // 바를 만든 때의 캔버스 폭 (화면비가 바뀌면 칸 폭을 다시 정한다)

        static float CanvasWidth()
        {
            float w = root != null ? root.rect.width : 0f;
            return w > 1f ? w : HbTheme.ReferenceResolution.x;
        }

        static bool SamePlanets(HbPlanet[] a, int current)
        {
            if (navCache == null || current != navCurrent) return false;
            if (Mathf.Abs(CanvasWidth() - navWidth) > 1f) return false;
            int n = a == null ? 0 : a.Length;
            if (navCache.Length != n) return false;
            for (int i = 0; i < n; i++)
                if (a[i].unlocked != navCache[i].unlocked || a[i].name != navCache[i].name || a[i].lockHint != navCache[i].lockHint) return false;
            return true;
        }

        static void BuildNav()
        {
            navRt = HbUI.Rect("nav", root);
            sections[(int)HbHudSection.Nav] = navRt;
            // 바닥을 화물 패널·드론 표시와 같은 선(M)에 맞춘다
            HbUI.Place(navRt, HbUI.BC, HbUI.BC, new Vector2(0f, M), new Vector2(10f, NodeH + 14f));
        }

        /// <summary>
        /// 행성 이동 바. 숫자 키(1, 2, 3…)가 칸마다 표시됩니다.
        /// currentIndex 는 지금 있는 행성. 잠긴 행성은 자물쇠와 LockedName 으로 표시됩니다.
        /// </summary>
        public static void SetPlanets(HbPlanet[] planets, int currentIndex)
        {
            Ensure();
            int n = planets == null ? 0 : planets.Length;
            if (SamePlanets(planets, currentIndex)) return;
            navCurrent = currentIndex;
            navCache = new HbPlanet[n];
            if (n > 0) Array.Copy(planets, navCache, n);
            navWidth = CanvasWidth();

            HbUI.Clear(navRt);
            if (n == 0) return;
            // 칸 폭: 16:10처럼 가로가 짧은 화면에서는 화물·드론 표시와 24px 이상 떨어지게 칸을 줄인다 (최소 NodeMinW)
            float maxBack = navWidth - 2f * NavSideClear;
            float nodeW = Mathf.Clamp(Mathf.Floor((maxBack - 20f - (n - 1) * NodeGap) / n), NodeMinW, NodeW);
            float total = n * nodeW + (n - 1) * NodeGap;
            // 4:3처럼 더 좁아 가운데에 두면 최소 칸 폭으로도 드론 표시와 겹칠 때: 오른쪽 아래 조작 요약 앞까지 쓸 수 있게 바를 오른쪽으로 민다
            float shift = 0f;
            if (total + 20f > maxBack)
            {
                float rightClear = M + legendW + 24f;
                float room = navWidth - NavSideClear - rightClear;
                nodeW = Mathf.Clamp(Mathf.Floor((room - 20f - (n - 1) * NodeGap) / n), NodeMinW, NodeW);
                total = n * nodeW + (n - 1) * NodeGap;
                float half = (total + 20f) * 0.5f;
                shift = Mathf.Max(0f, half - (navWidth * 0.5f - NavSideClear));
                shift = Mathf.Min(shift, Mathf.Max(0f, navWidth * 0.5f - rightClear - half));
            }
            navRt.anchoredPosition = new Vector2(shift, M);
            var back = HbUI.Panel("back", navRt);
            HbUI.Place(back.rt, HbUI.BC, HbUI.BC, Vector2.zero, new Vector2(total + 20f, NodeH + 14f));
            back.fill.color = HbUI.A(HbTheme.PanelFill, 0.7f);
            back.line.color = HbUI.A(HbTheme.Line, 0.22f);

            bool hintShown = false;
            for (int i = 0; i < n; i++)
            {
                bool cur = i == currentIndex;
                bool unlocked = planets[i].unlocked;
                float x = -total * 0.5f + i * (nodeW + NodeGap) + nodeW * 0.5f;
                var node = HbUI.Rect("planet" + i, navRt);
                HbUI.Place(node, HbUI.BC, HbUI.BC, new Vector2(x, 7f), new Vector2(nodeW, NodeH));
                if (cur)
                {
                    HbUI.Fill(HbUI.Img("fill", node, HbSprites.ChamferFill, HbUI.A(HbTheme.Gold, 0.16f)).rectTransform);
                    HbUI.Fill(HbUI.Img("line", node, HbSprites.ChamferLine, HbTheme.Gold).rectTransform);
                }
                else if (unlocked)
                {
                    HbUI.Fill(HbUI.Img("line", node, HbSprites.ChamferLine, HbUI.A(HbTheme.Line, 0.3f)).rectTransform);
                }

                if (unlocked)
                {
                    float kw;
                    var key = HbUI.KeyCap(node, (i + 1).ToString(), 30f, out kw, !cur);   // 키 글자 17px (예전 26 높이는 15px)
                    HbUI.Place(key, HbUI.ML, HbUI.ML, new Vector2(10f, 0f), new Vector2(kw, 30f));
                }
                else
                {
                    var lockIcon = HbUI.Img("lock", node, HbSprites.IconLock, HbTheme.TextMuted);
                    HbUI.Place(lockIcon.rectTransform, HbUI.ML, HbUI.ML, new Vector2(13f, 0f), new Vector2(24f, 24f));
                }

                var name = HbUI.Label("name", node, unlocked ? planets[i].name : LockedName, HbTheme.SizeSmall,
                    cur ? HbTheme.Gold : unlocked ? HbTheme.Text : HbTheme.TextMuted, TextAnchor.MiddleLeft, cur);
                HbUI.Place(name.rectTransform, HbUI.ML, HbUI.ML, new Vector2(48f, 0f), new Vector2(nodeW - 52f, 28f));

                if (!unlocked && !hintShown && !string.IsNullOrEmpty(planets[i].lockHint))
                {
                    hintShown = true;
                    // 밝은 땅 위에서도 읽히게 한 단계 큰 글자 + 그림자 (예전 18px 흐린 글자는 바닥색에 묻혔다).
                    // 바 테두리(칸 위 7px) 바깥으로 8px 더 띄운다: 예전에는 칸 위 4px에 붙어 글자 아래가 바 테두리를 밟았다
                    var hint = HbUI.Label("hint", node, planets[i].lockHint, HbTheme.SizeSmall, HbTheme.TextDim, TextAnchor.MiddleCenter);
                    hint.horizontalOverflow = HorizontalWrapMode.Overflow;
                    HbUI.Place(hint.rectTransform, HbUI.TC, HbUI.BC, new Vector2(0f, 7f + 8f), new Vector2(320f, 26f));
                }
            }
        }

        // ══ 상황별 키 안내 (행성 이동 위) ═════════════════════

        // 행성 이동 바(높이 NodeH + 14) 위의 잠금 안내 한 줄(약 34px)과 겹치지 않게 그 위에 둔다
        const float PromptY = M + NodeH + 72f;
        static RectTransform promptRt;
        static CanvasGroup promptGroup;
        static HbKeyHint[] promptCache = new HbKeyHint[0];

        static void BuildPrompts()
        {
            promptRt = HbUI.Rect("prompts", root);
            sections[(int)HbHudSection.Prompts] = promptRt;
            HbUI.Place(promptRt, HbUI.BC, HbUI.BC, new Vector2(0f, PromptY), new Vector2(10f, 44f));
            promptGroup = promptRt.gameObject.AddComponent<CanvasGroup>();
            promptGroup.alpha = 0f;
            promptGroup.blocksRaycasts = false;
        }

        /// <summary>
        /// 지금 할 수 있는 행동만 보여 주는 키 안내. 예: HbHud.SetPrompts(new HbKeyHint("Space", "채굴"));
        /// 인자 없이 부르면 사라집니다.
        /// </summary>
        public static void SetPrompts(params HbKeyHint[] hints)
        {
            Ensure();
            if (SameHints(hints, promptCache)) return;
            promptCache = CopyHints(hints);
            if (hints == null || hints.Length == 0)
            {
                HbUI.Fade(promptGroup, 0f, 0.22f);
                return;
            }

            HbUI.Clear(promptRt);
            const float keyH = 34f, gapKeyLabel = 10f, gapItems = 34f;
            var keys = new RectTransform[hints.Length];
            var labels = new Text[hints.Length];
            var keyW = new float[hints.Length];
            var labelW = new float[hints.Length];
            float total = 0f;
            for (int i = 0; i < hints.Length; i++)
            {
                keys[i] = HbUI.KeyCap(promptRt, hints[i].key, keyH, out keyW[i]);
                labels[i] = HbUI.Label("label", promptRt, hints[i].label, HbTheme.SizeBody, HbTheme.Text);
                labelW[i] = Mathf.Ceil(labels[i].preferredWidth);
                total += keyW[i] + gapKeyLabel + labelW[i];
                if (i > 0) total += gapItems;
            }
            var back = HbUI.Img("back", promptRt, HbSprites.GradH, new Color(0f, 0f, 0f, 0.6f));
            back.transform.SetAsFirstSibling();
            HbUI.Place(back.rectTransform, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(total + 320f, 58f));

            float x = -total * 0.5f;
            for (int i = 0; i < hints.Length; i++)
            {
                HbUI.Place(keys[i], HbUI.MC, HbUI.ML, new Vector2(x, 0f), new Vector2(keyW[i], keyH));
                x += keyW[i] + gapKeyLabel;
                HbUI.Place(labels[i].rectTransform, HbUI.MC, HbUI.ML, new Vector2(x, 0f), new Vector2(labelW[i] + 4f, 32f));
                x += labelW[i] + gapItems;
            }

            HbUI.Fade(promptGroup, 1f, 0.18f);
            HbTween.KillOwner(promptRt);
            HbTween.Run(0.22f, k => promptRt.anchoredPosition = new Vector2(0f, PromptY - 10f * (1f - k)),
                null, HbEase.OutCubic, 0f, promptRt);
        }

        // ══ 조작 요약 (오른쪽 아래) ═══════════════════════════

        static RectTransform legendRt;
        static HbKeyHint[] legendCache = new HbKeyHint[0];
        static float legendW;   // 조작 요약 바탕 폭 (행성 이동 바가 좁은 화면에서 오른쪽으로 밀릴 때 이 앞까지만 간다)

        static void BuildLegend()
        {
            legendRt = HbUI.Rect("legend", root);
            sections[(int)HbHudSection.Legend] = legendRt;
            HbUI.Place(legendRt, HbUI.BR, HbUI.BR, new Vector2(-M, M), new Vector2(10f, 10f));
        }

        /// <summary>항상 보이는 흐린 조작 요약. 예: SetLegend(new HbKeyHint("E", "스캔"), new HbKeyHint("B", "기지 건설"))</summary>
        public static void SetLegend(params HbKeyHint[] hints)
        {
            Ensure();
            if (SameHints(hints, legendCache)) return;
            legendCache = CopyHints(hints);
            HbUI.Clear(legendRt);
            legendW = 0f;
            navCache = null;   // 행성 이동 바가 비켜 설 자리가 바뀌었다: 다음 SetPlanets에서 다시 맞춘다
            if (hints == null || hints.Length == 0) return;

            const float rowH = 34f, keyH = 26f;
            // 반투명 바탕: 밝은 땅(얼음·암석) 위에서 흐린 글자가 묻혀 읽기 어려웠다
            var back = HbUI.Img("back", legendRt, null, HbUI.A(HbTheme.PanelFill, 0.62f));
            back.raycastTarget = false;
            var labels = new Text[hints.Length];
            float maxLabel = 0f;
            for (int i = 0; i < hints.Length; i++)
            {
                labels[i] = HbUI.Label("label", legendRt, hints[i].label, HbTheme.SizeSmall, HbTheme.TextDim);
                maxLabel = Mathf.Max(maxLabel, Mathf.Ceil(labels[i].preferredWidth));
            }
            float maxKey = 0f;
            for (int i = 0; i < hints.Length; i++)
            {
                float y = (hints.Length - 1 - i) * rowH;
                HbUI.Place(labels[i].rectTransform, HbUI.BR, HbUI.BR, new Vector2(0f, y), new Vector2(maxLabel, 28f));
                float kw;
                var key = HbUI.KeyCap(legendRt, hints[i].key, keyH, out kw, true);
                HbUI.Place(key, HbUI.BR, HbUI.BR, new Vector2(-(maxLabel + 10f), y + 1f), new Vector2(kw, keyH));
                maxKey = Mathf.Max(maxKey, kw);
            }
            HbUI.Place(back.rectTransform, HbUI.BR, HbUI.BR, new Vector2(10f, -8f),
                       new Vector2(maxLabel + maxKey + 40f, hints.Length * rowH + 10f));
            legendW = maxLabel + maxKey + 30f;
        }

        // 매 프레임 불려도 쓰레기를 만들지 않도록, 문자열을 합치지 않고 항목끼리 비교합니다.
        static bool SameHints(HbKeyHint[] a, HbKeyHint[] cache)
        {
            int n = a == null ? 0 : a.Length;
            if (cache.Length != n) return false;
            for (int i = 0; i < n; i++)
                if (a[i].key != cache[i].key || a[i].label != cache[i].label) return false;
            return true;
        }

        static HbKeyHint[] CopyHints(HbKeyHint[] a)
        {
            int n = a == null ? 0 : a.Length;
            var c = new HbKeyHint[n];
            if (n > 0) Array.Copy(a, c, n);
            return c;
        }

        // ══ 재해 한 줄 (목표 패널 바로 아래) ══════════════════

        static RectTransform hazardRt;
        static CanvasGroup hazardGroup;
        static HbPanel hazardPanel;
        static Image hazardBar;
        static Text hazardText;
        static string hzName, hzTime, hzTip;
        static bool hzOngoing, hzSafe, hzOn;
        const float HazardTextX = 26f;
        // 작은 경고 반짝임 (PulseHazard): 남은 시간·주기·번쩍임 끔
        static float hzPulseT = -1f, hzPulseDur, hzPulsePeriod = 1.1f;
        static bool hzPulseCalm;
        static Color hzHead = HbTheme.Warn;

        static void BuildHazard()
        {
            hazardPanel = HbUI.Panel("hazard", root, false, true);   // glow: 작은 경고 반짝임 (PulseHazard)
            hazardRt = hazardPanel.rt;
            HbUI.Place(hazardRt, HbUI.TL, HbUI.TL, new Vector2(M, -M - ObjHead - 16f), new Vector2(ObjW, 48f));
            hazardGroup = hazardPanel.group;
            hazardGroup.alpha = 0f;
            hazardBar = HbUI.Img("accent", hazardRt, HbSprites.White, HbTheme.Warn);
            var brt = hazardBar.rectTransform;
            brt.anchorMin = new Vector2(0f, 0f); brt.anchorMax = new Vector2(0f, 1f); brt.pivot = new Vector2(0f, 0.5f);
            brt.offsetMin = new Vector2(8f, 8f); brt.offsetMax = new Vector2(12f, -8f);
            hazardText = HbUI.Label("text", hazardRt, "", HbTheme.SizeBody, HbTheme.Text);
            hazardText.horizontalOverflow = HorizontalWrapMode.Wrap;
            HbUI.Place(hazardText.rectTransform, HbUI.ML, HbUI.ML, new Vector2(HazardTextX, 0f), new Vector2(ObjW - HazardTextX - P, 32f));
        }

        /// <summary>
        /// 재해 상태 한 줄. 예: SetHazard("유성우", "곧 시작 8초", "붉은 원 밖으로 피하세요", false, false)
        /// ongoing: 진행 중이면 빨강, 경고 중이면 주황. safe: 안전 구역이면 안내를 초록으로.
        /// 바뀐 때만 다시 그리므로 매 프레임 불러도 됩니다.
        /// </summary>
        public static void SetHazard(string name, string time, string tip, bool ongoing, bool safe = false)
        {
            Ensure();
            if (!hzOn)
            {
                hzOn = true;
                HbUI.Fade(hazardGroup, 1f, HbUI.FadeInTime);
                PlaceHazard();
            }
            if (name == hzName && time == hzTime && tip == hzTip && ongoing == hzOngoing && safe == hzSafe) return;
            bool kindChanged = name != hzName || ongoing != hzOngoing;
            hzName = name; hzTime = time; hzTip = tip; hzOngoing = ongoing; hzSafe = safe;

            Color head = ongoing ? HbTheme.Danger : HbTheme.Warn;
            hzHead = head;
            hazardBar.color = head;
            if (hzPulseT < 0f) hazardPanel.line.color = HbUI.A(head, 0.55f);   // 반짝이는 동안은 TickHazardPulse가 칠한다
            string s = "<b><color=#" + ColorUtility.ToHtmlStringRGB(head) + ">" + (name ?? "") + "</color></b>";
            if (!string.IsNullOrEmpty(time)) s += "  " + time;
            if (!string.IsNullOrEmpty(tip))
                s += "  <color=#" + ColorUtility.ToHtmlStringRGB(safe ? HbTheme.Good : HbTheme.TextDim) + ">· " + tip + "</color>";
            hazardText.text = s;

            // 긴 안내는 두 줄로 접고 패널 높이를 맞춘다
            float textW = ObjW - HazardTextX - P;
            float h = Mathf.Max(32f, Mathf.Ceil(hazardText.preferredHeight));
            hazardText.rectTransform.sizeDelta = new Vector2(textW, h);
            hazardRt.sizeDelta = new Vector2(ObjW, Mathf.Max(48f, h + 16f));
            if (kindChanged) HbUI.Punch(hazardBar.transform, 0.3f, 0.3f);
        }

        /// <summary>
        /// 재해 줄을 느리게 반짝여 눈에 띄게 합니다 (경고음이 날 때). times번, period초마다 한 번 밝아졌다 돌아온다.
        /// calm: 번쩍임을 끈 설정이면 반짝이지 않고 그동안 색만 강조합니다. 1초에 한 번보다 빠르게 반짝이지 않습니다.
        /// </summary>
        public static void PulseHazard(int times = 3, float period = 1.1f, bool calm = false)
        {
            Ensure();
            hzPulsePeriod = Mathf.Clamp(period, 0.8f, 2f);
            hzPulseDur = Mathf.Max(1, times) * hzPulsePeriod;
            hzPulseT = 0f;
            hzPulseCalm = calm;
        }

        static void TickHazardPulse(float dt)
        {
            if (hazardPanel == null) { hzPulseT = -1f; return; }
            hzPulseT += dt;
            bool end = hzPulseT >= hzPulseDur || !hzOn;
            // 0 → 1 → 0을 부드럽게 (코사인). 번쩍임 끔: 그동안 고르게 0.6
            float s = end ? 0f : hzPulseCalm ? 0.6f : 0.5f - 0.5f * Mathf.Cos(hzPulseT / hzPulsePeriod * Mathf.PI * 2f);
            if (hazardPanel.glow != null) hazardPanel.glow.color = HbUI.A(hzHead, (hzPulseCalm ? 0.35f : 0.6f) * s);
            hazardPanel.line.color = HbUI.A(Color.Lerp(hzHead, Color.white, 0.35f * s), 0.55f + 0.45f * s);
            if (hazardPanel.fill != null) hazardPanel.fill.color = Color.Lerp(HbTheme.PanelFill, HbUI.A(hzHead * 0.45f, HbTheme.PanelFill.a), 0.5f * s);
            hazardText.color = Color.Lerp(HbTheme.Text, Color.Lerp(HbTheme.Text, hzHead, 0.6f), s);
            hazardRt.localScale = Vector3.one * (hzPulseCalm ? 1f : 1f + 0.035f * s);
            if (end) { hzPulseT = -1f; hazardRt.localScale = Vector3.one; }
        }

        /// <summary>재해 줄을 서서히 내립니다.</summary>
        public static void HideHazard()
        {
            if (!hzOn) return;
            hzOn = false;
            hzName = hzTime = hzTip = null;
            if (hazardGroup != null) HbUI.Fade(hazardGroup, 0f, HbUI.FadeOutTime);
        }

        // 목표 패널의 높이가 바뀌어도 늘 그 바로 아래(8px 간격)에 붙는다
        static void PlaceHazard()
        {
            if (hazardRt == null) return;
            float y = M;
            var obj = sections[(int)HbHudSection.Objective];
            if (obj != null && obj.gameObject.activeSelf) y += obj.sizeDelta.y + 8f;
            hazardRt.anchoredPosition = new Vector2(M, -y);
        }

        // ══ 공통 ══════════════════════════════════════════════

        static void Tick(float dt)
        {
            if (canvas == null) return;
            if (hzOn) PlaceHazard();
            if (hzPulseT >= 0f) TickHazardPulse(dt);
            // 다리가 값 글자를 게임 표기(Balance.Format)로 바로 바꾼 프레임: 폭을 다시 나눈다 (상태 문구와 겹치지 않게)
            if (cargoValue != null && !ReferenceEquals(cargoValue.text, cargoLaid)) LayoutCargo();
            if (cargoFull && cargoPanel != null && cargoPanel.glow != null)
            {
                float a = 0.3f + 0.25f * Mathf.Sin(HbRuntime.Now * 6f);
                cargoPanel.glow.color = HbUI.A(HbTheme.Danger, a);
            }
            if (fuelReady && fuelCaption != null)
            {
                float a = 0.75f + 0.25f * Mathf.Sin(HbRuntime.Now * 4f);
                fuelCaption.color = HbUI.A(HbTheme.Gold, a);
            }
        }

        static void ClearState()
        {
            rows.Clear();
            objTitleStr = null; objRowCount = -1; objW = ObjW;
            fuelVal = -1f; fuelPctShown = -1; fuelReady = false;
            cargoCur = -1; cargoMax = -1; cargoFull = false; cargoNear = false; cargoLaid = null;
            navCache = null; navCurrent = int.MinValue;
            promptCache = new HbKeyHint[0]; legendCache = new HbKeyHint[0]; legendW = 0f;
            hzName = hzTime = hzTip = null; hzOngoing = false; hzSafe = false; hzOn = false; hzPulseT = -1f;
            for (int i = 0; i < sections.Length; i++) sections[i] = null;
        }

        internal static void ResetStatics()
        {
            canvas = null; root = null; overlay = null; fxLayer = null; rootGroup = null;
            built = false;
            FuelMilestone = null;
            CargoBecameFull = null;
            ClearState();
        }
    }
}
