using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>튜토리얼 한 단계: 할 일 한 줄, 누를 키, 그때 NOVA 가 하는 말.</summary>
    public struct HbTutorialStep
    {
        /// <summary>원본이 "이 행동을 했다"고 알릴 때 쓰는 이름. 예: "scan"</summary>
        public string id;
        /// <summary>눌러야 하는 키의 이름. 예: "E"</summary>
        public string key;
        /// <summary>할 일. 예: "주변을 스캔하세요"</summary>
        public string action;
        /// <summary>단계가 시작될 때 NOVA 가 하는 말. 비우면 말하지 않습니다.</summary>
        public string line;
        /// <summary>표정 (HbMood).</summary>
        public string mood;

        public HbTutorialStep(string id, string key, string action, string line = null, string mood = null)
        {
            this.id = id;
            this.key = key;
            this.action = action;
            this.line = line;
            this.mood = mood;
        }
    }

    /// <summary>
    /// 첫 3분 튜토리얼. 글 상자를 읽히는 대신 "해 보면 넘어가는" 방식입니다.
    /// 단계마다 위쪽 카드에 할 일과 키가 뜨고, 원본이 그 행동이 일어났다고 알리면 다음으로 넘어갑니다.
    ///
    ///   HbTutorial.Start(HbTutorial.DefaultSteps());   // 새 게임의 오프닝이 끝난 뒤. 이미 끝낸 적이 있으면 시작하지 않습니다
    ///   HbTutorial.Complete("scan");                   // 스캔이 실제로 일어난 곳에서 (지금 단계가 scan 일 때만 넘어갑니다)
    ///
    /// Tab 을 1초 누르고 있으면 건너뜁니다. 끝내거나 건너뛰면 PlayerPrefs 에 기록되어 다시 뜨지 않습니다.
    /// </summary>
    public static class HbTutorial
    {
        public static string Caption = "처음 안내";
        public static string SkipText = "Tab 길게 눌러 건너뛰기";
        public static string DoneText = "좋아요!";
        public static string FinishLine = "이제 혼자서도 잘하시겠네요. 지구까지, 같이 가요.";
        public static string FinishMood = HbMood.Happy;
        public static string SkipLine = "네, 설명은 여기까지만 할게요. 모르는 건 Esc 의 조작법을 보세요.";
        /// <summary>건너뛰기 키와 누르고 있어야 하는 시간(초).</summary>
        public static KeyCode SkipKey = KeyCode.Tab;
        public static float SkipHold = 1f;
        /// <summary>한 단계를 마친 뒤 다음 단계가 뜨기까지의 시간(초).</summary>
        public static float StepGap = 0.9f;
        public static string SfxStep = HbSfx.GoalDone;

        /// <summary>단계가 시작될 때마다 불립니다 (단계의 id).</summary>
        public static event Action<string> StepStarted;

        public static bool IsActive { get { return active; } }
        /// <summary>지금 단계의 번호(0부터). 진행 중이 아니면 -1.</summary>
        public static int Index { get { return active ? index : -1; } }
        public static int Count { get { return steps == null ? 0 : steps.Length; } }
        /// <summary>지금 단계의 id. 진행 중이 아니면 null.</summary>
        public static string CurrentId { get { return active && index < steps.Length ? steps[index].id : null; } }
        /// <summary>튜토리얼을 끝냈거나 건너뛴 적이 있는가.</summary>
        public static bool IsDone { get { return PlayerPrefs.GetInt(PrefKey, 0) != 0; } }

        const string PrefKey = "hb.tutorial.done";
        const float CardW = 660f, CardH = 112f;

        static HbTutorialStep[] steps;
        static Action onFinished;
        static bool active, waiting;
        static int index;
#pragma warning disable 0414 // 새 Input System만 켠 프로젝트에서는 건너뛰기 키 입력이 빠져 이 값이 쓰이지 않습니다
        static float skipHeld;
#pragma warning restore 0414

        static Canvas canvas;
        static RectTransform card;
        static CanvasGroup group;
        static HbPanel panel;
        static Text captionText, actionText, skipText;
        static RectTransform keyHolder, dotHolder;
        static Image check;
        static readonly List<Image> dots = new List<Image>();

        /// <summary>
        /// 기본 6단계. 키 이름은 HbKeys 에서 가져오므로 플레이어가 키를 바꿨어도 맞게 나옵니다.
        /// 대사는 연출-제안의 NOVA 말투(가볍게 놀리되 편을 드는 동료)에 맞췄습니다.
        /// </summary>
        public static HbTutorialStep[] DefaultSteps()
        {
            string move = HbKeys.ControlsTable()[0].key;
            return new[]
            {
                new HbTutorialStep("move", move, "탐사선을 움직여 보세요",
                    "시스템 복구 완료! 저는 NOVA예요. 우선 엔진이 도는지부터 볼까요?"),
                new HbTutorialStep("scan", HbKeys.Name(HbKeys.Scan), "주변을 스캔하세요",
                    "귀환 연료가 바닥이에요. 광물을 찾아야 합니다. 스캐너를 켜 보세요.", HbMood.Worried),
                new HbTutorialStep("mine", HbKeys.Name(HbKeys.Mine), "빛나는 광물 앞에서 길게 눌러 캐세요",
                    "저기 반짝이는 거 보이죠? 가까이 가서 캐면 됩니다."),
                new HbTutorialStep("build", HbKeys.Name(HbKeys.Build), "탐사기지를 세우세요",
                    "화물칸은 금방 찹니다. 광물을 맡겨 둘 기지부터 세우죠."),
                new HbTutorialStep("submit", HbKeys.Name(HbKeys.Submit), "기지 앞에서 광물을 제출하세요",
                    "기지에 넣은 광물이 귀환 연료가 됩니다. 위쪽 막대를 보세요."),
                new HbTutorialStep("upgrade", "Enter", "강화를 하나 사 보세요",
                    "남은 광물로 탐사선을 고칠 수 있어요. 뭐부터 할지는 맡길게요.", HbMood.Smug)
            };
        }

        /// <summary>
        /// 튜토리얼을 시작합니다. 이미 끝낸 적이 있으면 시작하지 않고 false 를 돌려줍니다(evenIfDone 으로 강제).
        /// finished 는 끝까지 했을 때와 건너뛰었을 때 모두 불립니다.
        /// </summary>
        /// <param name="startAt">몇 번째 단계부터 보여 줄지(0부터). 진행 상태를 게임 세이브가 갖고 있을 때, 이어서 할 단계를 넘깁니다.</param>
        public static bool Start(HbTutorialStep[] list, Action finished = null, bool evenIfDone = false, int startAt = 0)
        {
            if (list == null || list.Length == 0) return false;
            if (IsDone && !evenIfDone) return false;
            Stop();
            steps = list;
            onFinished = finished;
            active = true; waiting = false;
            index = Mathf.Clamp(startAt, 0, list.Length - 1);
            skipHeld = 0f;
            Build();
            ShowStep();
            HbRuntime.AddTicker(Tick);
            return true;
        }

        static void Build()
        {
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            dots.Clear();
            canvas = HbUI.CreateCanvas("HbTutorialCanvas", HbTheme.HudSortingOrder + 3);
            card = HbUI.Rect("card", canvas.transform);
            HbUI.Place(card, HbUI.TC, HbUI.TC, new Vector2(0f, -112f), new Vector2(CardW, CardH));
            group = card.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;

            panel = HbUI.Panel("panel", card, true, true);
            HbUI.Fill(panel.rt);
            if (panel.glow != null) panel.glow.color = HbUI.A(HbTheme.Gold, 0.25f);
            panel.line.color = HbUI.A(HbTheme.Gold, 0.8f);

            captionText = HbUI.Label("caption", card, "", HbTheme.SizeTiny, HbTheme.Gold, TextAnchor.MiddleLeft, true);
            HbUI.Place(captionText.rectTransform, HbUI.TL, HbUI.TL, new Vector2(24f, -12f), new Vector2(300f, 22f));
            dotHolder = HbUI.Rect("dots", card);
            HbUI.Place(dotHolder, HbUI.TR, HbUI.TR, new Vector2(-24f, -23f), new Vector2(10f, 10f));
            for (int i = 0; i < steps.Length; i++)
            {
                var d = HbUI.Img("dot", dotHolder, HbSprites.Dot, HbTheme.TextMuted);
                HbUI.Place(d.rectTransform, HbUI.MR, HbUI.MR, new Vector2(-(steps.Length - 1 - i) * 18f, 0f), new Vector2(10f, 10f));
                dots.Add(d);
            }

            keyHolder = HbUI.Rect("key", card);
            HbUI.Place(keyHolder, HbUI.ML, HbUI.ML, new Vector2(24f, -6f), new Vector2(10f, 10f));
            actionText = HbUI.Label("action", card, "", HbTheme.SizeHeading, HbTheme.Text, TextAnchor.MiddleLeft);
            check = HbUI.Img("check", card, HbSprites.IconCheck, HbTheme.Good);
            HbUI.Place(check.rectTransform, HbUI.ML, HbUI.MC, new Vector2(44f, -6f), new Vector2(34f, 34f));
            check.enabled = false;

            skipText = HbUI.Label("skip", card, SkipText, HbTheme.SizeTiny, HbTheme.TextMuted, TextAnchor.MiddleRight);
            HbUI.Place(skipText.rectTransform, HbUI.BR, HbUI.BR, new Vector2(-24f, 10f), new Vector2(360f, 20f));
        }

        /// <summary>지금 단계 카드의 키와 문구만 바꿉니다 (단계는 그대로, 움직임 없이). 같은 단계라도 상황에 따라 할 일이 다를 때 씁니다.</summary>
        public static void SetCurrent(string key, string action)
        {
            if (!active || waiting || steps == null || index >= steps.Length || card == null) return;
            var s = steps[index];
            if (s.key == key && s.action == action) return;
            s.key = key; s.action = action; steps[index] = s;   // 구조체라 되돌려 넣는다
            HbUI.Clear(keyHolder);
            float kw = 0f;
            if (!string.IsNullOrEmpty(key))
            {
                var k = HbUI.KeyCap(keyHolder, key, 38f, out kw);
                HbUI.Place(k, HbUI.ML, HbUI.ML, Vector2.zero, new Vector2(kw, 38f));
                kw += 16f;
            }
            actionText.text = action;
            HbUI.Place(actionText.rectTransform, HbUI.ML, HbUI.ML, new Vector2(24f + kw, -6f), new Vector2(CardW - 48f - kw, 36f));
        }

        static void ShowStep()
        {
            HbTutorialStep s = steps[index];
            waiting = false;
            captionText.text = Caption + "  " + (index + 1) + " / " + steps.Length;
            for (int i = 0; i < dots.Count; i++)
                dots[i].color = i < index ? HbTheme.Good : i == index ? HbTheme.Gold : HbUI.A(HbTheme.TextMuted, 0.6f);

            check.enabled = false;
            HbUI.Clear(keyHolder);
            float kw = 0f;
            if (!string.IsNullOrEmpty(s.key))
            {
                var k = HbUI.KeyCap(keyHolder, s.key, 38f, out kw);
                HbUI.Place(k, HbUI.ML, HbUI.ML, Vector2.zero, new Vector2(kw, 38f));
                kw += 16f;
            }
            actionText.text = s.action;
            actionText.color = HbTheme.Text;
            HbUI.Place(actionText.rectTransform, HbUI.ML, HbUI.ML, new Vector2(24f + kw, -6f), new Vector2(CardW - 48f - kw, 36f));

            group.alpha = 0f;
            card.anchoredPosition = new Vector2(0f, -100f);
            HbUI.Fade(group, 1f, 0.25f);
            HbTween.Run(0.3f, t => { if (card != null) card.anchoredPosition = new Vector2(0f, -100f - 20f * t); }, null, HbEase.OutCubic, 0f, card);

            // 빨리 넘긴 경우 앞 단계의 말이 밀려 나오지 않도록, 하던 말을 끊고 이번 단계의 말을 합니다.
            if (!string.IsNullOrEmpty(s.line)) { HbDialogue.Clear(); HbDialogue.SayMood(HbNova.Speaker, s.line, s.mood); }
            if (StepStarted != null)
            {
                try { StepStarted(s.id); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>
        /// 원본에서 행동이 일어났을 때 부릅니다. 지금 단계의 id 와 같을 때만 넘어가고 true 를 돌려줍니다.
        /// 튜토리얼이 꺼져 있거나 다른 단계면 아무 일도 하지 않으니, 조건 없이 불러도 됩니다.
        /// </summary>
        public static bool Complete(string id)
        {
            if (!active || waiting || steps[index].id != id) return false;
            waiting = true;
            HbTheme.Sfx(SfxStep);
            HbUI.Clear(keyHolder);
            check.enabled = true;
            HbUI.Punch(check.transform, 0.5f, 0.3f);
            actionText.text = DoneText;
            actionText.color = HbTheme.Good;
            HbUI.Place(actionText.rectTransform, HbUI.ML, HbUI.ML, new Vector2(78f, -6f), new Vector2(CardW - 110f, 36f));
            if (index < dots.Count) dots[index].color = HbTheme.Good;
            int at = index;
            HbTween.Delay(StepGap, () =>
            {
                if (!active || index != at) return;
                index++;
                if (index >= steps.Length) Finish(FinishLine, FinishMood);
                else ShowStep();
            }, card);
            return true;
        }

        /// <summary>남은 단계를 건너뛰고 끝냅니다.</summary>
        public static void Skip()
        {
            if (!active) return;
            Finish(SkipLine, HbMood.Normal);
        }

        static void Finish(string line, string mood)
        {
            PlayerPrefs.SetInt(PrefKey, 1);
            PlayerPrefs.Save();
            Action cb = onFinished;
            Stop();
            if (!string.IsNullOrEmpty(line)) { HbDialogue.Clear(); HbDialogue.SayMood(HbNova.Speaker, line, mood); }
            if (cb != null)
            {
                try { cb(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>기록을 남기지 않고 화면만 닫습니다(타이틀로 나갈 때 등). 다음에 Start 하면 처음부터 다시 나옵니다.</summary>
        public static void Stop()
        {
            active = false; waiting = false;
            onFinished = null;
            if (canvas == null) return;
            Canvas c = canvas;
            canvas = null;
            HbTween.KillOwner(card);
            HbUI.Fade(group, 0f, 0.2f, () => { if (c != null) HbUI.Kill(c.gameObject); });
        }

        /// <summary>"끝냈음" 기록을 지웁니다. 설정에 "처음 안내 다시 보기"를 둘 때 쓰세요.</summary>
        public static void ResetProgress()
        {
            PlayerPrefs.DeleteKey(PrefKey);
        }

        static void Tick(float dt)
        {
            if (!active || canvas == null) return;
#if ENABLE_LEGACY_INPUT_MANAGER
            if (!HbPause.IsVisible && !HbSettings.IsVisible && Input.GetKey(SkipKey))
            {
                skipHeld += dt;
                skipText.color = Color.Lerp(HbTheme.TextMuted, HbTheme.Gold, Mathf.Clamp01(skipHeld / Mathf.Max(0.01f, SkipHold)));
                if (skipHeld >= SkipHold) Skip();
            }
            else if (skipHeld > 0f)
            {
                skipHeld = 0f;
                skipText.color = HbTheme.TextMuted;
            }
#endif
        }

        internal static void ResetStatics()
        {
            steps = null; onFinished = null;
            active = false; waiting = false; index = 0; skipHeld = 0f;
            canvas = null; card = null; group = null; panel = null;
            captionText = null; actionText = null; skipText = null;
            keyHolder = null; dotHolder = null; check = null;
            dots.Clear();
            StepStarted = null;
        }
    }
}
