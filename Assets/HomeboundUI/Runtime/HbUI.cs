using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>패널 한 장(바탕 + 테두리 + 선택적 모서리 장식/글로우).</summary>
    public sealed class HbPanel
    {
        public RectTransform rt;
        public Image glow, fill, line, brackets;
        public CanvasGroup group;
    }

    /// <summary>진행 막대. 값이 바뀌면 부드럽게 따라가고, Flash 로 잠깐 번쩍일 수 있습니다.</summary>
    public sealed class HbBar
    {
        public RectTransform rt;
        public Image back, fill, flash;
        float shown = -1f;
        HbTweenHandle tween;

        public float Value { get { return shown; } }

        public void Set(float value, bool animate = true)
        {
            value = Mathf.Clamp01(value);
            if (tween != null) tween.Kill();
            if (!animate || shown < 0f)
            {
                Apply(value);
                return;
            }
            float from = shown;
            if (Mathf.Abs(from - value) < 0.0005f) { Apply(value); return; }
            tween = HbTween.Run(0.45f, k => Apply(Mathf.Lerp(from, value, k)), null, HbEase.OutCubic, 0f, this);
        }

        void Apply(float v)
        {
            shown = v;
            if (fill == null) return;
            fill.enabled = v > 0.002f;
            var frt = fill.rectTransform;
            frt.anchorMin = new Vector2(0f, 0f);
            frt.anchorMax = new Vector2(v, 1f);
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
        }

        public void SetColor(Color c)
        {
            if (fill != null) fill.color = c;
        }

        public void Flash(Color c, float duration = 0.5f)
        {
            if (flash == null) return;
            HbTween.KillOwner(flash);
            flash.enabled = true;
            HbTween.Run(duration, k => flash.color = HbUI.A(c, 0.85f * (1f - k)), () => flash.enabled = false,
                HbEase.OutQuad, 0f, flash);
        }
    }

    /// <summary>
    /// UI 부품을 만드는 도우미. 원본 코드에서 새 화면(업그레이드 창 등)을 만들 때도
    /// 이 함수들을 쓰면 같은 모양이 됩니다.
    /// </summary>
    public static class HbUI
    {
        /// <summary>
        /// 테스트/캡처용. 값이 있으면 캔버스를 이 카메라에 그립니다(Screen Space - Camera).
        /// 평소에는 비워 두세요(Screen Space - Overlay).
        /// </summary>
        public static Camera CaptureCamera;

        /// <summary>키트가 캔버스를 만들 때마다 불립니다. 정렬 레이어 등을 원본 규칙에 맞추고 싶을 때 씁니다.</summary>
        public static Action<Canvas> OnCanvasCreated;

        static readonly Dictionary<Transform, HbTweenHandle> punches = new Dictionary<Transform, HbTweenHandle>();

        public static readonly Vector2 TL = new Vector2(0f, 1f), TC = new Vector2(0.5f, 1f), TR = new Vector2(1f, 1f);
        public static readonly Vector2 ML = new Vector2(0f, 0.5f), MC = new Vector2(0.5f, 0.5f), MR = new Vector2(1f, 0.5f);
        public static readonly Vector2 BL = new Vector2(0f, 0f), BC = new Vector2(0.5f, 0f), BR = new Vector2(1f, 0f);

        public static Canvas CreateCanvas(string name, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var canvas = go.AddComponent<Canvas>();
            if (CaptureCamera != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = CaptureCamera;
                canvas.planeDistance = 1f;
            }
            else canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = HbTheme.ReferenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = HbTheme.CanvasMatch;

            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
            if (OnCanvasCreated != null) OnCanvasCreated(canvas);
            return canvas;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>한 점에 고정: anchor 위치를 기준으로 pos 만큼 떨어진 곳에 size 크기로 놓습니다.</summary>
        public static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        /// <summary>부모를 꽉 채우되 사방으로 여백을 둡니다(음수면 바깥으로 넘침).</summary>
        public static void Fill(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>
        /// 그림이 부모를 빈틈없이 덮도록 크기를 맞춥니다(넘치는 쪽은 화면 밖으로 잘림). 화면 비율이 그림과 달라도 찌그러지지 않습니다.
        /// zoom 을 1보다 크게 주면 그만큼 확대합니다(배경을 느리게 키우는 연출용). 화면 크기가 바뀔 수 있으면 매 프레임 불러도 됩니다.
        /// </summary>
        public static void Cover(RectTransform rt, Sprite sprite, float zoom = 1f)
        {
            if (rt == null) return;
            var parent = rt.parent as RectTransform;
            Vector2 ps = parent != null ? parent.rect.size : Vector2.zero;
            if (ps.x < 1f || ps.y < 1f) ps = HbTheme.ReferenceResolution; // 캔버스가 아직 크기를 잡기 전
            float aspect = (sprite != null && sprite.rect.height > 0f) ? sprite.rect.width / sprite.rect.height : ps.x / ps.y;
            Vector2 size = (ps.x / ps.y) > aspect ? new Vector2(ps.x, ps.x / aspect) : new Vector2(ps.y * aspect, ps.y);
            Vector2 mid = new Vector2(0.5f, 0.5f);
            rt.anchorMin = mid; rt.anchorMax = mid; rt.pivot = mid;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = size * Mathf.Max(1f, zoom);
        }

        public static Image Img(string name, Transform parent, Sprite sprite, Color color)
        {
            var rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            img.type = (sprite != null && sprite.border.sqrMagnitude > 0f) ? Image.Type.Sliced : Image.Type.Simple;
            return img;
        }

        public static Text Label(string name, Transform parent, string text, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, bool title = false, bool shadow = true)
        {
            var rt = Rect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = title ? HbTheme.GetTitleFont() : HbTheme.GetBodyFont();
            t.fontStyle = title ? HbTheme.TitleStyle : FontStyle.Normal;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.supportRichText = true;
            t.text = text ?? "";
            if (shadow)
            {
                var s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = HbTheme.Shadow;
                s.effectDistance = new Vector2(1.5f, -1.5f);
                s.useGraphicAlpha = true;
            }
            return t;
        }

        public static HbPanel Panel(string name, Transform parent, bool brackets = false, bool glow = false)
        {
            var p = new HbPanel();
            p.rt = Rect(name, parent);
            p.group = p.rt.gameObject.AddComponent<CanvasGroup>();
            p.group.blocksRaycasts = false;
            p.group.interactable = false;
            if (glow)
            {
                p.glow = Img("glow", p.rt, HbSprites.ChamferGlow, A(HbTheme.Accent, 0f));
                float g = -HbSprites.GlowPad;
                Fill(p.glow.rectTransform, g, g, g, g);
            }
            p.fill = Img("fill", p.rt, HbSprites.ChamferFill, HbTheme.PanelFill);
            Fill(p.fill.rectTransform);
            p.line = Img("line", p.rt, HbSprites.ChamferLine, A(HbTheme.Line, HbTheme.LineAlpha));
            Fill(p.line.rectTransform);
            if (brackets)
            {
                p.brackets = Img("brackets", p.rt, HbSprites.Brackets, HbTheme.Line);
                Fill(p.brackets.rectTransform);
            }
            return p;
        }

        public static HbBar Bar(string name, Transform parent, Color fillColor, bool rounded = true)
        {
            var b = new HbBar();
            b.rt = Rect(name, parent);
            Sprite sp = rounded ? HbSprites.RoundFill : HbSprites.White;
            b.back = Img("back", b.rt, sp, HbTheme.BarBack);
            Fill(b.back.rectTransform);
            b.fill = Img("fill", b.rt, sp, fillColor);
            b.flash = Img("flash", b.rt, sp, new Color(1f, 1f, 1f, 0f));
            Fill(b.flash.rectTransform);
            b.flash.enabled = false;
            b.Set(0f, false);
            return b;
        }

        /// <summary>키 표시(예: [Space]). 글자 길이에 맞춰 폭이 정해집니다.</summary>
        public static RectTransform KeyCap(Transform parent, string key, float height, out float width, bool dim = false)
        {
            var rt = Rect("key", parent);
            var bg = Img("bg", rt, HbSprites.RoundFill, new Color(1f, 1f, 1f, dim ? 0.07f : 0.12f));
            Fill(bg.rectTransform);
            var ln = Img("line", rt, HbSprites.RoundLine, A(HbTheme.Line, dim ? 0.6f : 0.95f));
            Fill(ln.rectTransform);
            var t = Label("t", rt, key, Mathf.RoundToInt(height * 0.56f),
                dim ? Color.Lerp(HbTheme.TextDim, HbTheme.Text, 0.5f) : HbTheme.Text, TextAnchor.MiddleCenter, true, false);
            Fill(t.rectTransform);
            width = Mathf.Max(height, Mathf.Ceil(t.preferredWidth) + height * 0.62f);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static Color A(Color c, float alpha)
        {
            c.a = alpha;
            return c;
        }

        static readonly string[] NumSuffix = { "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc" };

        /// <summary>
        /// 화면에 적는 수. 1,000 이상은 K/M/B… 로 줄인다 (게임의 HbNum·Balance.Format과 같은 글자).
        /// 같은 화면에 "1,200"과 "1.84K"가 섞이지 않게 키트의 모든 숫자가 이 함수를 쓴다.
        /// </summary>
        public static string Num(long n)
        {
            return Num((double)n);
        }

        public static string Num(double v)
        {
            v = System.Math.Round(v);
            double a = System.Math.Abs(v);
            if (a < 1000) return v.ToString("0", CultureInfo.InvariantCulture);
            if (a < 10000) return (v / 1000).ToString("0.##", CultureInfo.InvariantCulture) + "K";
            int idx = -1;
            while (System.Math.Abs(v) >= 1000 && idx < NumSuffix.Length - 1) { v /= 1000; idx++; }
            a = System.Math.Abs(v);
            string num = a >= 100 ? v.ToString("0", CultureInfo.InvariantCulture) : a >= 10 ? v.ToString("0.#", CultureInfo.InvariantCulture) : v.ToString("0.##", CultureInfo.InvariantCulture);
            return num + NumSuffix[idx];
        }

        public static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            var go = o as GameObject;
            if (go != null) go.SetActive(false); // 파괴는 프레임 끝에 일어나므로 먼저 숨깁니다.
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        public static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                Kill(child);
            }
        }

        /// <summary>잠깐 커졌다 돌아오는 강조.</summary>
        public static void Punch(Transform t, float amount = 0.18f, float duration = 0.3f)
        {
            if (t == null) return;
            HbTweenHandle old;
            if (punches.TryGetValue(t, out old) && old != null) old.Kill();
            if (punches.Count > 128) punches.Clear(); // 파괴된 대상의 흔적 정리
            punches[t] = HbTween.Run(duration, k =>
            {
                float s = 1f + amount * (1f - k);
                t.localScale = new Vector3(s, s, 1f);
            }, () =>
            {
                t.localScale = Vector3.one;
                punches.Remove(t);
            }, HbEase.OutCubic);
        }

        public static HbTweenHandle Fade(CanvasGroup g, float to, float duration, Action done = null, float delay = 0f)
        {
            if (g == null) return null;
            HbTween.KillOwner(g);
            float from = g.alpha;
            return HbTween.Run(duration, k => g.alpha = Mathf.LerpUnclamped(from, to, k), done, HbEase.OutCubic, delay, g);
        }

        // ── 서서히 끄기 / 켜기 ──────────────────────────────
        // SetActive(false)로 바로 끄던 곳은 FadeHide, 다시 켜는 곳은 FadeShow 를 씁니다.
        // 트윈이 비스케일 시간으로 흐르므로 일시정지(timeScale 0) 중에도 사라집니다.

        /// <summary>사라지는 UI의 기본 시간(초).</summary>
        public const float FadeOutTime = 0.25f;
        /// <summary>나타나는 UI의 기본 시간(초).</summary>
        public const float FadeInTime = 0.18f;

        sealed class Hiding
        {
            public float alpha;          // 끄기 전 투명도 (다시 켤 때 되돌린다)
            public HbTweenHandle handle;
        }

        static readonly Dictionary<CanvasGroup, Hiding> hiding = new Dictionary<CanvasGroup, Hiding>();
        static readonly List<CanvasGroup> hidingDead = new List<CanvasGroup>();

        /// <summary>오브젝트의 CanvasGroup. 없으면 붙입니다(붙여도 보이는 모양은 그대로).</summary>
        public static CanvasGroup GroupOf(GameObject go)
        {
            if (go == null) return null;
            var g = go.GetComponent<CanvasGroup>();
            if (g == null) g = go.AddComponent<CanvasGroup>();
            return g;
        }

        /// <summary>지금 FadeHide 로 사라지는 중인가.</summary>
        public static bool IsHiding(GameObject go)
        {
            if (go == null) return false;
            var g = go.GetComponent<CanvasGroup>();
            Hiding h;
            return g != null && hiding.TryGetValue(g, out h) && h.handle != null && h.handle.Alive;
        }

        /// <summary>켜져 있고 사라지는 중도 아닌가. (activeSelf 대신 씁니다)</summary>
        public static bool IsShown(GameObject go)
        {
            return go != null && go.activeSelf && !IsHiding(go);
        }

        /// <summary>
        /// 서서히 투명해진 뒤 SetActive(false). 이미 꺼졌거나 사라지는 중이면 아무것도 하지 않으므로 매 프레임 불러도 됩니다.
        /// 사라지는 도중 FadeShow 를 부르면(같은 프레임 포함) 멈추고 원래대로 보입니다.
        /// </summary>
        public static void FadeHide(GameObject go, float duration = FadeOutTime)
        {
            if (go == null || !go.activeSelf) return;
            if (IsHiding(go)) return;
            var g = GroupOf(go);
            hiding.Remove(g);   // 남의 Fade 에 끊겨 남은 기록
            if (duration <= 0f || g.alpha <= 0.001f) { go.SetActive(false); return; }
            if (hiding.Count > 64) PurgeHiding();

            var h = new Hiding { alpha = g.alpha };
            hiding[g] = h;
            HbTween.KillOwner(g);
            float from = g.alpha;
            h.handle = HbTween.Run(duration, k => g.alpha = from * (1f - k), () =>
            {
                hiding.Remove(g);
                if (g == null) return;
                g.gameObject.SetActive(false);
                g.alpha = h.alpha;   // 나중에 SetActive(true)로 켜도 그대로 보이게
            }, HbEase.InQuad, 0f, g);
        }

        /// <summary>
        /// 켭니다. 사라지는 중이었으면 멈추고 원래 투명도로 되돌립니다.
        /// duration 이 0보다 크면 꺼져 있던 것을 그 시간에 걸쳐 나타나게 합니다.
        /// </summary>
        public static void FadeShow(GameObject go, float duration = 0f)
        {
            if (go == null) return;
            var g = go.GetComponent<CanvasGroup>();
            float target = -1f;
            Hiding h;
            if (g != null && hiding.TryGetValue(g, out h))
            {
                hiding.Remove(g);
                if (h.handle != null && h.handle.Alive) { h.handle.Kill(); target = h.alpha; }
            }
            bool wasOff = !go.activeSelf;
            if (wasOff) go.SetActive(true);
            if (target < 0f)
            {
                if (!wasOff) return;   // 이미 보이는 중
                if (duration <= 0f) return;
                if (g == null) g = GroupOf(go);
                target = g.alpha;
            }
            if (duration <= 0f) { g.alpha = target; return; }
            if (wasOff) g.alpha = 0f;
            Fade(g, target, duration);
        }

        /// <summary>on 이면 FadeShow, 아니면 FadeHide. 매 프레임 불러도 됩니다.</summary>
        public static void SetShown(GameObject go, bool on, float hideDuration = FadeOutTime, float showDuration = 0f)
        {
            if (on) FadeShow(go, showDuration);
            else FadeHide(go, hideDuration);
        }

        static void PurgeHiding()
        {
            hidingDead.Clear();
            foreach (var kv in hiding)
                if (kv.Key == null || kv.Value.handle == null || !kv.Value.handle.Alive) hidingDead.Add(kv.Key);
            for (int i = 0; i < hidingDead.Count; i++) hiding.Remove(hidingDead[i]);
            hidingDead.Clear();
        }

        internal static void ResetStatics()
        {
            hiding.Clear();
            punches.Clear();
            CaptureCamera = null;
            OnCanvasCreated = null;
        }
    }
}
