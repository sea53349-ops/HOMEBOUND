using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>일시정지 화면에서 고른 것.</summary>
    public enum HbPauseChoice { Resume, SaveAndQuit, QuitWithoutSaving }

    /// <summary>
    /// 일시정지 화면: 계속하기 / 설정 / 저장하고 타이틀로 / 저장하지 않고 종료 + 조작법 표.
    ///
    ///   HbPause.Show(choice =>
    ///   {
    ///       if (choice == HbPauseChoice.SaveAndQuit) { /* 저장하고 타이틀로 */ }
    ///       else if (choice == HbPauseChoice.QuitWithoutSaving) { /* 종료 */ }
    ///   });
    ///
    /// "설정"은 이 화면이 직접 HbSettings 를 열었다가 돌아옵니다.
    /// "저장하지 않고 종료"는 한 번 누르면 경고가 뜨고, 한 번 더 눌러야 실행됩니다.
    /// Esc 를 누르면 계속하기와 같습니다. 열려 있는 동안 게임 시간을 멈춥니다(FreezeTime).
    /// </summary>
    public static class HbPause
    {
        public static string Title = "일시정지";
        public static string LabelResume = "계속하기";
        public static string LabelSettings = "설정";
        public static string LabelSave = "저장하고 타이틀로";
        public static string LabelQuit = "저장하지 않고 종료";
        public static string QuitWarning = "저장하지 않은 진행은 사라집니다 · 한 번 더 누르면 종료";
        public static string ControlsCaption = "조작법";

        /// <summary>true 면 열려 있는 동안 Time.timeScale 을 0으로 두고, 닫을 때 원래 값으로 돌립니다.</summary>
        public static bool FreezeTime = true;

        /// <summary>
        /// 아래에 보여 줄 조작법. 원본의 실제 조작에 맞게 바꾸세요.
        /// 화면의 다른 안내(상황별 안내, 강화 창)와 같은 키 이름을 써야 합니다.
        /// </summary>
        public static HbKeyHint[] Controls =
        {
            new HbKeyHint("WASD", "이동"),
            new HbKeyHint("마우스", "시점"),
            new HbKeyHint("좌클릭", "채굴 (길게)"),
            new HbKeyHint("E", "스캔"),
            new HbKeyHint("F", "화물 제출"),
            new HbKeyHint("B", "기지 건설"),
            new HbKeyHint("U", "강화 창 켜기/끄기"),
            new HbKeyHint("↑↓", "강화 고르기"),
            new HbKeyHint("Enter", "강화"),
            new HbKeyHint("1~5", "행성 이동"),
            new HbKeyHint("Esc", "일시정지")
        };

        const float PanelW = 560f, BtnW = 480f, BtnH = 66f, BtnGap = 12f;
        const int BtnCount = 4;

        sealed class Btn
        {
            public RectTransform rt;
            public HbPanel panel;
            public Text label, note;
            public float sel;
        }

        static Canvas canvas;
        static CanvasGroup group;
        static readonly List<Btn> buttons = new List<Btn>();
        static Action<HbPauseChoice> onChoice;
        static int selected;
        static bool visible, armed, inSettings;
        static int showFrame = -1;
        static float savedScale = 1f;
        static bool froze;
#if ENABLE_LEGACY_INPUT_MANAGER
        static Vector2 lastMouse;
#endif

        public static bool IsVisible { get { return visible; } }
        public static int Selected { get { return selected; } }
        /// <summary>"저장하지 않고 종료"를 한 번 눌러 경고가 떠 있는 상태인가.</summary>
        public static bool QuitArmed { get { return armed; } }

        public static void Show(Action<HbPauseChoice> chosen)
        {
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            buttons.Clear();
            onChoice = chosen;
            visible = true; armed = false; inSettings = false;
            selected = 0;
            showFrame = Time.frameCount;
            if (FreezeTime && !froze)
            {
                savedScale = Time.timeScale;
                Time.timeScale = 0f;
                froze = true;
            }

            canvas = HbUI.CreateCanvas("HbPauseCanvas", HbTheme.MenuSortingOrder + 10);
            var root = HbUI.Rect("pause", canvas.transform);
            HbUI.Fill(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;

            var dim = HbUI.Img("dim", root, HbSprites.White, new Color(0f, 0.01f, 0.03f, 0.62f));
            HbUI.Fill(dim.rectTransform);

            // 조작법 표 (아래)
            int n = Controls == null ? 0 : Controls.Length;
            int perCol = Mathf.Max(1, Mathf.CeilToInt(n / 3f));
            float rowH = Mathf.Max(40f, Mathf.Ceil(HbTheme.SizeBody * 1.6f));
            float ctrlH = n > 0 ? 62f + perCol * rowH + 14f : 0f;
            float CtrlW = 1160f;
            if (n > 0)
            {
                var cp = HbUI.Panel("controls", root, false, false);
                var cap = HbUI.Label("caption", cp.rt, ControlsCaption, HbTheme.SizeSmall, HbTheme.Gold, TextAnchor.MiddleLeft, true);
                HbUI.Place(cap.rectTransform, HbUI.TL, HbUI.TL, new Vector2(30f, -16f), new Vector2(300f, 26f));
                // 세 칸의 폭을 글에 맞춘다: 칸마다 가장 넓은 키 + 가장 긴 설명. (예전에는 칸 폭이 같아 긴 설명이 다음 칸의 키에 닿았다)
                var keys = new RectTransform[n];
                var kws = new float[n];
                var ctrlLabels = new Text[n];
                var keyColW = new float[3];
                var labColW = new float[3];
                for (int i = 0; i < n; i++)
                {
                    int col = Mathf.Min(2, i / perCol);
                    keys[i] = HbUI.KeyCap(cp.rt, Controls[i].key, 30f, out kws[i]);
                    ctrlLabels[i] = HbUI.Label("label", cp.rt, Controls[i].label, HbTheme.SizeBody, HbTheme.Text);
                    ctrlLabels[i].horizontalOverflow = HorizontalWrapMode.Overflow;
                    keyColW[col] = Mathf.Max(keyColW[col], Mathf.Max(kws[i], 60f));
                    labColW[col] = Mathf.Max(labColW[col], Mathf.Ceil(ctrlLabels[i].preferredWidth));
                }
                const float side = 30f, keyGap = 14f, colGap = 40f;
                float sum = 0f;
                for (int c = 0; c < 3; c++) sum += keyColW[c] + keyGap + labColW[c];
                CtrlW = Mathf.Max(CtrlW, side * 2f + sum + colGap * 2f);
                float extra = (CtrlW - side * 2f - sum - colGap * 2f) / 3f;   // 남는 폭은 세 칸에 나눠 준다
                HbUI.Place(cp.rt, HbUI.BC, HbUI.BC, new Vector2(0f, 48f), new Vector2(CtrlW, ctrlH));
                var colX = new float[3];
                colX[0] = side;
                for (int c = 1; c < 3; c++) colX[c] = colX[c - 1] + keyColW[c - 1] + keyGap + labColW[c - 1] + extra + colGap;
                for (int i = 0; i < n; i++)
                {
                    int col = Mathf.Min(2, i / perCol), row = i % perCol;
                    float x = colX[col], y = -62f - row * rowH;
                    HbUI.Place(keys[i], HbUI.TL, HbUI.ML, new Vector2(x, y), new Vector2(kws[i], 30f));
                    HbUI.Place(ctrlLabels[i].rectTransform, HbUI.TL, HbUI.ML, new Vector2(x + keyColW[col] + keyGap, y), new Vector2(labColW[col] + 4f, rowH - 4f));
                }
            }

            // 버튼 묶음 (가운데, 조작법 표 위)
            float panelH = 100f + BtnCount * (BtnH + BtnGap) + 22f;
            var panel = HbUI.Panel("panel", root, true, false);
            HbUI.Place(panel.rt, HbUI.MC, HbUI.MC, new Vector2(0f, ctrlH * 0.5f + 12f), new Vector2(PanelW, panelH));
            var title = HbUI.Label("title", panel.rt, Title, 40, HbTheme.Text, TextAnchor.MiddleCenter, true);
            HbUI.Place(title.rectTransform, HbUI.TC, HbUI.TC, new Vector2(0f, -26f), new Vector2(PanelW - 60f, 50f));

            string[] labels = { LabelResume, LabelSettings, LabelSave, LabelQuit };
            for (int i = 0; i < BtnCount; i++)
            {
                var b = new Btn();
                b.panel = HbUI.Panel("button" + i, panel.rt, false, true);
                b.rt = b.panel.rt;
                HbUI.Place(b.rt, HbUI.TC, HbUI.TC, new Vector2(0f, -100f - i * (BtnH + BtnGap)), new Vector2(BtnW, BtnH));
                b.label = HbUI.Label("label", b.rt, labels[i], 28, HbTheme.Text, TextAnchor.MiddleCenter, true);
                HbUI.Fill(b.label.rectTransform);
                if (i == BtnCount - 1)
                {
                    b.note = HbUI.Label("note", b.rt, "", HbTheme.SizeTiny, HbTheme.Warn, TextAnchor.MiddleCenter);
                    HbUI.Place(b.note.rectTransform, HbUI.BC, HbUI.BC, new Vector2(0f, 6f), new Vector2(BtnW - 20f, 20f));
                }
                buttons.Add(b);
            }

            buttons[selected].sel = 1f;
            for (int i = 0; i < buttons.Count; i++) Apply(buttons[i]);
            HbUI.Fade(group, 1f, 0.16f);
#if ENABLE_LEGACY_INPUT_MANAGER
            lastMouse = Input.mousePosition;
#endif
            HbRuntime.AddTicker(Tick);
        }

        /// <summary>화면을 닫고 게임 시간을 원래대로 돌립니다. 고른 것은 알리지 않습니다.</summary>
        public static void Hide()
        {
            if (froze)
            {
                Time.timeScale = savedScale;
                froze = false;
            }
            visible = false; armed = false; inSettings = false;
            if (canvas == null) return;
            Canvas c = canvas;
            canvas = null;
            HbUI.Fade(group, 0f, HbUI.FadeOutTime, () => { if (c != null) HbUI.Kill(c.gameObject); });
        }

        public static void MoveSelection(int dir)
        {
            if (!visible || inSettings) return;
            selected = (selected + dir + BtnCount) % BtnCount;
            Disarm();
            HbTheme.Sfx(HbSfx.Move);
        }

        public static void Confirm()
        {
            if (!visible || inSettings) return;
            switch (selected)
            {
                case 0:
                    Choose(HbPauseChoice.Resume);
                    break;
                case 1:
                    HbTheme.Sfx(HbSfx.Confirm);
                    inSettings = true;
                    if (group != null) group.alpha = 0.25f;
                    HbSettings.Show(() =>
                    {
                        inSettings = false;
                        showFrame = Time.frameCount; // 설정을 닫은 Esc 가 곧바로 "계속하기"가 되지 않도록
                        if (group != null) group.alpha = 1f;
                    });
                    break;
                case 2:
                    Choose(HbPauseChoice.SaveAndQuit);
                    break;
                default:
                    if (!armed)
                    {
                        armed = true;
                        HbTheme.Sfx(HbSfx.Deny);
                        Btn b = buttons[selected];
                        b.note.text = QuitWarning;
                        b.label.rectTransform.offsetMin = new Vector2(0f, 16f);
                        HbUI.Punch(b.rt, 0.04f, 0.25f);
                        Apply(b);
                    }
                    else Choose(HbPauseChoice.QuitWithoutSaving);
                    break;
            }
        }

        /// <summary>Esc 를 눌렀을 때: 계속하기.</summary>
        public static void Cancel()
        {
            if (!visible || inSettings) return;
            Choose(HbPauseChoice.Resume);
        }

        static void Disarm()
        {
            if (!armed) return;
            armed = false;
            Btn b = buttons[BtnCount - 1];
            b.note.text = "";
            b.label.rectTransform.offsetMin = Vector2.zero;
            Apply(b);
        }

        static void Choose(HbPauseChoice choice)
        {
            HbTheme.Sfx(HbSfx.Confirm);
            Action<HbPauseChoice> cb = onChoice;
            onChoice = null;
            Hide();
            if (cb != null) cb(choice);
        }

        static void Tick(float dt)
        {
            if (canvas == null || !visible) return;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (!inSettings && Time.frameCount != showFrame)
            {
                if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) MoveSelection(-1);
                if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) MoveSelection(1);
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { Confirm(); if (!visible) return; }
                else if (Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }

                Vector2 mouse = Input.mousePosition;
                bool moved = (mouse - lastMouse).sqrMagnitude > 1f;
                bool click = Input.GetMouseButtonDown(0);
                lastMouse = mouse;
                if ((moved || click) && !inSettings)
                {
                    for (int i = 0; i < buttons.Count; i++)
                    {
                        if (!RectTransformUtility.RectangleContainsScreenPoint(buttons[i].rt, mouse, canvas.worldCamera)) continue;
                        if (i != selected) { selected = i; Disarm(); HbTheme.Sfx(HbSfx.Move); }
                        if (click) { Confirm(); if (!visible) return; }
                        break;
                    }
                }
            }
#endif

            float lerp = 1f - Mathf.Exp(-dt * 16f);
            for (int i = 0; i < buttons.Count; i++)
            {
                Btn b = buttons[i];
                float target = i == selected ? 1f : 0f;
                if (Mathf.Abs(b.sel - target) < 0.001f) continue;
                b.sel = Mathf.Lerp(b.sel, target, lerp);
                if (Mathf.Abs(b.sel - target) < 0.004f) b.sel = target;
                Apply(b);
            }
        }

        static void Apply(Btn b)
        {
            float s = b.sel;
            bool danger = armed && b.note != null;
            Color hot = danger ? HbTheme.Warn : HbTheme.Accent;
            b.panel.fill.color = Color.Lerp(HbTheme.PanelFill, danger ? new Color(0.34f, 0.14f, 0.06f, 0.93f) : HbTheme.PanelFillActive, s);
            b.panel.line.color = Color.Lerp(HbUI.A(HbTheme.Line, HbTheme.LineAlpha), hot, s);
            if (b.panel.glow != null) b.panel.glow.color = HbUI.A(hot, 0.45f * s);
            float sc = 1f + 0.025f * s;
            b.rt.localScale = new Vector3(sc, sc, 1f);
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null;
            buttons.Clear();
            onChoice = null;
            selected = 0; visible = false; armed = false; inSettings = false;
            showFrame = -1; savedScale = 1f; froze = false;
            FreezeTime = true;
        }
    }
}
