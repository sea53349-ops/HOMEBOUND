using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// NOVA 대사 말풍선. 화면 왼쪽 아래(화물 위)에 뜨고, 글자 수에 맞춰 높이가 정해집니다.
    /// 가운데 창(강화·연구, HbHud.SetCenterWindow)이 떠 있으면 창 왼쪽 바깥으로 옮겨 초상화를 위에 얹은 세로 모양이 되고,
    /// 바깥 자리가 DockMinW보다 좁으면 창이 닫힐 때까지 말풍선을 숨기고 대사를 멈춰 둡니다 (목록·설명을 가리지 않게).
    /// 예: HbDialogue.Say("NOVA", "얼음 행성 항로가 열렸어요.");
    /// 여러 줄을 연달아 부르면 순서대로 보여 줍니다.
    /// 표정을 바꿔 말하려면: HbDialogue.SayMood("NOVA", "더 넣을 데가 없다니까요.", HbMood.Smug);
    /// </summary>
    public static class HbDialogue
    {
        /// <summary>초당 표시 글자 수.</summary>
        public static float CharsPerSecond = 38f;
        /// <summary>글자가 다 나온 뒤 머무는 기본 시간(초). 글자 수에 따라 조금 늘어납니다.</summary>
        public static float DefaultHold = 2.6f;
        /// <summary>눌러서 넘기는 키. None 이면 시간이 지나야 넘어갑니다.</summary>
        public static KeyCode AdvanceKey = KeyCode.None;
        /// <summary>초상화를 지정하지 않았을 때 쓰는 그림. 비우면 Art/UI/nova_icon_face.png 를 읽습니다.</summary>
        public static Sprite DefaultPortrait;
        /// <summary>
        /// 표정 그림을 찾는 경로(StreamingAssets 기준). {0} 자리에 표정 이름이 들어갑니다.
        /// 예: "smug" → Art/UI/nova_face_smug.png
        /// </summary>
        public static string MoodPath = "Art/UI/nova_face_{0}.png";

        public static bool IsBusy { get { return (active && Alive) || queue.Count > 0; } }

        const float W = 600f, PortraitSize = 80f, PanelX = 92f, TextPad = 18f;
        // 창 바깥에 둘 때의 폭: 이보다 좁으면 본문이 한 줄에 열 글자도 안 들어가 숨긴다. 넓어도 DockMaxW까지만
        // 300px보다 좁으면 창이 닫힐 때까지 기다린다: 240px 말풍선은 한 줄에 열 글자 남짓이라 대사가 서너 줄로 끊겨 강화 창 옆에 끼어 보였다 (7차 아트·디자인 점검)
        const float DockMinW = 300f, DockMaxW = 480f;
        static float layoutRoom = -2f;   // 지금 배치의 기준 (-1 보통 자리, 0 숨김, 그 밖은 창 바깥 폭)
        static Vector2 basePos;          // 지금 배치의 말풍선 자리 (왼쪽 아래 기준)

        struct Line
        {
            public string speaker, text;
            public Sprite portrait;
            public float hold;
        }

        static readonly Queue<Line> queue = new Queue<Line>();
        static RectTransform rt, portraitRt;
        static CanvasGroup group;
        static HbPanel panel;
        static Image portrait, more;
        static Text nameText, bodyText;
        static string full = "";
        static int shown, typeSfxCount;
        static float typeAcc, holdLeft;
        static bool active, typing, closing;

        static void Ensure()
        {
            // HUD가 새로 만들어졌다면(HbHud.Rebuild) 말풍선도 새 HUD 위에 다시 만들고, 하던 대사는 버립니다.
            RectTransform layer = HbHud.OverlayLayer;
            if (rt != null && rt.parent == layer) return;
            queue.Clear();
            active = false; typing = false; closing = false;
            rt = HbUI.Rect("dialogue", layer);
            layoutRoom = -2f;
            HbUI.Place(rt, HbUI.BL, HbUI.BL, new Vector2(HbTheme.Margin, HbTheme.Margin + HbHud.CargoH + 16f), new Vector2(W, PortraitSize));
            group = rt.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;

            portraitRt = HbUI.Rect("portrait", rt);
            HbUI.Place(portraitRt, HbUI.BL, HbUI.MC, new Vector2(PortraitSize * 0.5f, PortraitSize * 0.5f), new Vector2(PortraitSize, PortraitSize));
            HbUI.Fill(HbUI.Img("back", portraitRt, HbSprites.Dot, HbTheme.PanelFill).rectTransform);
            portrait = HbUI.Img("image", portraitRt, null, Color.white);
            portrait.preserveAspect = true;
            HbUI.Fill(portrait.rectTransform, 7f, 7f, 7f, 7f);
            HbUI.Fill(HbUI.Img("ring", portraitRt, HbSprites.Ring, HbUI.A(HbTheme.Line, 0.8f)).rectTransform);

            panel = HbUI.Panel("panel", rt);
            HbUI.Place(panel.rt, HbUI.BL, HbUI.BL, new Vector2(PanelX, 0f), new Vector2(W - PanelX, PortraitSize));
            nameText = HbUI.Label("name", panel.rt, "", HbTheme.SizeSmall, HbTheme.Accent, TextAnchor.UpperLeft, true);
            HbUI.Place(nameText.rectTransform, HbUI.TL, HbUI.TL, new Vector2(TextPad, -11f), new Vector2(300f, 24f));
            bodyText = HbUI.Label("body", panel.rt, "", HbTheme.SizeBody, HbTheme.Text, TextAnchor.UpperLeft);
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.lineSpacing = 1.1f;
            HbUI.Place(bodyText.rectTransform, HbUI.TL, HbUI.TL, new Vector2(TextPad, -38f), new Vector2(W - PanelX - 2f * TextPad, 30f));
            more = HbUI.Img("more", panel.rt, HbSprites.IconDown, HbTheme.Accent);
            HbUI.Place(more.rectTransform, HbUI.BR, HbUI.MC, new Vector2(-18f, 16f), new Vector2(16f, 16f));
            more.enabled = false;
            if (solid) SetSolid(true);

            HbRuntime.AddTicker(Tick);
        }

        static bool solid;

        /// <summary>말풍선 바탕을 불투명하게 합니다. 강화 창처럼 글자가 많은 창 위에 뜰 때 밑의 글자가 비쳐 섞이지 않게 씁니다.</summary>
        public static void SetSolid(bool on)
        {
            solid = on;
            if (panel == null || panel.fill == null) return;
            Color c = HbTheme.PanelFill;
            if (on) c.a = 0.98f;
            panel.fill.color = c;
        }

        /// <summary>대사 한 줄을 보여 줍니다. hold 를 음수로 두면 글자 수에 맞춰 자동으로 정합니다.</summary>
        public static void Say(string speaker, string text, Sprite portraitSprite = null, float hold = -1f)
        {
            if (string.IsNullOrEmpty(text)) return;
            Ensure();
            queue.Enqueue(new Line { speaker = speaker, text = text, portrait = portraitSprite, hold = hold });
            if (!active) Next();
        }

        /// <summary>
        /// 표정을 이름으로 골라 말합니다. 이름은 HbMood 의 상수를 쓰거나 직접 지어도 됩니다.
        /// 그 표정의 그림 파일이 없으면 기본 초상화로 말하므로, 그림을 넣기 전에 불러도 문제없습니다.
        /// </summary>
        public static void SayMood(string speaker, string text, string mood, float hold = -1f)
        {
            Say(speaker, text, Portrait(mood), hold);
        }

        /// <summary>표정 이름에 해당하는 초상화. 이름이 비었거나 그림 파일이 없으면 null(= 기본 초상화).</summary>
        public static Sprite Portrait(string mood)
        {
            if (string.IsNullOrEmpty(mood) || string.IsNullOrEmpty(MoodPath)) return null;
            return HbSprites.LoadStreaming(string.Format(MoodPath, mood));
        }

        /// <summary>타자 중이면 한 번에 다 보여 주고, 다 나온 상태면 다음 줄로 넘깁니다.</summary>
        public static void Skip()
        {
            if (!active || !Alive) return;
            if (typing) { shown = full.Length; typing = false; Refresh(); more.enabled = true; }
            else holdLeft = 0f;
        }

        /// <summary>대사를 모두 지우고 닫습니다.</summary>
        public static void Clear()
        {
            queue.Clear();
            if (active) Close();
        }

        static bool Alive { get { return rt != null && group != null; } }

        static void Next()
        {
            if (queue.Count == 0) { Close(); return; }
            Line line = queue.Dequeue();
            bool wasActive = active && !closing;
            active = true; closing = false; typing = true;
            full = line.text;
            shown = 0; typeAcc = 0f; typeSfxCount = 0;
            holdLeft = line.hold >= 0f ? line.hold : DefaultHold + full.Length * 0.03f;

            nameText.text = line.speaker ?? "";
            Sprite p = line.portrait != null ? line.portrait : GetDefaultPortrait();
            portrait.sprite = p;
            portrait.enabled = p != null;
            more.enabled = false;

            // 전체 문장으로 높이를 먼저 정해 두어, 타자 중에 줄이 밀리지 않게 합니다.
            Layout();
            Refresh();

            HbUI.Punch(portraitRt, 0.14f, 0.3f);
            if (!wasActive)
            {
                HbUI.Fade(group, layoutRoom == 0f ? 0f : 1f, 0.22f);
                HbTween.KillOwner(rt);
                Vector2 to = basePos;
                HbTween.Run(0.28f, k => rt.anchoredPosition = new Vector2(to.x - 24f * (1f - k), to.y),
                    null, HbEase.OutCubic, 0f, rt);
            }
        }

        /// <summary>
        /// 가운데 창(HbHud.SetCenterWindow) 바깥 자리가 모자라 지금 말풍선을 띄울 수 없는가 (16:10의 강화 창 등).
        /// 게임 쪽은 이때 새 대사를 꺼내지 말고 창이 닫힐 때까지 기다리면 됩니다 (숨긴 채 시간이 흘러 대사를 놓치지 않게).
        /// </summary>
        public static bool HeldByWindow { get { return WantRoom() == 0f; } }

        // 가운데 창 바깥 폭: -1 창 없음(보통 자리), 0 자리가 모자라 숨김, 그 밖은 말풍선 폭
        static float WantRoom()
        {
            float room = HbHud.SideRoom;
            if (room < 0f) return -1f;
            return room >= DockMinW ? Mathf.Min(room, DockMaxW) : 0f;
        }

        // 지금 대사(full)와 자리에 맞춰 말풍선 크기·초상화·자리를 정한다.
        //   보통: 화물 패널 위, 초상화 왼쪽 + 말풍선 오른쪽
        //   창 바깥: 화면 왼쪽 아래 구석, 말풍선 위에 초상화 (가로가 좁은 자리라 세로로 쌓는다)
        static void Layout()
        {
            float room = WantRoom();
            layoutRoom = room;
            bool dock = room > 0f;
            float panelW = dock ? room : W - PanelX;
            float bodyW = panelW - 2f * TextPad;
            string shownText = bodyText.text;
            bodyText.text = full;
            bodyText.rectTransform.sizeDelta = new Vector2(bodyW, 30f);
            float bodyH = Mathf.Max(28f, Mathf.Ceil(bodyText.preferredHeight));
            bodyText.text = shownText;
            bodyText.rectTransform.sizeDelta = new Vector2(bodyW, bodyH);
            float h = Mathf.Max(dock ? 0f : PortraitSize, 38f + bodyH + 18f);
            panel.rt.sizeDelta = new Vector2(panelW, h);
            panel.rt.anchoredPosition = dock ? Vector2.zero : new Vector2(PanelX, 0f);
            float half = PortraitSize * 0.5f;
            portraitRt.anchoredPosition = dock ? new Vector2(half, h + 8f + half) : new Vector2(half, half);
            rt.sizeDelta = dock ? new Vector2(panelW, h + 8f + PortraitSize) : new Vector2(W, PortraitSize);
            // 창 바깥 자리도 화물 패널(높이 HbHud.CargoH) 위에서 시작한다: 예전에는 구석(Margin)에 붙어 화물·드론 표시 글자 위에 말풍선이 내려앉았다
            basePos = new Vector2(HbTheme.Margin, HbTheme.Margin + HbHud.CargoH + 16f);
        }

        static void Close()
        {
            if (closing) return;
            typing = false;
            if (!Alive) { active = false; return; } // 말풍선이 이미 파괴됨 (HUD를 새로 만든 직후)
            closing = true;
            HbUI.Fade(group, 0f, 0.3f, () => { active = false; closing = false; if (queue.Count > 0) Next(); });
        }

        static Sprite GetDefaultPortrait()
        {
            if (DefaultPortrait == null) DefaultPortrait = HbSprites.LoadStreaming("Art/UI/nova_icon_face.png");
            return DefaultPortrait;
        }

        static void Refresh()
        {
            if (shown >= full.Length) bodyText.text = full;
            else bodyText.text = full.Substring(0, shown) + "<color=#00000000>" + full.Substring(shown) + "</color>";
        }

        static void Tick(float dt)
        {
            if (!active) return;
            if (!Alive)
            {
                // 말풍선이 파괴됨 (HUD를 새로 만든 경우): 하던 대사를 버리고 처음 상태로 돌아갑니다.
                active = false; typing = false; closing = false;
                queue.Clear();
                return;
            }
            if (closing) return;

            // 가운데 창이 열리거나 닫혔다: 자리를 다시 잡고, 자리가 모자라면 숨긴 채 대사를 멈춰 둔다
            float want = WantRoom();
            if (Mathf.Abs(want - layoutRoom) > 0.5f)
            {
                bool wasHidden = layoutRoom == 0f;
                Layout();
                HbTween.KillOwner(rt);
                rt.anchoredPosition = basePos;
                if (layoutRoom == 0f) HbUI.Fade(group, 0f, 0.15f);
                else if (wasHidden) HbUI.Fade(group, 1f, 0.22f);
            }
            if (layoutRoom == 0f) return;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (AdvanceKey != KeyCode.None && Input.GetKeyDown(AdvanceKey)) Skip();
#endif

            if (typing)
            {
                typeAcc += dt * CharsPerSecond;
                int add = (int)typeAcc;
                if (add > 0)
                {
                    typeAcc -= add;
                    int before = shown;
                    shown = Mathf.Min(full.Length, shown + add);
                    // 서식 태그(<b> 등)는 한 번에 넘깁니다.
                    if (shown < full.Length && full[shown] == '<')
                    {
                        int close = full.IndexOf('>', shown);
                        if (close > 0) shown = close + 1;
                    }
                    typeSfxCount += shown - before;
                    if (typeSfxCount >= 3) { typeSfxCount = 0; HbTheme.Sfx(HbSfx.Type); }
                    Refresh();
                    if (shown >= full.Length) { typing = false; more.enabled = true; }
                }
            }
            else
            {
                holdLeft -= dt;
                if (more.enabled) more.color = HbUI.A(HbTheme.Accent, 0.55f + 0.45f * Mathf.Sin(HbRuntime.Now * 7f));
                if (holdLeft <= 0f) Next();
            }
        }

        internal static void ResetStatics()
        {
            queue.Clear();
            rt = null; portraitRt = null; group = null; panel = null;
            portrait = null; more = null; nameText = null; bodyText = null;
            full = ""; shown = 0; typeAcc = 0f; holdLeft = 0f; typeSfxCount = 0;
            active = false; typing = false; closing = false;
            layoutRoom = -2f;
            DefaultPortrait = null;
        }
    }

    /// <summary>
    /// NOVA 표정 이름. StreamingAssets/Art/UI/nova_face_{이름}.png 파일과 짝을 이룹니다.
    /// 표정을 더 만들고 싶으면 파일을 같은 규칙으로 넣고 그 이름을 그대로 쓰면 됩니다.
    /// </summary>
    public static class HbMood
    {
        /// <summary>기본 얼굴 (nova_icon_face.png)</summary>
        public const string Normal = null;
        /// <summary>우쭐, 놀림</summary>
        public const string Smug = "smug";
        /// <summary>걱정, 경고</summary>
        public const string Worried = "worried";
        /// <summary>기쁨, 축하</summary>
        public const string Happy = "happy";
    }
}
