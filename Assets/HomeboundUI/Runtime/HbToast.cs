using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    public enum HbToastKind { Info, Reward, Warn }

    /// <summary>
    /// 오른쪽 위에서 쌓였다 사라지는 알림 카드.
    /// 예: HbToast.Show("보상", "시추 가속 · 시추 설비 생산량 +30%", HbToastKind.Reward);
    /// 배경 없이 화면에 떠 있던 보상 문구를 대신합니다.
    /// </summary>
    public static class HbToast
    {
        /// <summary>카드가 떠 있는 시간(초).</summary>
        public static float Lifetime = 4.5f;
        /// <summary>동시에 보이는 최대 개수. 넘치면 오래된 것부터 닫습니다.</summary>
        public static int Max = 4;

        const float W = 440f, Gap = 10f;

        sealed class Entry
        {
            public RectTransform rt;
            public CanvasGroup group;
            public float height, y, life, slide;
            public bool closing;
            public string key;
        }

        static readonly List<Entry> entries = new List<Entry>();
        static RectTransform host;

        /// <summary>마지막으로 알림을 띄운 시각 (Time.unscaledTime).</summary>
        public static float LastShownAt = -99f;

        // ShowAfterQuiet로 미뤄 둔 알림 (Tick이 때가 되면 띄운다)
        sealed class Pending { public string caption, body; public HbToastKind kind; public System.Action onShow; public float due; }
        static readonly List<Pending> pending = new List<Pending>();

        /// <summary>방금(gap초 안에) 다른 알림이 떴으면 gap초 뒤에 띄웁니다 (한 프레임에 알림이 겹쳐 읽히지 않게). onShow는 실제로 띄울 때 부릅니다.</summary>
        public static void ShowAfterQuiet(string caption, string body, HbToastKind kind, float gap = 1.5f, System.Action onShow = null)
        {
            float now = Time.unscaledTime;
            if (now - LastShownAt >= gap && pending.Count == 0)
            {
                Show(caption, body, kind);
                if (onShow != null) onShow();
                return;
            }
            Ensure();
            float after = Mathf.Max(LastShownAt + gap, pending.Count > 0 ? pending[pending.Count - 1].due + gap : 0f);
            pending.Add(new Pending { caption = caption, body = body, kind = kind, onShow = onShow, due = after });
        }

        static void Ensure()
        {
            // HUD가 새로 만들어졌다면(HbHud.Rebuild) 알림 자리도 새 HUD 위에 다시 만듭니다.
            RectTransform layer = HbHud.OverlayLayer;
            if (host != null && host.parent == layer) return;
            entries.Clear();
            host = HbUI.Rect("toasts", layer);
            // 광물 패널 아래에서 시작. 광물 칸 밑에 잠깐 떠오르는 "+N"(HbHud.ShowDelta, 약 30px)이 알림 카드에 가리지 않게 그만큼 띄운다
            HbUI.Place(host, HbUI.TR, HbUI.TR, new Vector2(-HbTheme.Margin, -HbTheme.Margin - 58f - 40f), new Vector2(W, 10f));
            HbRuntime.AddTicker(Tick);
        }

        public static void Show(string caption, string body, HbToastKind kind = HbToastKind.Info, Sprite icon = null)
        {
            Ensure();
            LastShownAt = Time.unscaledTime;
            string key = caption + "\u0001" + body;
            // 같은 알림이 연달아 오면 새로 만들지 않고 시간을 늘립니다.
            if (entries.Count > 0 && !entries[0].closing && entries[0].key == key)
            {
                entries[0].life = Lifetime;
                HbUI.Punch(entries[0].rt, 0.04f, 0.25f);
                return;
            }

            Color accent = kind == HbToastKind.Reward ? HbTheme.Gold : kind == HbToastKind.Warn ? HbTheme.Warn : HbTheme.Accent;
            var e = new Entry { key = key, life = Lifetime, slide = 1f };
            var panel = HbUI.Panel("toast", host);
            e.rt = panel.rt;
            e.group = panel.group;
            panel.line.color = HbUI.A(accent, 0.55f);
            if (HbHud.OverlayRaised && panel.fill != null) panel.fill.color = HbUI.A(HbTheme.PanelFill, 0.98f);   // 강화 창 위: 밑의 글자가 비치지 않게

            var bar = HbUI.Img("accent", panel.rt, HbSprites.White, accent);
            var brt = bar.rectTransform;
            brt.anchorMin = new Vector2(0f, 0f); brt.anchorMax = new Vector2(0f, 1f); brt.pivot = new Vector2(0f, 0.5f);
            brt.offsetMin = new Vector2(8f, 10f); brt.offsetMax = new Vector2(12f, -10f);

            float textX = 26f;
            if (icon != null)
            {
                var ic = HbUI.Img("icon", panel.rt, icon, Color.white);
                ic.preserveAspect = true;
                HbUI.Place(ic.rectTransform, HbUI.ML, HbUI.ML, new Vector2(22f, 0f), new Vector2(46f, 46f));
                textX = 80f;
            }
            float textW = W - textX - 18f;

            // 제목 한 단계 작게(SizeSmall), 본문은 24px(SizeBody). 긴 본문은 줄을 바꾸고 카드 높이를 글에 맞춘다
            float capH = Mathf.Ceil(HbTheme.SizeSmall * 1.25f);
            var cap = HbUI.Label("caption", panel.rt, caption, HbTheme.SizeSmall, accent, TextAnchor.UpperLeft, true);
            HbUI.Place(cap.rectTransform, HbUI.TL, HbUI.TL, new Vector2(textX, -10f), new Vector2(textW, capH));

            float bodyY = 10f + capH + 2f;
            var txt = HbUI.Label("body", panel.rt, body, HbTheme.SizeBody, HbTheme.Text, TextAnchor.UpperLeft);
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            HbUI.Place(txt.rectTransform, HbUI.TL, HbUI.TL, new Vector2(textX, -bodyY), new Vector2(textW, 32f));
            float bodyH = Mathf.Max(30f, Mathf.Ceil(txt.preferredHeight));
            txt.rectTransform.sizeDelta = new Vector2(textW, bodyH);

            e.height = Mathf.Max(icon != null ? 70f : 0f, bodyY + bodyH + 12f);
            HbUI.Place(e.rt, HbUI.TR, HbUI.TR, new Vector2(80f, 0f), new Vector2(W, e.height));
            e.group.alpha = 0f;
            e.y = 0f;
            entries.Insert(0, e);

            HbTween.Run(0.32f, k => { e.slide = 1f - k; e.group.alpha = k; }, null, HbEase.OutCubic, 0f, e);
            HbTheme.Sfx(HbSfx.Toast);

            int alive = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].closing) continue;
                alive++;
                if (alive > Max) Close(entries[i]);
            }
        }

        /// <summary>떠 있는 알림을 모두 닫습니다.</summary>
        public static void ClearAll()
        {
            if (host == null || !HbHud.IsBuilt || host.parent != HbHud.OverlayLayer) { entries.Clear(); return; }
            for (int i = 0; i < entries.Count; i++) Close(entries[i]);
        }

        static void Close(Entry e)
        {
            if (e.closing) return;
            e.closing = true;
            HbTween.KillOwner(e);
            if (e.group == null) return; // 이미 파괴된 카드
            float a0 = e.group.alpha;
            HbTween.Run(0.25f, k => { e.group.alpha = a0 * (1f - k); e.slide = 0.5f * k; }, () =>
            {
                entries.Remove(e);
                if (e.rt != null) HbUI.Kill(e.rt.gameObject);
            }, HbEase.InQuad, 0f, e);
        }

        static void Tick(float dt)
        {
            if (host == null) return;
            if (pending.Count > 0 && Time.unscaledTime >= pending[0].due)
            {
                var p = pending[0];
                pending.RemoveAt(0);
                Show(p.caption, p.body, p.kind);
                if (p.onShow != null) p.onShow();
            }
            float target = 0f;
            float lerp = 1f - Mathf.Exp(-dt * 14f);
            for (int i = 0; i < entries.Count; i++)
            {
                Entry e = entries[i];
                if (e.rt == null) continue;
                if (!e.closing)
                {
                    e.life -= dt;
                    if (e.life <= 0f) Close(e);
                }
                e.y = Mathf.Lerp(e.y, target, lerp);
                e.rt.anchoredPosition = new Vector2(80f * e.slide, -e.y);
                if (!e.closing) target += e.height + Gap;
            }
        }

        internal static void ResetStatics()
        {
            entries.Clear();
            host = null;
        }
    }
}
