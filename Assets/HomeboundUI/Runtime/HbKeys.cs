using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 조작 키 목록과 "조작 키 바꾸기" 화면.
    /// 바꾼 키는 PlayerPrefs 에 저장되고, 화면의 키 안내(상황별 안내, 조작법 표, 튜토리얼)가 같은 이름을 씁니다.
    ///
    ///   HbKeys.Load();                              // 게임 시작 시 한 번 (HbSettings.Load 옆에서)
    ///   if (HbKeys.Down(HbKeys.Scan)) 스캔();        // 원본의 Input.GetKeyDown(KeyCode.E) 자리에
    ///   if (HbKeys.Held(HbKeys.Mine)) 채굴_진행();   // 원본의 Input.GetMouseButton(0) 자리에
    ///   string k = HbKeys.Name(HbKeys.Scan);        // "E" — 화면 안내에 쓸 이름
    ///   HbKeys.Show();                              // 설정 화면의 "조작 키 바꾸기"가 부릅니다
    ///
    /// 이미 쓰이는 키를 고르면 두 동작의 키를 맞바꿉니다. Esc, Enter, ↑↓, 1~5 는 다른 기능에 쓰여 고를 수 없습니다(Reserved).
    /// </summary>
    public static class HbKeys
    {
        public const string Forward = "forward", Back = "back", Left = "left", Right = "right";
        public const string Mine = "mine", Scan = "scan", Submit = "submit", Build = "build", Upgrades = "upgrades";

        public static string Title = "조작 키 바꾸기";
        public static string LabelReset = "기본값으로 되돌리기";
        public static string LabelClose = "닫기";
        public static string TextListening = "새 키를 누르세요";
        public static string NoteListening = "Esc 를 누르면 취소합니다";
        public static string NoteSwapped = "'{0}'와(과) 키를 맞바꿨습니다";
        public static string NoteReserved = "{0} 키는 다른 기능에 쓰여 고를 수 없습니다";
        public static string NoteReset = "모두 기본값으로 되돌렸습니다";

        /// <summary>고를 수 없는 키. 메뉴와 강화 창, 행성 이동이 쓰는 키입니다.</summary>
        public static readonly List<KeyCode> Reserved = new List<KeyCode>
        {
            KeyCode.Escape, KeyCode.Return, KeyCode.KeypadEnter, KeyCode.UpArrow, KeyCode.DownArrow,
            KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5
        };

        /// <summary>조작법 표(ControlsTable) 끝에 붙는, 바꿀 수 없는 조작.</summary>
        public static HbKeyHint[] FixedControls =
        {
            new HbKeyHint("↑↓", "강화 고르기"),
            new HbKeyHint("Enter", "강화"),
            new HbKeyHint("1~5", "행성 이동"),
            new HbKeyHint("Esc", "일시정지")
        };

        /// <summary>true 면 키가 바뀔 때마다 HbPause.Controls(일시정지의 조작법 표)를 다시 만듭니다.</summary>
        public static bool SyncPauseTable = true;

        /// <summary>키가 하나라도 바뀌면 불립니다. 화면의 키 안내를 다시 만들 때 쓰세요.</summary>
        public static event Action Changed;

        public static bool IsVisible { get { return visible; } }
        /// <summary>새 키 입력을 기다리는 중인가.</summary>
        public static bool IsListening { get { return listening; } }
        public static int Selected { get { return selected; } }
        public static int Count { get { Ensure(); return acts.Count; } }

        sealed class Act
        {
            public string id, label;
            public KeyCode key, def;
        }

        sealed class Row
        {
            public RectTransform rt, keyHolder;
            public HbPanel panel;
            public Text label, value;
            public float sel;
        }

        const string PrefPrefix = "hb.key.";
        const float PanelW = 780f, RowW = 700f, RowH = 52f, RowGap = 8f;

        static readonly List<Act> acts = new List<Act>();
        static bool loaded;

        static Canvas canvas;
        static CanvasGroup group;
        static readonly List<Row> rows = new List<Row>();
        static Text note;
        static Action onClosed;
        static int selected;
        static bool visible, listening;
        static int showFrame = -1, listenFrame = -1;
        internal static int closeFrame = -1;
#if ENABLE_LEGACY_INPUT_MANAGER
        static Vector2 lastMouse;
        static KeyCode[] candidates;
#endif

        // ── 목록 ─────────────────────────────────────────────

        /// <summary>동작 하나를 등록합니다. 같은 id 가 있으면 이름과 기본 키를 바꿉니다. Load() 전에 부르세요.</summary>
        public static void Define(string id, string label, KeyCode defaultKey)
        {
            Act a = Find(id);
            if (a == null) { a = new Act { id = id }; acts.Add(a); a.key = defaultKey; }
            a.label = label;
            a.def = defaultKey;
            if (!loaded) a.key = defaultKey;
        }

        /// <summary>배포 빌드에서 확인한 조작대로 9개 동작을 등록합니다.</summary>
        public static void DefineDefaults()
        {
            Define(Forward, "앞으로", KeyCode.W);
            Define(Back, "뒤로", KeyCode.S);
            Define(Left, "왼쪽", KeyCode.A);
            Define(Right, "오른쪽", KeyCode.D);
            Define(Mine, "채굴 (길게)", KeyCode.Mouse0);
            Define(Scan, "스캔", KeyCode.E);
            Define(Submit, "화물 제출", KeyCode.F);
            Define(Build, "기지 건설", KeyCode.B);
            Define(Upgrades, "강화 창 켜기/끄기", KeyCode.U);
        }

        /// <summary>저장된 키를 읽습니다. 등록된 동작이 없으면 기본 9개를 먼저 등록합니다.</summary>
        public static void Load()
        {
            if (acts.Count == 0) DefineDefaults();
            loaded = true;
            for (int i = 0; i < acts.Count; i++)
            {
                var k = (KeyCode)PlayerPrefs.GetInt(PrefPrefix + acts[i].id, (int)acts[i].def);
                acts[i].key = k == KeyCode.None || Reserved.Contains(k) ? acts[i].def : k;
            }
            // 저장된 값끼리 겹치면(구버전 저장 등) 뒤쪽을 기본값으로 돌립니다.
            for (int i = 0; i < acts.Count; i++)
                for (int j = 0; j < i; j++)
                    if (acts[i].key == acts[j].key) { acts[i].key = FreeKey(acts[i].def); break; }
            Notify(false);
        }

        static KeyCode FreeKey(KeyCode preferred)
        {
            if (!InUse(preferred)) return preferred;
            for (KeyCode k = KeyCode.A; k <= KeyCode.Z; k++) if (!InUse(k)) return k;
            return preferred;
        }

        static bool InUse(KeyCode k)
        {
            int n = 0;
            for (int i = 0; i < acts.Count; i++) if (acts[i].key == k) n++;
            return n > 0;
        }

        static void Ensure() { if (!loaded) Load(); }

        static Act Find(string id)
        {
            for (int i = 0; i < acts.Count; i++) if (acts[i].id == id) return acts[i];
            return null;
        }

        /// <summary>동작에 지금 묶인 키. 모르는 id 면 KeyCode.None.</summary>
        public static KeyCode Get(string id)
        {
            Ensure();
            Act a = Find(id);
            return a == null ? KeyCode.None : a.key;
        }

        /// <summary>화면에 적을 키 이름. 예: "E", "좌클릭", "Space"</summary>
        public static string Name(string id) { return KeyName(Get(id)); }

        public static string KeyName(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.None: return "-";
                case KeyCode.Mouse0: return "좌클릭";
                case KeyCode.Mouse1: return "우클릭";
                case KeyCode.Mouse2: return "휠클릭";
                case KeyCode.Mouse3: return "마우스4";
                case KeyCode.Mouse4: return "마우스5";
                case KeyCode.LeftShift: case KeyCode.RightShift: return "Shift";
                case KeyCode.LeftControl: case KeyCode.RightControl: return "Ctrl";
                case KeyCode.LeftAlt: case KeyCode.RightAlt: return "Alt";
                case KeyCode.Return: case KeyCode.KeypadEnter: return "Enter";
                case KeyCode.Escape: return "Esc";
                case KeyCode.Backspace: return "Back";
                case KeyCode.UpArrow: return "↑";
                case KeyCode.DownArrow: return "↓";
                case KeyCode.LeftArrow: return "←";
                case KeyCode.RightArrow: return "→";
                case KeyCode.BackQuote: return "`";
                case KeyCode.Minus: return "-";
                case KeyCode.Equals: return "=";
                case KeyCode.Comma: return ",";
                case KeyCode.Period: return ".";
                case KeyCode.Slash: return "/";
                case KeyCode.Semicolon: return ";";
                case KeyCode.Quote: return "'";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                case KeyCode.Backslash: return "\\";
            }
            if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9) return ((int)k - (int)KeyCode.Alpha0).ToString();
            if (k >= KeyCode.Keypad0 && k <= KeyCode.Keypad9) return "Num" + ((int)k - (int)KeyCode.Keypad0);
            return k.ToString();
        }

        /// <summary>
        /// 동작의 키를 바꿉니다. 다른 동작이 쓰던 키면 둘을 맞바꾸고 그 동작의 이름을 swappedWith 로 돌려줍니다.
        /// 고를 수 없는 키면 false.
        /// </summary>
        public static bool Set(string id, KeyCode key, out string swappedWith)
        {
            swappedWith = null;
            Ensure();
            Act a = Find(id);
            if (a == null || key == KeyCode.None || Reserved.Contains(key)) return false;
            if (a.key == key) return true;
            for (int i = 0; i < acts.Count; i++)
            {
                if (acts[i] == a || acts[i].key != key) continue;
                acts[i].key = a.key;
                swappedWith = acts[i].label;
                PlayerPrefs.SetInt(PrefPrefix + acts[i].id, (int)acts[i].key);
            }
            a.key = key;
            PlayerPrefs.SetInt(PrefPrefix + a.id, (int)key);
            Notify(true);
            return true;
        }

        public static bool Set(string id, KeyCode key)
        {
            string other;
            return Set(id, key, out other);
        }

        public static void ResetDefaults()
        {
            Ensure();
            for (int i = 0; i < acts.Count; i++)
            {
                acts[i].key = acts[i].def;
                PlayerPrefs.DeleteKey(PrefPrefix + acts[i].id);
            }
            Notify(true);
        }

        static void Notify(bool raise)
        {
            if (SyncPauseTable && acts.Count > 0) HbPause.Controls = ControlsTable();
            if (!raise || Changed == null) return;
            try { Changed(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>지금 키로 만든 조작법 표. 이동 4개는 한 줄로 묶습니다.</summary>
        public static HbKeyHint[] ControlsTable()
        {
            var list = new List<HbKeyHint>();
            Act f = Find(Forward), b = Find(Back), l = Find(Left), r = Find(Right);
            bool move = f != null && b != null && l != null && r != null;
            if (move)
            {
                bool wasd = f.key == KeyCode.W && b.key == KeyCode.S && l.key == KeyCode.A && r.key == KeyCode.D;
                list.Add(new HbKeyHint(wasd ? "WASD" : KeyName(f.key) + KeyName(l.key) + KeyName(b.key) + KeyName(r.key), "이동"));
            }
            list.Add(new HbKeyHint("마우스", "시점"));
            for (int i = 0; i < acts.Count; i++)
            {
                Act a = acts[i];
                if (move && (a == f || a == b || a == l || a == r)) continue;
                list.Add(new HbKeyHint(KeyName(a.key), a.label));
            }
            if (FixedControls != null) list.AddRange(FixedControls);
            return list.ToArray();
        }

        // ── 입력 읽기 (기존 Input Manager) ───────────────────

        /// <summary>이번 프레임에 눌렸는가. 메뉴(일시정지, 설정, 키 바꾸기)가 떠 있으면 항상 false.</summary>
        public static bool Down(string id)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Blocked()) return false;
            KeyCode k = Get(id);
            return k != KeyCode.None && Input.GetKeyDown(k);
#else
            return false;
#endif
        }

        /// <summary>누르고 있는가.</summary>
        public static bool Held(string id)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Blocked()) return false;
            KeyCode k = Get(id);
            return k != KeyCode.None && Input.GetKey(k);
#else
            return false;
#endif
        }

        /// <summary>이번 프레임에 뗐는가.</summary>
        public static bool Up(string id)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            KeyCode k = Get(id);
            return k != KeyCode.None && Input.GetKeyUp(k);
#else
            return false;
#endif
        }

        /// <summary>앞뒤(+1/-1)와 좌우(+1/-1) 입력을 한 번에. 원본의 Input.GetAxisRaw 자리에 쓸 수 있습니다.</summary>
        public static Vector2 MoveAxis()
        {
            float x = (Held(Right) ? 1f : 0f) - (Held(Left) ? 1f : 0f);
            float y = (Held(Forward) ? 1f : 0f) - (Held(Back) ? 1f : 0f);
            return new Vector2(x, y);
        }

        static bool Blocked() { return visible || HbSettings.IsVisible || HbPause.IsVisible; }

        // ── 화면 ─────────────────────────────────────────────

        public static void Show(Action closed = null)
        {
            Ensure();
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            rows.Clear();
            onClosed = closed;
            visible = true; listening = false;
            selected = 0;
            showFrame = Time.frameCount;

            canvas = HbUI.CreateCanvas("HbKeysCanvas", HbTheme.MenuSortingOrder + 30);
            var root = HbUI.Rect("keys", canvas.transform);
            HbUI.Fill(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;

            var dim = HbUI.Img("dim", root, HbSprites.White, new Color(0f, 0.01f, 0.03f, 0.8f));
            HbUI.Fill(dim.rectTransform);

            int total = acts.Count + 2;
            float panelH = 92f + total * (RowH + RowGap) + 12f + 104f;
            var panel = HbUI.Panel("panel", root, true, false);
            HbUI.Place(panel.rt, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(PanelW, panelH));

            var title = HbUI.Label("title", panel.rt, Title, 38, HbTheme.Text, TextAnchor.MiddleCenter, true);
            HbUI.Place(title.rectTransform, HbUI.TC, HbUI.TC, new Vector2(0f, -22f), new Vector2(PanelW - 80f, 48f));

            for (int i = 0; i < total; i++)
            {
                var r = new Row();
                r.panel = HbUI.Panel("row" + i, panel.rt, false, true);
                r.rt = r.panel.rt;
                float y = -92f - i * (RowH + RowGap) - (i >= acts.Count ? 12f : 0f);
                HbUI.Place(r.rt, HbUI.TC, HbUI.TC, new Vector2(0f, y), new Vector2(RowW, RowH));
                if (i < acts.Count)
                {
                    r.label = HbUI.Label("label", r.rt, acts[i].label, HbTheme.SizeHeading, HbTheme.Text, TextAnchor.MiddleLeft);
                    HbUI.Place(r.label.rectTransform, HbUI.ML, HbUI.ML, new Vector2(28f, 0f), new Vector2(360f, 32f));
                    r.keyHolder = HbUI.Rect("key", r.rt);
                    HbUI.Place(r.keyHolder, HbUI.MR, HbUI.MR, new Vector2(-28f, 0f), new Vector2(10f, 10f));
                    r.value = HbUI.Label("listening", r.rt, TextListening, HbTheme.SizeBody, HbTheme.Gold, TextAnchor.MiddleRight);
                    HbUI.Place(r.value.rectTransform, HbUI.MR, HbUI.MR, new Vector2(-28f, 0f), new Vector2(300f, 30f));
                    r.value.enabled = false;
                }
                else
                {
                    r.label = HbUI.Label("label", r.rt, i == acts.Count ? LabelReset : LabelClose, HbTheme.SizeHeading, HbTheme.Text, TextAnchor.MiddleCenter, true);
                    HbUI.Fill(r.label.rectTransform);
                }
                rows.Add(r);
            }

            note = HbUI.Label("note", panel.rt, "", HbTheme.SizeSmall, HbTheme.Gold, TextAnchor.MiddleCenter);
            HbUI.Place(note.rectTransform, HbUI.BC, HbUI.BC, new Vector2(0f, 66f), new Vector2(PanelW - 80f, 26f));

            float x = 44f;
            x = Hint(panel.rt, "↑↓", "고르기", x) + 26f;
            x = Hint(panel.rt, "Enter", "바꾸기", x) + 26f;
            Hint(panel.rt, "Esc", LabelClose, x);

            rows[selected].sel = 1f;
            RefreshKeys();
            for (int i = 0; i < rows.Count; i++) Apply(rows[i]);
            HbUI.Fade(group, 1f, 0.18f);
#if ENABLE_LEGACY_INPUT_MANAGER
            lastMouse = Input.mousePosition;
#endif
            HbRuntime.AddTicker(Tick);
        }

        static float Hint(Transform parent, string key, string label, float x)
        {
            float kw;
            var k = HbUI.KeyCap(parent, key, 30f, out kw);
            HbUI.Place(k, HbUI.BL, HbUI.ML, new Vector2(x, 36f), new Vector2(kw, 30f));
            x += kw + 10f;
            var t = HbUI.Label("hint", parent, label, HbTheme.SizeSmall, HbTheme.TextDim);
            float w = Mathf.Ceil(t.preferredWidth);
            HbUI.Place(t.rectTransform, HbUI.BL, HbUI.ML, new Vector2(x, 36f), new Vector2(w + 4f, 28f));
            return x + w;
        }

        public static void Hide()
        {
            if (canvas == null) return;
            visible = false; listening = false;
            closeFrame = Time.frameCount;
            PlayerPrefs.Save();
            Canvas c = canvas;
            canvas = null;
            HbUI.Fade(group, 0f, HbUI.FadeOutTime, () => { if (c != null) HbUI.Kill(c.gameObject); });
            Action cb = onClosed;
            onClosed = null;
            if (cb != null) cb();
        }

        public static void MoveSelection(int dir)
        {
            if (!visible || listening) return;
            int total = acts.Count + 2;
            selected = (selected + dir + total) % total;
            HbTheme.Sfx(HbSfx.Move);
        }

        /// <summary>Enter: 동작 줄이면 새 키 입력을 기다리고, 아래 두 줄이면 되돌리기 / 닫기.</summary>
        public static void Confirm()
        {
            if (!visible || listening) return;
            HbTheme.Sfx(HbSfx.Confirm);
            if (selected < acts.Count)
            {
                listening = true;
                listenFrame = Time.frameCount;
                SetNote(NoteListening);
                RefreshKeys();
            }
            else if (selected == acts.Count)
            {
                ResetDefaults();
                SetNote(NoteReset);
                RefreshKeys();
            }
            else Hide();
        }

        /// <summary>
        /// 기다리는 중에 눌린 키를 넘깁니다. 기존 Input Manager 에서는 키트가 스스로 부릅니다.
        /// 새 Input System 만 쓰는 프로젝트라면 눌린 키를 KeyCode 로 바꿔 여기에 넘기세요.
        /// </summary>
        public static void Capture(KeyCode key)
        {
            if (!visible || !listening) return;
            listening = false;
            if (key == KeyCode.Escape) { SetNote(""); RefreshKeys(); return; }
            string other;
            if (!Set(acts[selected].id, key, out other))
            {
                HbTheme.Sfx(HbSfx.Deny);
                SetNote(string.Format(NoteReserved, KeyName(key)));
            }
            else
            {
                HbTheme.Sfx(HbSfx.Confirm);
                SetNote(other == null ? "" : string.Format(NoteSwapped, other));
                if (selected < rows.Count) HbUI.Punch(rows[selected].keyHolder, 0.2f, 0.25f);
            }
            RefreshKeys();
        }

        static void SetNote(string text) { if (note != null) note.text = text; }

        static void RefreshKeys()
        {
            for (int i = 0; i < acts.Count && i < rows.Count; i++)
            {
                Row r = rows[i];
                bool wait = listening && i == selected;
                r.value.enabled = wait;
                HbUI.Clear(r.keyHolder);
                if (wait) continue;
                float kw;
                var k = HbUI.KeyCap(r.keyHolder, KeyName(acts[i].key), 34f, out kw);
                HbUI.Place(k, HbUI.MR, HbUI.MR, Vector2.zero, new Vector2(kw, 34f));
            }
        }

        static void Tick(float dt)
        {
            if (canvas == null || !visible) return;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (listening)
            {
                if (Time.frameCount != listenFrame && Input.anyKeyDown)
                {
                    if (candidates == null)
                    {
                        var list = new List<KeyCode>();
                        foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
                            if (k != KeyCode.None && (int)k < (int)KeyCode.JoystickButton0 && !list.Contains(k)) list.Add(k);
                        candidates = list.ToArray();
                    }
                    for (int i = 0; i < candidates.Length; i++)
                        if (Input.GetKeyDown(candidates[i])) { Capture(candidates[i]); break; }
                }
                lastMouse = Input.mousePosition;
            }
            else if (Time.frameCount != showFrame)
            {
                if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) MoveSelection(-1);
                if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) MoveSelection(1);
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Confirm();
                else if (Input.GetKeyDown(KeyCode.Escape)) { Hide(); return; }
                else
                {
                    Vector2 mouse = Input.mousePosition;
                    bool moved = (mouse - lastMouse).sqrMagnitude > 1f;
                    bool click = Input.GetMouseButtonDown(0);
                    lastMouse = mouse;
                    if (moved || click)
                    {
                        for (int i = 0; i < rows.Count; i++)
                        {
                            if (!RectTransformUtility.RectangleContainsScreenPoint(rows[i].rt, mouse, canvas.worldCamera)) continue;
                            if (i != selected) { selected = i; HbTheme.Sfx(HbSfx.Move); }
                            if (click) { Confirm(); if (!visible) return; }
                            break;
                        }
                    }
                }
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
            r.panel.fill.color = Color.Lerp(HbTheme.PanelFill, HbTheme.PanelFillActive, s);
            r.panel.line.color = Color.Lerp(HbUI.A(HbTheme.Line, HbTheme.LineAlpha), HbTheme.Accent, s);
            if (r.panel.glow != null) r.panel.glow.color = HbUI.A(HbTheme.Accent, 0.4f * s);
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null; note = null;
            rows.Clear(); acts.Clear();
            onClosed = null;
            selected = 0; visible = false; listening = false; loaded = false;
            showFrame = -1; listenFrame = -1; closeFrame = -1;
            SyncPauseTable = true; Changed = null;
        }
    }
}
