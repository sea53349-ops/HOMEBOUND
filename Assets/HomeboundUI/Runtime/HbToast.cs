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
        /// <summary>오른쪽 알림 칸의 폭. 화면 위 가운데에 놓는 띠(재해 경고 등)는 이 칸에 닿지 않게 폭을 줄입니다.</summary>
        public const float ColumnWidth = W;
        /// <summary>가운데 창(강화·연구) 바깥에 알림을 둘 때 필요한 최소 폭. 이보다 좁으면 창이 닫힐 때까지 알림을 미룹니다.</summary>
        const float DockMinW = 220f;
        static float hostRoom = -2f;   // 알림 자리를 마지막으로 맞춘 HbHud.SideRoom (-1 보통 자리)

        sealed class Entry
        {
            public RectTransform rt;
            public CanvasGroup group;
            public float height, y, life, slide;
            public float keep = 1f;   // 이 카드가 차지하는 자리 비율. 닫히는 동안 1 → 0으로 줄어 아래 카드가 부드럽게 올라온다
            public bool closing;
            public string key;
        }

        static readonly List<Entry> entries = new List<Entry>();
        static RectTransform host;

        /// <summary>마지막으로 알림을 띄운 시각 (Time.unscaledTime).</summary>
        public static float LastShownAt = -99f;

        // ShowAfterQuiet로 미뤄 둔 알림 (Tick이 때가 되면 띄운다)
        sealed class Pending { public string caption, body; public HbToastKind kind; public Sprite icon; public System.Action onShow; public float due; }
        static readonly List<Pending> pending = new List<Pending>();

        /// <summary>아직 띄우지 않고 기다리는 알림 수 (ShowAfterQuiet 대기, 가운데 창 때문에 미룬 알림).</summary>
        public static int PendingCount { get { return pending.Count; } }

        // 가운데 창이 떠 있고 바깥 자리가 모자라 알림을 미루는 중인가 (HbHud.SetCenterWindow)
        //   카드 고르기(HbChoice)가 떠 있는 동안도 미룬다: 카드가 화면 양옆까지 차서 알림이 카드 그림을 가렸다 (이어하기 보상 카드 위 '도전 과제 보상')
        static bool Held { get { if (HbChoice.IsVisible) return true; float r = HbHud.SideRoom; return r >= 0f && r < DockMinW; } }

        /// <summary>방금(gap초 안에) 다른 알림이 떴으면 gap초 뒤에 띄웁니다 (한 프레임에 알림이 겹쳐 읽히지 않게). onShow는 실제로 띄울 때 부릅니다.</summary>
        public static void ShowAfterQuiet(string caption, string body, HbToastKind kind, float gap = 1.5f, System.Action onShow = null)
        {
            float now = Time.unscaledTime;
            if (!Held && now - LastShownAt >= gap && pending.Count == 0)
            {
                Show(caption, body, kind);
                if (onShow != null) onShow();
                return;
            }
            // 미룬 알림은 Tick이 띄운다. 여기서는 화면을 만들지 않는다 (HUD가 아직 없어도 줄을 세울 수 있게)
            HbRuntime.AddTicker(Tick);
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
            hostRoom = -2f;
            PlaceHost();
            HbRuntime.AddTicker(Tick);
        }

        // 알림 자리: 보통은 광물 패널 아래(광물 칸 밑에 잠깐 떠오르는 "+N"(HbHud.ShowDelta, 약 30px)이 가리지 않게 그만큼 띄운다).
        // 가운데 창(강화·연구)이 떠 있으면 창 오른쪽 바깥 맨 위. 자리가 바뀌면 그보다 넓게 만든 카드는 닫는다 (창의 머리글·테두리를 덮지 않게)
        static void PlaceHost()
        {
            float room = HbHud.SideRoom;
            if (host == null || Mathf.Abs(room - hostRoom) < 0.5f) return;
            hostRoom = room;
            bool dock = room >= DockMinW;
            float w = dock ? Mathf.Min(W, room) : W;
            HbUI.Place(host, HbUI.TR, HbUI.TR, new Vector2(-HbTheme.Margin, dock ? -HbTheme.Margin : -HbTheme.Margin - 58f - 40f), new Vector2(w, 10f));
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].rt != null && entries[i].rt.sizeDelta.x > w + 0.5f) Close(entries[i]);
        }

        static float CardWidth()
        {
            float room = HbHud.SideRoom;
            return room >= DockMinW ? Mathf.Min(W, room) : W;
        }

        // "(Lv 3)", "Lv 12"처럼 떨어지면 안 되는 묶음의 공백을 줄바꿈 없는 공백으로 바꾼다 (예전: '(Lv' 다음에서 줄이 바뀌어 '3)'만 다음 줄)
        static readonly System.Text.RegularExpressions.Regex KeepTogetherRx =
            new System.Text.RegularExpressions.Regex(@"(?<=\bLv\.?) (?=[0-9])");

        /// <summary>줄이 바뀌면 안 되는 묶음("Lv 3")의 공백을 줄바꿈 없는 공백(U+00A0)으로 바꿉니다.</summary>
        public static string KeepTogether(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf(' ') < 0) return s;
            return KeepTogetherRx.Replace(s, m => m.Value.Replace(' ', '\u00A0'));
        }

        public static void Show(string caption, string body, HbToastKind kind = HbToastKind.Info, Sprite icon = null)
        {
            body = KeepTogether(body);
            if (Held)
            {
                // 가운데 창 바깥 자리가 모자라다: 창이 닫힌 뒤에 띄운다 (창의 목록·설명 위에 알림을 덮지 않는다)
                HbRuntime.AddTicker(Tick);
                pending.Add(new Pending { caption = caption, body = body, kind = kind, icon = icon, due = 0f });
                return;
            }
            Ensure();
            PlaceHost();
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
            float cw = CardWidth();
            float textW = cw - textX - 18f;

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
            HbUI.Place(e.rt, HbUI.TR, HbUI.TR, new Vector2(80f, 0f), new Vector2(cw, e.height));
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

        /// <summary>떠 있는 알림을 모두 닫고, 기다리던 알림(ShowAfterQuiet 대기, 창 때문에 미룬 것)도 버립니다.</summary>
        public static void ClearAll()
        {
            pending.Clear();   // 비우지 않으면 화면을 바꾼 뒤(새 회차·타이틀) 이전 판의 알림이 늦게 떴다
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
            // 먼저 다 사라진 뒤에 자리를 내준다: 함께 줄이면 아래 카드가 반쯤 보이는 닫히는 카드 위로 올라와 글자가 겹쳐 보였다 (7차 아트 점검, 눈보라 캡처)
            HbTween.Run(0.36f, k => { float f = Mathf.Clamp01(k / 0.55f); e.group.alpha = a0 * (1f - f); e.slide = 0.5f * f; e.keep = 1f - Mathf.Clamp01((k - 0.55f) / 0.45f); }, () =>
            {
                entries.Remove(e);
                if (e.rt != null) HbUI.Kill(e.rt.gameObject);
            }, HbEase.InQuad, 0f, e);
        }

        static void Tick(float dt)
        {
            // 기다리던 알림: 때가 됐고 가운데 창이 막고 있지 않으면 하나씩 (미뤄 둔 여러 개가 한 프레임에 겹쳐 뜨지 않게 0.3초 간격)
            if (pending.Count > 0 && !Held && Time.unscaledTime >= pending[0].due && Time.unscaledTime - LastShownAt >= 0.3f)
            {
                var p = pending[0];
                pending.RemoveAt(0);
                Show(p.caption, p.body, p.kind, p.icon);
                if (p.onShow != null) p.onShow();
            }
            if (host == null) return;
            // 카드 고르기 중: 이미 떠 있던 알림(고르기 직전에 뜬 것)도 숨기고 남은 시간을 멈춘다. 고르기가 끝나면 다시 보인다
            bool choosing = HbChoice.IsVisible;
            if (host.gameObject.activeSelf == choosing) host.gameObject.SetActive(!choosing);
            if (choosing) return;
            PlaceHost();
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
                // 닫히는 카드도 사라질 때까지 제 자리를 (줄어들며) 차지한다: 예전에는 바로 자리를 내줘 새 카드·아래 카드가 사라지는 카드 위에 겹쳐 그려졌다
                target += (e.height + Gap) * (e.closing ? e.keep : 1f);
            }
        }

        internal static void ResetStatics()
        {
            entries.Clear();
            pending.Clear();
            host = null;
            hostRoom = -2f;
        }
    }
}
