using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 설정 화면: 전체 소리, 마우스 감도, 화면 모드, 해상도, 화면 흔들림, 채굴 타이밍, 광물 모양 표시, 글자 크기, 조작 키 바꾸기(HbKeys 화면을 엽니다).
    /// 값은 PlayerPrefs 에 저장되고, 게임을 켤 때 HbSettings.Load() 한 번이면 다시 적용됩니다.
    ///
    ///   HbSettings.Load();                       // 게임 시작 시 한 번
    ///   HbSettings.Show(() => { /* 닫힌 뒤 */ }); // 타이틀이나 일시정지에서
    ///   float s = HbSettings.MouseSensitivity;   // 시점 회전 코드에서 곱해 씁니다 (1 = 기본)
    ///
    /// 키보드: ↑↓ 고르기, ←→ 값 바꾸기, Esc 닫기. 마우스: 올리면 선택, 값의 왼쪽/오른쪽을 누르면 줄이기/늘리기.
    /// </summary>
    public static class HbSettings
    {
        public static string Title = "설정";
        public static string LabelVolume = "전체 소리";
        public static string LabelSensitivity = "마우스 감도";
        public static string LabelScreen = "화면 모드";
        public static string LabelResolution = "해상도";
        public static string LabelShake = "화면 흔들림";
        public static string LabelTiming = "채굴 타이밍";
        public static string LabelShapes = "광물 모양 표시";
        public static string LabelFont = "글자 크기";
        public static string TextFontNormal = "보통", TextFontLarge = "크게";
        public static string TextOn = "켬", TextOff = "끔";
        public static string LabelKeys = "조작 키 바꾸기";
        public static string LabelClose = "닫기";
        public static string TextFullscreen = "전체 화면";
        public static string TextWindowed = "창 모드";

        public static float SensitivityMin = 0.2f, SensitivityMax = 3f;

        /// <summary>소리 크기를 실제로 적용하는 함수. 비워 두면 AudioListener.volume 에 넣습니다.</summary>
        public static Action<float> ApplyVolume;
        /// <summary>false 면 화면 모드와 해상도를 실제로 바꾸지 않습니다(테스트용).</summary>
        public static bool ApplyScreen = true;
        /// <summary>
        /// 게임 전용 설정 한 줄(예: 그래픽 품질). CustomLabel 을 넣으면 "채굴 타이밍" 줄 자리에 이 줄을 대신 보여 줍니다
        /// (채굴 타이밍 고리를 쓰지 않는 게임용). CustomValue 는 지금 값의 글자, CustomAdjust 는 값을 줄이거나(-1) 늘리는(+1) 함수입니다.
        /// </summary>
        public static string CustomLabel;
        public static Func<string> CustomValue;
        public static Action<int> CustomAdjust;
        /// <summary>값이 하나라도 바뀌면 불립니다.</summary>
        public static event Action Changed;

        /// <summary>전체 소리 (0~1).</summary>
        public static float Volume { get { return volume; } }
        /// <summary>마우스 감도 배수 (1 = 기본). 원본의 시점 회전 값에 곱해 쓰세요.</summary>
        public static float MouseSensitivity { get { return sensitivity; } }
        public static bool Fullscreen { get { return fullscreen; } }
        public static bool IsVisible { get { return visible; } }
        /// <summary>화면 흔들림을 쓰는가. 끄면 HbScreenFx.ShakeScale 이 0이 됩니다.</summary>
        public static bool ShakeEnabled { get { return shake; } }
        /// <summary>채굴 타이밍 고리를 쓰는가. 끄면 모든 타격이 "좋음"으로 고정됩니다(HbMineTiming.Assist).</summary>
        public static bool TimingEnabled { get { return timing; } }
        /// <summary>광물 아이콘에 모양 표시를 다는가(색 구분 보조).</summary>
        public static bool OreShapes { get { return shapes; } }
        /// <summary>글자를 크게(1.2배) 쓰는가. 켜면 HbTheme 의 글자 크기 값이 커지고 HUD 가 새로 만들어집니다.</summary>
        public static bool LargeText { get { return largeText; } }

        const string KeyVolume = "hb.settings.volume", KeySens = "hb.settings.sensitivity";
        const string KeyShake = "hb.settings.shake", KeyTiming = "hb.settings.timing", KeyShapes = "hb.settings.shapes";
        const string KeyLargeText = "hb.settings.largetext";
        const float PanelW = 780f, RowW = 700f, RowH = 58f, RowGap = 10f;
        const int RowCount = 10, RowFont = 7;   // 줄 순서: 소리, 감도, 화면 모드, 해상도, 흔들림, 타이밍(게임 전용 줄), 광물 모양, 글자 크기, 조작 키, 닫기

        sealed class Row
        {
            public RectTransform rt;
            public HbPanel panel;
            public Text label, value;
            public Image left, right;
            public HbBar bar;
            public float sel;
        }

        static float volume = 0.8f, sensitivity = 1f;
        static bool fullscreen = true, loaded;
        static bool shake = true, timing = true, shapes, largeText;
        static readonly List<Vector2Int> sizes = new List<Vector2Int>();
        static int sizeIndex;

        static Canvas canvas;
        static CanvasGroup group;
        static readonly List<Row> rows = new List<Row>();
        static Action onClosed;
        static int selected;
        static bool visible;
        static int showFrame = -1;
#if ENABLE_LEGACY_INPUT_MANAGER
        static Vector2 lastMouse;
#endif

        /// <summary>저장된 값을 읽어 적용합니다. 게임 시작 시 한 번 부르세요. (화면 모드와 해상도는 Unity 가 스스로 기억합니다)</summary>
        public static void Load()
        {
            loaded = true;
            volume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyVolume, 0.8f));
            sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(KeySens, 1f), SensitivityMin, SensitivityMax);
            fullscreen = Screen.fullScreen;
            shake = PlayerPrefs.GetInt(KeyShake, 1) != 0;
            timing = PlayerPrefs.GetInt(KeyTiming, 1) != 0;
            shapes = PlayerPrefs.GetInt(KeyShapes, 0) != 0;
            largeText = PlayerPrefs.GetInt(KeyLargeText, 0) != 0;
            PushVolume();
            PushToggles();
            PushFont();
        }

        static void PushToggles()
        {
            HbScreenFx.ShakeScale = shake ? 1f : 0f;
            HbMineTiming.Assist = !timing;
            HbHud.SetOreShapes(shapes);
        }

        public static void SetShake(bool on) { shake = on; PlayerPrefs.SetInt(KeyShake, on ? 1 : 0); PushToggles(); Notify(); }
        public static void SetTiming(bool on) { timing = on; PlayerPrefs.SetInt(KeyTiming, on ? 1 : 0); PushToggles(); Notify(); }
        public static void SetOreShapes(bool on) { shapes = on; PlayerPrefs.SetInt(KeyShapes, on ? 1 : 0); PushToggles(); Notify(); }

        /// <summary>
        /// 글자 크기: 보통(false) / 크게(true, 1.2배). 저장하고 바로 적용합니다: HUD 는 새로 만들어지므로
        /// 값을 다시 Set 해 주어야 하고(Changed 에서 처리하세요), 열려 있는 설정 화면은 새 크기로 다시 그립니다.
        /// save 를 false 로 주면 PlayerPrefs 에 남기지 않습니다(화면 검수용).
        /// </summary>
        public static void SetLargeText(bool on, bool save = true)
        {
            largeText = on;
            if (save) PlayerPrefs.SetInt(KeyLargeText, on ? 1 : 0);
            PushFont();
            if (visible && canvas != null) Redraw();
            Notify();
        }

        // 글자 크기 배수를 테마에 넣고, 이미 만들어진 화면을 새 크기로 맞춥니다.
        static void PushFont()
        {
            float scale = largeText ? HbTheme.FontScaleLarge : HbTheme.FontScaleNormal;
            if (Mathf.Approximately(scale, HbTheme.FontScale)) return;
            HbTheme.SetFontScale(scale);
            HbScreenFx.RefreshFonts();
            if (HbHud.IsBuilt) HbHud.Rebuild();   // 알림과 말풍선은 다음에 띄울 때 새 HUD 위에 다시 만들어집니다
        }

        // 열려 있는 설정 화면을 같은 줄을 고른 채로 다시 만듭니다(글자 크기를 바꿨을 때).
        static void Redraw()
        {
            int keep = selected;
            Action cb = onClosed;
            Show(cb);
            selected = Mathf.Clamp(keep, 0, RowCount - 1);
            for (int i = 0; i < rows.Count; i++) { rows[i].sel = i == selected ? 1f : 0f; Apply(rows[i]); }
            HbTween.KillOwner(group);
            group.alpha = 1f;
        }

        public static void SetVolume(float value01)
        {
            volume = Mathf.Clamp01(value01);
            PlayerPrefs.SetFloat(KeyVolume, volume);
            PushVolume();
            Notify();
        }

        public static void SetMouseSensitivity(float value)
        {
            sensitivity = Mathf.Clamp(value, SensitivityMin, SensitivityMax);
            PlayerPrefs.SetFloat(KeySens, sensitivity);
            Notify();
        }

        static void PushVolume()
        {
            try
            {
                if (ApplyVolume != null) ApplyVolume(volume);
                else AudioListener.volume = volume;
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        static void Notify()
        {
            if (Changed == null) return;
            try { Changed(); }
            catch (Exception e) { Debug.LogException(e); }
        }

        static void CollectSizes()
        {
            sizes.Clear();
            try
            {
                foreach (Resolution r in Screen.resolutions)
                {
                    var s = new Vector2Int(r.width, r.height);
                    if (r.width >= 1024 && !sizes.Contains(s)) sizes.Add(s);
                }
            }
            catch (Exception) { }
            var now = new Vector2Int(Screen.width, Screen.height);
            if (!sizes.Contains(now)) sizes.Add(now);
            sizes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            sizeIndex = Mathf.Max(0, sizes.IndexOf(now));
        }

        public static void Show(Action closed = null)
        {
            if (!loaded) Load();
            if (canvas != null) HbUI.Kill(canvas.gameObject);
            rows.Clear();
            CollectSizes();
            fullscreen = Screen.fullScreen;
            onClosed = closed;
            visible = true;
            selected = 0;
            showFrame = Time.frameCount;

            canvas = HbUI.CreateCanvas("HbSettingsCanvas", HbTheme.MenuSortingOrder + 20);
            var root = HbUI.Rect("settings", canvas.transform);
            HbUI.Fill(root);
            group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0f;

            var dim = HbUI.Img("dim", root, HbSprites.White, new Color(0f, 0.01f, 0.03f, 0.72f));
            HbUI.Fill(dim.rectTransform);

            float panelH = 96f + RowCount * (RowH + RowGap) + 76f;
            var panel = HbUI.Panel("panel", root, true, false);
            HbUI.Place(panel.rt, HbUI.MC, HbUI.MC, Vector2.zero, new Vector2(PanelW, panelH));

            var title = HbUI.Label("title", panel.rt, Title, 38, HbTheme.Text, TextAnchor.MiddleCenter, true);
            HbUI.Place(title.rectTransform, HbUI.TC, HbUI.TC, new Vector2(0f, -24f), new Vector2(PanelW - 80f, 48f));

            string[] labels = { LabelVolume, LabelSensitivity, LabelScreen, LabelResolution, LabelShake, CustomLabel ?? LabelTiming, LabelShapes, LabelFont, LabelKeys, LabelClose };
            for (int i = 0; i < RowCount; i++)
            {
                var r = new Row();
                r.panel = HbUI.Panel("row" + i, panel.rt, false, true);
                r.rt = r.panel.rt;
                HbUI.Place(r.rt, HbUI.TC, HbUI.TC, new Vector2(0f, -96f - i * (RowH + RowGap)), new Vector2(RowW, RowH));
                bool close = i >= RowCount - 2; // 아래 두 줄(조작 키 바꾸기, 닫기)은 값이 없는 버튼입니다
                r.label = HbUI.Label("label", r.rt, labels[i], HbTheme.Px(26), HbTheme.Text, close ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, true);
                if (close) HbUI.Fill(r.label.rectTransform);
                else
                {
                    HbUI.Place(r.label.rectTransform, HbUI.ML, HbUI.ML, new Vector2(28f, 0f), new Vector2(260f, 34f));
                    r.left = HbUI.Img("left", r.rt, HbSprites.IconTri, HbTheme.TextDim);
                    HbUI.Place(r.left.rectTransform, HbUI.MR, HbUI.MC, new Vector2(-372f, 0f), new Vector2(18f, 18f));
                    r.left.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
                    r.right = HbUI.Img("right", r.rt, HbSprites.IconTri, HbTheme.TextDim);
                    HbUI.Place(r.right.rectTransform, HbUI.MR, HbUI.MC, new Vector2(-32f, 0f), new Vector2(18f, 18f));
                    if (i < 2)
                    {
                        r.bar = HbUI.Bar("bar", r.rt, HbTheme.Accent);
                        HbUI.Place(r.bar.rt, HbUI.MR, HbUI.MR, new Vector2(-146f, 0f), new Vector2(200f, 10f));
                        r.value = HbUI.Label("value", r.rt, "", HbTheme.SizeHeading, HbTheme.Text, TextAnchor.MiddleRight);
                        HbUI.Place(r.value.rectTransform, HbUI.MR, HbUI.MR, new Vector2(-56f, 0f), new Vector2(80f, 30f));
                    }
                    else
                    {
                        r.value = HbUI.Label("value", r.rt, "", HbTheme.SizeHeading, HbTheme.Text, TextAnchor.MiddleCenter);
                        HbUI.Place(r.value.rectTransform, HbUI.MR, HbUI.MC, new Vector2(-202f, 0f), new Vector2(300f, 30f));
                    }
                }
                rows.Add(r);
            }

            // 아래 키 안내
            float x = 44f;
            x = Hint(panel.rt, "↑↓", "고르기", x) + 26f;
            x = Hint(panel.rt, "←→", "바꾸기", x) + 26f;
            Hint(panel.rt, "Esc", LabelClose, x);

            rows[selected].sel = 1f;
            RefreshValues(false);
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
            HbUI.Place(k, HbUI.BL, HbUI.ML, new Vector2(x, 40f), new Vector2(kw, 30f));
            x += kw + 10f;
            var t = HbUI.Label("hint", parent, label, HbTheme.SizeSmall, HbTheme.TextDim);
            float w = Mathf.Ceil(t.preferredWidth);
            HbUI.Place(t.rectTransform, HbUI.BL, HbUI.ML, new Vector2(x, 40f), new Vector2(w + 4f, 28f));
            return x + w;
        }

        public static void Hide()
        {
            if (canvas == null) return;
            if (HbKeys.IsVisible) HbKeys.Hide();
            visible = false;
            PlayerPrefs.Save();
            Canvas c = canvas;
            canvas = null;
            HbUI.Fade(group, 0f, HbUI.FadeOutTime, () => { if (c != null) HbUI.Kill(c.gameObject); });
            Action cb = onClosed;
            onClosed = null;
            if (cb != null) cb();
        }

        /// <summary>선택을 위(-1)나 아래(+1)로 옮깁니다.</summary>
        public static void MoveSelection(int dir)
        {
            if (!visible) return;
            selected = (selected + dir + RowCount) % RowCount;
            HbTheme.Sfx(HbSfx.Move);
        }

        /// <summary>선택한 줄의 값을 줄이거나(-1) 늘립니다(+1).</summary>
        public static void Adjust(int dir)
        {
            if (!visible || dir == 0) return;
            switch (selected)
            {
                case 0:
                    SetVolume(Mathf.Round((volume + 0.1f * dir) * 10f) / 10f);
                    break;
                case 1:
                    SetMouseSensitivity(Mathf.Round((sensitivity + 0.1f * dir) * 10f) / 10f);
                    break;
                case 2:
                    fullscreen = !fullscreen;
                    PushScreen();
                    Notify();
                    break;
                case 3:
                    if (sizes.Count == 0) return;
                    sizeIndex = Mathf.Clamp(sizeIndex + dir, 0, sizes.Count - 1);
                    PushScreen();
                    Notify();
                    break;
                case 4: SetShake(!shake); break;
                case 5:
                    if (CustomLabel == null) SetTiming(!timing);
                    else
                    {
                        try { if (CustomAdjust != null) CustomAdjust(dir); }
                        catch (Exception e) { Debug.LogException(e); }
                        Notify();
                    }
                    break;
                case 6: SetOreShapes(!shapes); break;
                case RowFont: SetLargeText(!largeText); break;
                default:
                    return;
            }
            HbTheme.Sfx(HbSfx.Move);
            RefreshValues(true);
        }

        /// <summary>Enter 를 눌렀을 때: "닫기" 줄이면 닫고, 나머지는 값을 한 칸 늘립니다.</summary>
        public static void Confirm()
        {
            if (!visible) return;
            if (selected == RowCount - 1) { HbTheme.Sfx(HbSfx.Confirm); Hide(); }
            else if (selected == RowCount - 2) { HbTheme.Sfx(HbSfx.Confirm); HbKeys.Show(); }
            else if (selected >= 2) Adjust(1);
        }

        static void PushScreen()
        {
            if (!ApplyScreen || sizes.Count == 0) return;
            Vector2Int s = sizes[Mathf.Clamp(sizeIndex, 0, sizes.Count - 1)];
            try { Screen.SetResolution(s.x, s.y, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed); }
            catch (Exception e) { Debug.LogException(e); }
        }

        static void RefreshValues(bool animate)
        {
            if (rows.Count < RowCount) return;
            rows[0].bar.Set(volume, animate);
            rows[0].value.text = Mathf.RoundToInt(volume * 100f) + "%";
            rows[1].bar.Set(Mathf.InverseLerp(SensitivityMin, SensitivityMax, sensitivity), animate);
            rows[1].value.text = sensitivity.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            rows[2].value.text = fullscreen ? TextFullscreen : TextWindowed;
            Vector2Int s = sizes.Count > 0 ? sizes[Mathf.Clamp(sizeIndex, 0, sizes.Count - 1)] : new Vector2Int(Screen.width, Screen.height);
            rows[3].value.text = s.x + " × " + s.y;
            rows[4].value.text = shake ? TextOn : TextOff;
            rows[5].value.text = CustomLabel != null ? (CustomValue != null ? CustomValue() : "") : (timing ? TextOn : TextOff);
            rows[6].value.text = shapes ? TextOn : TextOff;
            rows[RowFont].value.text = largeText ? TextFontLarge : TextFontNormal;
        }

        static void Tick(float dt)
        {
            if (canvas == null || !visible) return;

#if ENABLE_LEGACY_INPUT_MANAGER
            if (Time.frameCount != showFrame && !HbKeys.IsVisible && HbKeys.closeFrame != Time.frameCount)
            {
                if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) MoveSelection(-1);
                if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) MoveSelection(1);
                if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) Adjust(-1);
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) Adjust(1);
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Confirm();
                if (Input.GetKeyDown(KeyCode.Escape)) { Hide(); return; }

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
                        if (click)
                        {
                            if (i >= RowCount - 2) { Confirm(); return; }
                            // 값 영역의 가운데보다 왼쪽을 누르면 줄이고, 오른쪽을 누르면 늘립니다.
                            Vector2 local;
                            RectTransformUtility.ScreenPointToLocalPointInRectangle(rows[i].rt, mouse, canvas.worldCamera, out local);
                            float mid = RowW * 0.5f - 202f;
                            Adjust(local.x < mid ? -1 : 1);
                        }
                        break;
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
            Color arrow = Color.Lerp(HbTheme.TextMuted, HbTheme.Accent, s);
            if (r.left != null) r.left.color = arrow;
            if (r.right != null) r.right.color = arrow;
        }

        internal static void ResetStatics()
        {
            canvas = null; group = null;
            rows.Clear(); sizes.Clear();
            onClosed = null;
            selected = 0; visible = false; loaded = false;
            showFrame = -1; sizeIndex = 0;
            volume = 0.8f; sensitivity = 1f; fullscreen = true;
            shake = true; timing = true; shapes = false; largeText = false;
            ApplyVolume = null; ApplyScreen = true; Changed = null;
            CustomLabel = null; CustomValue = null; CustomAdjust = null;
        }
    }
}
