using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 도전 과제: 기록, 저장, 달성 알림, 목록 화면(설계안 7장).
    ///
    ///   HbAchievements.Add(HbAchievements.Runs);             // 회차를 끝낼 때마다 1씩. 5가 되면 달성
    ///   HbAchievements.Report(HbAchievements.Rhythm, 연속);  // "지금까지 최고 기록"을 넘기는 방식. 10이 되면 달성
    ///   HbAchievements.Unlock(HbAchievements.FirstReturn);   // 조건을 원본이 직접 판정한 경우
    ///   HbAchievements.Show();                               // 목록 화면 (타이틀이나 일시정지에서)
    ///
    /// 달성하는 순간 알림 카드가 한 번 뜹니다. 기록은 PlayerPrefs 에 남습니다.
    /// </summary>
    public static class HbAchievements
    {
        public const string FirstReturn = "first_return", Rhythm = "rhythm", Greedy = "greedy", LightHands = "light_hands",
            HandsOff = "hands_off", IceStop = "ice_stop", OneScan = "one_scan", NoBurn = "no_burn", Speedrun = "speedrun", Runs = "runs";

        public sealed class Item
        {
            public string id, name, body;
            public int target;
        }

        public static readonly List<Item> All = new List<Item>();
        public static string Title = "도전 과제", ToastCaption = "도전 과제 달성", LabelClose = "닫기";
        /// <summary>달성하는 순간 불립니다 (id).</summary>
        public static event Action<string> Unlocked;

        public static bool IsVisible { get { return visible; } }

        const string Pref = "hb.ach.";
        const float PanelW = 900f, RowH = 62f, RowGap = 8f;

        static Canvas canvas;
        static CanvasGroup group;
        static Action onClosed;
        static bool visible;
        static int showFrame = -1;

        public static void Define(string id, string name, string body, int target = 1)
        {
            Item it = Find(id, false);
            if (it == null) { it = new Item { id = id }; All.Add(it); }
            it.name = name; it.body = body; it.target = Mathf.Max(1, target);
        }

        /// <summary>설계안 7장의 열 가지.</summary>
        public static void DefineDefaults()
        {
            Define(FirstReturn, "첫 귀환", "지구에 도착한다");
            Define(Rhythm, "박자감", "완벽 타격을 10번 이어 친다", 10);
            Define(Greedy, "욕심쟁이", "화물이 가득 찬 채로 100m를 이동한다", 100);
            Define(LightHands, "빈손", "화물을 한 번도 가득 채우지 않고 한 단계를 끝낸다");
            Define(HandsOff, "손 안 대고", "한 행성의 목표를 자동 생산만으로 채운다");
            Define(IceStop, "얼음 위의 정지", "얼음 행성에서 화물을 가득 싣고 기지 5m 안에 멈춘다");
            Define(OneScan, "눈 감고도", "크리스탈 행성에서 스캔 한 번에 광물 5개를 캔다", 5);
            Define(NoBurn, "식지 않는", "용암 행성에서 열로 화물을 한 번도 잃지 않는다");
            Define(Speedrun, "20분", "한 번의 탐사를 20분 안에 끝낸다");
            Define(Runs, "다시, 또다시", "탐사를 5번 끝낸다", 5);
        }

        static Item Find(string id, bool ensure = true)
        {
            if (ensure && All.Count == 0) DefineDefaults();
            for (int i = 0; i < All.Count; i++) if (All[i].id == id) return All[i];
            return null;
        }

        /// <summary>지금까지의 진행 (0 ~ target).</summary>
        public static int Progress(string id)
        {
            Item it = Find(id);
            return it == null ? 0 : Mathf.Clamp(PlayerPrefs.GetInt(Pref + id, 0), 0, it.target);
        }

        public static bool IsUnlocked(string id)
        {
            Item it = Find(id);
            return it != null && Progress(id) >= it.target;
        }

        public static int UnlockedCount
        {
            get
            {
                if (All.Count == 0) DefineDefaults();
                int n = 0;
                for (int i = 0; i < All.Count; i++) if (IsUnlocked(All[i].id)) n++;
                return n;
            }
        }

        /// <summary>진행을 amount 만큼 올립니다. 이번에 달성했으면 true.</summary>
        public static bool Add(string id, int amount = 1) { return Store(id, Progress(id) + amount); }

        /// <summary>"최고 기록" 방식: 넘긴 값이 지금 진행보다 클 때만 올립니다. 이번에 달성했으면 true.</summary>
        public static bool Report(string id, int value) { return Store(id, Mathf.Max(Progress(id), value)); }

        /// <summary>바로 달성 처리합니다. 이번에 달성했으면 true.</summary>
        public static bool Unlock(string id)
        {
            Item it = Find(id);
            return it != null && Store(id, it.target);
        }

        static bool Store(string id, int value)
        {
            Item it = Find(id);
            if (it == null) return false;
            int before = Progress(id);
            if (before >= it.target) return false;
            value = Mathf.Clamp(value, 0, it.target);
            if (value == before) return false;
            PlayerPrefs.SetInt(Pref + id, value);
            if (value < it.target) return false;
            PlayerPrefs.Save();
            // 방금 다른 알림이 떴으면(같은 사건의 알림 등) 1.5초 뒤에 띄운다: 한 프레임에 알림 둘이 겹쳐 읽히지 않게
            HbToast.ShowAfterQuiet(ToastCaption, it.name + " · " + it.body, HbToastKind.Reward, 1.5f, () => HbTheme.Sfx(HbSfx.Milestone));
            if (Unlocked != null)
            {
                try { Unlocked(id); }
                catch (Exception e) { Debug.LogException(e); }
            }
            return true;
        }

        /// <summary>기록을 모두 지웁니다.</summary>
        public static void ResetAll()
        {
            if (All.Count == 0) DefineDefaults();
            for (int i = 0; i < All.Count; i++) PlayerPrefs.DeleteKey(Pref + All[i].id);
        }

        // ── 목록 화면 ───────────────────────────────────────

        public static void Show(Action closed = null)
        {
            if (All.Count == 0) DefineDefaults();
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            onClosed = closed;
            visible = true;
            showFrame = Time.frameCount;

            canvas = HbUI.CreateCanvas("HbAchievementsCanvas", HbTheme.MenuSortingOrder + 25);
            var root = HbUI.Rect("achievements", canvas.transform);
            HbUI.Fill(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;
            var dim = HbUI.Img("dim", root, HbSprites.White, new Color(0f, 0.01f, 0.03f, 0.8f));
            HbUI.Fill(dim.rectTransform);

            float panelH = 92f + All.Count * (RowH + RowGap) + 64f;
            var panel = HbUI.Panel("panel", root, true, false);
            HbUI.Place(panel.rt, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(PanelW, panelH));
            var title = HbUI.Label("title", panel.rt, Title, 38, HbTheme.Text, TextAnchor.MiddleLeft, true);
            HbUI.Place(title.rectTransform, HbUI.TL, HbUI.TL, new Vector2(40f, -22f), new Vector2(400f, 48f));
            var count = HbUI.Label("count", panel.rt, UnlockedCount + " / " + All.Count, HbTheme.SizeTitle, HbTheme.Gold, TextAnchor.MiddleRight, true);
            HbUI.Place(count.rectTransform, HbUI.TR, HbUI.TR, new Vector2(-40f, -28f), new Vector2(200f, 40f));

            for (int i = 0; i < All.Count; i++)
            {
                Item it = All[i];
                bool done = IsUnlocked(it.id);
                var row = HbUI.Panel("row" + i, panel.rt, false, false);
                HbUI.Place(row.rt, HbUI.TC, HbUI.TC, new Vector2(0f, -92f - i * (RowH + RowGap)), new Vector2(PanelW - 80f, RowH));
                if (done) row.line.color = HbUI.A(HbTheme.Gold, 0.7f);

                var mark = HbUI.Img("mark", row.rt, done ? HbSprites.IconCheck : HbSprites.IconLock, done ? HbTheme.Gold : HbTheme.TextMuted);
                HbUI.Place(mark.rectTransform, HbUI.ML, HbUI.MC, new Vector2(34f, 0f), new Vector2(26f, 26f));
                var name = HbUI.Label("name", row.rt, it.name, HbTheme.SizeHeading, done ? HbTheme.Gold : HbTheme.Text, TextAnchor.MiddleLeft, true);
                HbUI.Place(name.rectTransform, HbUI.ML, HbUI.ML, new Vector2(64f, 0f), new Vector2(230f, 32f));
                var body = HbUI.Label("body", row.rt, it.body, HbTheme.SizeSmall, done ? HbTheme.Text : HbTheme.TextDim, TextAnchor.MiddleLeft);
                HbUI.Place(body.rectTransform, HbUI.ML, HbUI.ML, new Vector2(300f, 0f), new Vector2(PanelW - 80f - 300f - 110f, 28f));
                if (it.target > 1 && !done)
                {
                    var prog = HbUI.Label("progress", row.rt, Progress(it.id) + " / " + it.target, HbTheme.SizeSmall, HbTheme.TextDim, TextAnchor.MiddleRight);
                    HbUI.Place(prog.rectTransform, HbUI.MR, HbUI.MR, new Vector2(-24f, 0f), new Vector2(100f, 28f));
                }
            }

            float kw;
            var k = HbUI.KeyCap(panel.rt, "Esc", 30f, out kw);
            HbUI.Place(k, HbUI.BL, HbUI.ML, new Vector2(44f, 36f), new Vector2(kw, 30f));
            var hint = HbUI.Label("hint", panel.rt, LabelClose, HbTheme.SizeSmall, HbTheme.TextDim);
            HbUI.Place(hint.rectTransform, HbUI.BL, HbUI.ML, new Vector2(44f + kw + 10f, 36f), new Vector2(120f, 28f));

            HbUI.Fade(group, 1f, 0.18f);
            HbRuntime.AddTicker(Tick);
        }

        public static void Hide()
        {
            if (canvas == null) return;
            visible = false;
            Canvas c = canvas;
            canvas = null;
            HbUI.Fade(group, 0f, HbUI.FadeOutTime, () => { if (c != null) HbUI.Kill(c.gameObject); });
            Action cb = onClosed;
            onClosed = null;
            if (cb != null) cb();
        }

        static void Tick(float dt)
        {
            if (canvas == null || !visible) return;
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Time.frameCount != showFrame &&
                (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetMouseButtonDown(0)))
                Hide();
#endif
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null; onClosed = null;
            visible = false; showFrame = -1;
            All.Clear(); Unlocked = null;
        }
    }
}
