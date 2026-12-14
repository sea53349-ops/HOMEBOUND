using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>강화 창의 한 줄.</summary>
    public struct HbUpgradeItem
    {
        public string name;
        /// <summary>선택했을 때 아래에 보여 줄 설명. (예: "탐사선 이동 속도 +10%")</summary>
        public string description;
        /// <summary>묶음 이름. 앞 줄과 다르면 소제목이 들어갑니다. (예: "탐사선", "탐사기지")</summary>
        public string group;
        public int level;
        /// <summary>최대 레벨. 0 이하면 표시하지 않습니다.</summary>
        public int maxLevel;
        public long cost;
        /// <summary>값을 치르는 광물 번호(0~3). 아이콘과 색이 정해집니다.</summary>
        public int costOre;
        /// <summary>지금 살 수 있는가.</summary>
        public bool affordable;
        /// <summary>잠겨 있는가. 잠긴 줄은 흐리게 나오고 lockNote 를 보여 줍니다.</summary>
        public bool locked;
        public string lockNote;

        public HbUpgradeItem(string name, string group, int level, int maxLevel, long cost, int costOre, bool affordable, string description = null)
        {
            this.name = name; this.group = group; this.level = level; this.maxLevel = maxLevel;
            this.cost = cost; this.costOre = costOre; this.affordable = affordable; this.description = description;
            locked = false; lockNote = null;
        }

        /// <summary>잠긴 줄을 만듭니다. 예: HbUpgradeItem.Locked("심층 스캐너", "탐사선", "스캐너 Lv 4 에서 열림")</summary>
        public static HbUpgradeItem Locked(string name, string group, string lockNote)
        {
            var it = new HbUpgradeItem(name, group, 0, 0, 0, 0, false);
            it.locked = true; it.lockNote = lockNote;
            return it;
        }
    }

    /// <summary>
    /// 강화 창. 화면 오른쪽에 뜨고, ↑↓(또는 휠)로 고르고 Enter 로 삽니다.
    /// 채굴과 겹치지 않도록 Space 는 받지 않습니다.
    ///
    ///   HbUpgradePanel.Show(items, index => { /* index 번 강화를 실제로 구매 */ });
    ///   HbUpgradePanel.SetItems(items);   // 값이 바뀌었을 때 (선택은 유지)
    ///   HbUpgradePanel.Hide();
    ///
    /// 살 수 없는 줄에서 Enter 를 누르면 거절 소리만 나고 onBuy 는 불리지 않습니다.
    /// </summary>
    public static class HbUpgradePanel
    {
        public static string Title = "강화";
        public static string HintSelect = "고르기";
        public static string HintBuy = "강화";
        public static string MaxedText = "최대";
        /// <summary>false 면 키보드와 휠을 직접 읽지 않습니다. MoveSelection / Confirm 을 원본 입력 코드에서 부르세요.</summary>
        public static bool HandleInput = true;
        public static float Width = 520f;

        /// <summary>광물 번호별 색. 아이콘 그림이 없을 때 마름모에 입힙니다.</summary>
        public static Color[] OreColors =
        {
            new Color32(72, 170, 255, 255), new Color32(255, 200, 64, 255),
            new Color32(178, 120, 255, 255), new Color32(255, 120, 70, 255)
        };

        const float HeadH = 74f, GroupH = 34f, RowGap = 6f;
        // 아래 설명 칸의 높이. 글자 크기 '크게'에서는 세 줄 설명(설명 + 효과)이 패널 아래로 넘치지 않게 넓힙니다(줄 높이는 그만큼 줄어듭니다).
        static float FootH { get { return HbTheme.FontScale > 1f ? 128f : 78f; } }

        sealed class Row
        {
            public RectTransform rt;
            public HbPanel panel;
            public Text cost;
            public bool buyable;
            public float sel;
        }

        static readonly Sprite[] oreIcons = new Sprite[4];
        static Canvas canvas;
        static CanvasGroup group;
        static RectTransform panelRt, content;
        static Text foot;
        static readonly List<Row> rows = new List<Row>();
        static HbUpgradeItem[] items;
        static Action<int> onBuy;
        static int selected;
        static bool visible;
        static int showFrame = -1;

        public static bool IsVisible { get { return visible; } }
        public static int Selected { get { return selected; } }
        public static int Count { get { return items == null ? 0 : items.Length; } }

        /// <summary>광물 아이콘 그림을 넣습니다. (예: Art/UI/ore_icon_0.png)</summary>
        public static void SetOreIcon(int index, Sprite sprite)
        {
            if (index >= 0 && index < oreIcons.Length) oreIcons[index] = sprite;
        }

        public static void Show(HbUpgradeItem[] list, Action<int> buy)
        {
            onBuy = buy;
            if (canvas == null)
            {
                canvas = HbUI.CreateCanvas("HbUpgradeCanvas", HbTheme.HudSortingOrder + 1);
                var root = HbUI.Rect("upgrade", canvas.transform);
                HbUI.Fill(root);
                group = root.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                group.alpha = 0f;
                var panel = HbUI.Panel("panel", root, true, false);
                panelRt = panel.rt;
                content = HbUI.Rect("content", panelRt);
                HbUI.Fill(content);
                selected = 0;
            }
            if (!visible)
            {
                visible = true;
                showFrame = Time.frameCount;
                HbUI.Fade(group, 1f, 0.2f);
                RectTransform p = panelRt;
                HbTween.Run(0.28f, k => { if (p != null) p.anchoredPosition = new Vector2(-HbTheme.Margin + 40f * (1f - k), 6f); },
                    null, HbEase.OutCubic, 0f, p);
            }
            SetItems(list);
            HbRuntime.AddTicker(Tick);
        }

        /// <summary>목록을 새 값으로 다시 그립니다. 선택한 줄은 그대로 둡니다. 값이 바뀐 때에만 부르세요.</summary>
        public static void SetItems(HbUpgradeItem[] list)
        {
            items = list ?? new HbUpgradeItem[0];
            if (canvas == null) return;
            int n = items.Length;
            selected = n == 0 ? 0 : Mathf.Clamp(selected, 0, n - 1);

            HbUI.Clear(content);
            rows.Clear();

            int groups = 0;
            string last = null;
            for (int i = 0; i < n; i++)
                if (!string.IsNullOrEmpty(items[i].group) && items[i].group != last) { groups++; last = items[i].group; }

            // 줄이 많으면 화면에 들어가도록 줄 높이를 줄입니다.
            float avail = HbTheme.ReferenceResolution.y - 2f * HbTheme.Margin - 190f; // 위의 광물 표시와 아래의 키 안내를 가리지 않도록
            float rowH = n > 0 ? Mathf.Clamp((avail - HeadH - FootH - groups * GroupH) / n - RowGap, 40f, 56f) : 56f;
            float height = HeadH + groups * GroupH + n * (rowH + RowGap) + FootH;
            HbUI.Place(panelRt, HbUI.MR, HbUI.MR, new Vector2(-HbTheme.Margin, 6f), new Vector2(Width, height));

            var title = HbUI.Label("title", content, Title, HbTheme.SizeTitle, HbTheme.Text, TextAnchor.MiddleLeft, true);
            HbUI.Place(title.rectTransform, HbUI.TL, HbUI.TL, new Vector2(HbTheme.Pad + 4f, -18f), new Vector2(160f, 36f));

            // 오른쪽 위 키 안내: [↑↓] 고르기  [Enter] 강화
            float hx = -HbTheme.Pad;
            hx = HintRight(HintBuy, "Enter", hx) - 18f;
            HintRight(HintSelect, "↑↓", hx);

            float y = -HeadH;
            last = null;
            for (int i = 0; i < n; i++)
            {
                HbUpgradeItem it = items[i];
                if (!string.IsNullOrEmpty(it.group) && it.group != last)
                {
                    last = it.group;
                    var g = HbUI.Label("group", content, it.group, HbTheme.SizeSmall, HbTheme.Gold, TextAnchor.MiddleLeft, true);
                    HbUI.Place(g.rectTransform, HbUI.TL, HbUI.TL, new Vector2(HbTheme.Pad + 4f, y - 4f), new Vector2(300f, GroupH - 8f));
                    y -= GroupH;
                }
                rows.Add(BuildRow(i, it, y, rowH));
                y -= rowH + RowGap;
            }

            foot = HbUI.Label("foot", content, "", HbTheme.SizeSmall, HbTheme.TextDim, TextAnchor.UpperLeft);
            foot.horizontalOverflow = HorizontalWrapMode.Wrap;
            HbUI.Place(foot.rectTransform, HbUI.BL, HbUI.BL, new Vector2(HbTheme.Pad + 4f, 14f), new Vector2(Width - 2f * HbTheme.Pad - 8f, FootH - 26f));

            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].sel = i == selected ? 1f : 0f;
                Apply(rows[i]);
            }
            RefreshFoot();
        }

        static float HintRight(string label, string key, float right)
        {
            var t = HbUI.Label("hint", content, label, HbTheme.SizeSmall, HbTheme.TextDim, TextAnchor.MiddleRight);
            float w = Mathf.Ceil(t.preferredWidth);
            HbUI.Place(t.rectTransform, HbUI.TR, HbUI.MR, new Vector2(right, -36f), new Vector2(w + 4f, 28f));
            right -= w + 10f;
            float kw;
            var k = HbUI.KeyCap(content, key, 28f, out kw);
            HbUI.Place(k, HbUI.TR, HbUI.MR, new Vector2(right, -36f), new Vector2(kw, 28f));
            return right - kw;
        }

        static Row BuildRow(int index, HbUpgradeItem it, float y, float rowH)
        {
            var r = new Row();
            r.panel = HbUI.Panel("row" + index, content, false, true);
            r.rt = r.panel.rt;
            float w = Width - 2f * HbTheme.Pad;
            HbUI.Place(r.rt, HbUI.TC, HbUI.TC, new Vector2(0f, y), new Vector2(w, rowH));

            bool maxed = !it.locked && it.maxLevel > 0 && it.level >= it.maxLevel;
            r.buyable = !it.locked && !maxed && it.affordable;

            float nameX = 16f;
            if (it.locked)
            {
                var lk = HbUI.Img("lock", r.rt, HbSprites.IconLock, HbTheme.TextMuted);
                HbUI.Place(lk.rectTransform, HbUI.ML, HbUI.MC, new Vector2(26f, 0f), new Vector2(20f, 20f));
                nameX = 46f;
            }
            var name = HbUI.Label("name", r.rt, it.name, HbTheme.SizeBody, it.locked ? HbTheme.TextDim : HbTheme.Text, TextAnchor.MiddleLeft, true);
            float nw = Mathf.Ceil(name.preferredWidth);
            HbUI.Place(name.rectTransform, HbUI.ML, HbUI.ML, new Vector2(nameX, 2f), new Vector2(nw + 4f, 30f));

            if (it.locked)
            {
                var note = HbUI.Label("note", r.rt, it.lockNote ?? "", HbTheme.SizeSmall, HbTheme.TextMuted, TextAnchor.MiddleRight);
                HbUI.Place(note.rectTransform, HbUI.MR, HbUI.MR, new Vector2(-16f, 0f), new Vector2(w - nameX - nw - 40f, 28f));
                r.panel.group.alpha = 0.6f;
                return r;
            }

            string lv = it.maxLevel > 0 ? "Lv " + it.level + " / " + it.maxLevel : "Lv " + it.level;
            var level = HbUI.Label("level", r.rt, lv, HbTheme.SizeSmall, HbTheme.TextDim);
            HbUI.Place(level.rectTransform, HbUI.ML, HbUI.ML, new Vector2(nameX + nw + 14f, 1f), new Vector2(130f, 26f));

            if (maxed)
            {
                r.cost = HbUI.Label("cost", r.rt, MaxedText, HbTheme.SizeBody, HbTheme.Gold, TextAnchor.MiddleRight, true);
                HbUI.Place(r.cost.rectTransform, HbUI.MR, HbUI.MR, new Vector2(-16f, 1f), new Vector2(120f, 30f));
            }
            else
            {
                Color oc = OreColors[Mathf.Clamp(it.costOre, 0, OreColors.Length - 1)];
                r.cost = HbUI.Label("cost", r.rt, HbUI.Num(it.cost), HbTheme.SizeHeading,
                    it.affordable ? HbTheme.Text : HbTheme.Danger, TextAnchor.MiddleRight, true);
                float cw = Mathf.Ceil(r.cost.preferredWidth);
                HbUI.Place(r.cost.rectTransform, HbUI.MR, HbUI.MR, new Vector2(-16f, 1f), new Vector2(cw + 4f, 32f));
                Sprite icon = it.costOre >= 0 && it.costOre < oreIcons.Length ? oreIcons[it.costOre] : null;
                var ic = HbUI.Img("ore", r.rt, icon != null ? icon : HbSprites.IconDiamond, icon != null ? Color.white : oc);
                ic.preserveAspect = true;
                HbUI.Place(ic.rectTransform, HbUI.MR, HbUI.MC, new Vector2(-16f - cw - 20f, 1f), new Vector2(26f, 26f));
                if (!it.affordable) ic.color = HbUI.A(ic.color, 0.55f);
            }

            // 줄 아래의 가는 레벨 막대
            if (it.maxLevel > 0)
            {
                var bar = HbUI.Bar("bar", r.rt, maxed ? HbTheme.Gold : HbTheme.Accent, false);
                bar.rt.anchorMin = new Vector2(0f, 0f); bar.rt.anchorMax = new Vector2(1f, 0f); bar.rt.pivot = new Vector2(0.5f, 0f);
                bar.rt.anchoredPosition = new Vector2(0f, 4f); bar.rt.sizeDelta = new Vector2(-32f, 3f);
                bar.Set(Mathf.Clamp01(it.level / (float)it.maxLevel), false);
            }
            return r;
        }

        static void RefreshFoot()
        {
            if (foot == null) return;
            if (items == null || items.Length == 0) { foot.text = ""; return; }
            HbUpgradeItem it = items[selected];
            foot.text = it.locked ? (it.lockNote ?? "") : (it.description ?? "");
        }

        public static void Hide()
        {
            if (canvas == null) return;
            visible = false;
            HbUI.Fade(group, 0f, HbUI.FadeOutTime);
        }

        /// <summary>선택을 위(-1)나 아래(+1)로 옮깁니다. 끝에서 멈춥니다.</summary>
        public static void MoveSelection(int dir)
        {
            if (!visible || rows.Count == 0) return;
            int next = Mathf.Clamp(selected + dir, 0, rows.Count - 1);
            if (next == selected) return;
            selected = next;
            HbTheme.Sfx(HbSfx.Move);
            RefreshFoot();
        }

        /// <summary>선택한 강화를 삽니다. 살 수 없으면 거절 소리만 납니다.</summary>
        public static void Confirm()
        {
            if (!visible || rows.Count == 0) return;
            Row r = rows[selected];
            if (!r.buyable)
            {
                HbTheme.Sfx(HbSfx.Deny);
                if (r.cost != null) HbUI.Punch(r.cost.transform, 0.2f, 0.25f);
                return;
            }
            HbTheme.Sfx(HbSfx.Confirm);
            HbUI.Punch(r.rt, 0.04f, 0.25f);
            int index = selected;
            Action<int> cb = onBuy;
            if (cb != null) cb(index);
        }

        static void Tick(float dt)
        {
            if (canvas == null) return;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (visible && HandleInput && Time.frameCount != showFrame && !HbPause.IsVisible && !HbSettings.IsVisible)
            {
                if (Input.GetKeyDown(KeyCode.UpArrow)) MoveSelection(-1);
                if (Input.GetKeyDown(KeyCode.DownArrow)) MoveSelection(1);
                float wheel = Input.mouseScrollDelta.y;
                if (wheel > 0.01f) MoveSelection(-1);
                else if (wheel < -0.01f) MoveSelection(1);
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Confirm();
            }
#endif

            float lerp = 1f - Mathf.Exp(-dt * 16f);
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                float target = i == selected ? 1f : 0f;
                if (Mathf.Abs(r.sel - target) < 0.001f) continue;
                r.sel = Mathf.Lerp(r.sel, target, lerp);
                if (Mathf.Abs(r.sel - target) < 0.004f) r.sel = target;
                Apply(r);
            }
        }

        static void Apply(Row r)
        {
            float s = r.sel;
            r.panel.fill.color = Color.Lerp(HbUI.A(HbTheme.PanelFill, 0.55f), HbTheme.PanelFillActive, s);
            r.panel.line.color = Color.Lerp(HbUI.A(HbTheme.Line, 0.22f), HbTheme.Accent, s);
            if (r.panel.glow != null) r.panel.glow.color = HbUI.A(HbTheme.Accent, 0.35f * s);
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null; panelRt = null; content = null; foot = null;
            rows.Clear();
            items = null; onBuy = null;
            selected = 0; visible = false; showFrame = -1;
            HandleInput = true;
            Array.Clear(oreIcons, 0, oreIcons.Length);
        }
    }
}
