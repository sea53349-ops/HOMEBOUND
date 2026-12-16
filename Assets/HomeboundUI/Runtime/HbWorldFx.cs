using System;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 3D 화면의 한 지점에서 시작하는 UI 연출.
    ///
    ///   FloatText  : 광물 위로 "+3" 같은 숫자가 떠오름
    ///   FlyToCargo : 캔 광물 아이콘이 왼쪽 아래 화물칸으로 날아감 (채굴했을 때)
    ///   FlyOre     : 광물 아이콘이 오른쪽 위 보유량 숫자로 날아감 (기지에 제출했을 때)
    ///
    /// 위치는 월드 좌표로 주면 됩니다. 카메라는 Camera 에 지정하거나, 비우면 Camera.main 을 씁니다.
    /// 화면 좌표(픽셀)로 주고 싶으면 이름 끝에 Screen 이 붙은 함수를 쓰세요.
    /// </summary>
    public static class HbWorldFx
    {
        /// <summary>월드 좌표를 화면 좌표로 바꿀 카메라. 비우면 Camera.main.</summary>
        public static Camera Camera;

        enum Target { OreCounter, Cargo }

        static readonly System.Random rng = new System.Random(7);

        static Camera Cam()
        {
            if (Camera != null) return Camera;
            return UnityEngine.Camera.main;
        }

        internal static bool ToLocal(Vector3 worldPos, out Vector2 local)
        {
            local = Vector2.zero;
            Camera cam = Cam();
            if (cam == null) return false;
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0f) return false; // 카메라 뒤
            return ScreenToLocal(sp, out local);
        }

        internal static bool ScreenToLocal(Vector2 screenPos, out Vector2 local)
        {
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(HbHud.FxLayer, screenPos, HbHud.Canvas.worldCamera, out local);
        }

        static float Rand(float min, float max)
        {
            return min + (float)rng.NextDouble() * (max - min);
        }

        // ── 떠오르는 글자 ────────────────────────────────────

        /// <summary>월드의 한 지점 위로 글자가 떠올랐다 사라집니다. 예: FloatText(ore.position, "+3", HbTheme.Gold)</summary>
        public static void FloatText(Vector3 worldPos, string text, Color color, int size = 28)
        {
            FloatText(worldPos, text, color, size, null);
        }

        /// <summary>
        /// 월드 지점 버전 + 자리 이름(slot). 같은 slot 의 글자가 아직 떠 있으면 그것을 지우고 새로 띄웁니다 (강화 이름처럼 연달아 뜨는 글자가 서로 겹치지 않게).
        /// 월드 지점에서 뜨는 글자는 화면 위 HUD 띠(목표·연료·광물 패널)와 오른쪽 알림 칸, 아래 행성 이동 바에 닿지 않는 자리로 당겨집니다.
        /// </summary>
        public static void FloatText(Vector3 worldPos, string text, Color color, int size, string slot)
        {
            Vector2 local;
            if (!ToLocal(worldPos, out local)) return;
            if (!string.IsNullOrEmpty(slot))
            {
                RectTransform old;
                if (slots.TryGetValue(slot, out old) && old != null) { HbTween.KillOwner(old); HbUI.Kill(old.gameObject); }
            }
            RectTransform rt = SpawnText(local, text, color, size, true);
            if (!string.IsNullOrEmpty(slot)) slots[slot] = rt;
        }

        static readonly System.Collections.Generic.Dictionary<string, RectTransform> slots = new System.Collections.Generic.Dictionary<string, RectTransform>();

        // 떠오르는 글자가 들어갈 수 있는 화면 안쪽 (캔버스 단위, 1920x1080 기준 가장자리에서 잰 값)
        //   위: 연료 패널(Margin + 66)과 광물 패널 아래 + 간격 → 130. 아래: 행성 이동 바·키 안내 위 → 200.
        //   양옆: 화면 밖으로 나가지 않게만 (광물 옆에서 뜬 "+N"이 광물에서 멀어지지 않게)
        const float SafeTop = 130f, SafeBottom = 200f, SafeSide = HbTheme.Margin, Rise = 80f;
        /// <summary>화면 위에서 더 비워 둘 높이(px). 게임이 위쪽에 큰 띠(재해 경고)를 띄운 동안 그 아래 끝까지를 적는다 (0 = 없음).
        /// 예전: 강화 이름 "화물칸 Lv 2"가 경고 띠 뒤에 비쳐 띠 글자와 겹쳐 보였다</summary>
        public static float TopReserve;

        /// <summary>화면 좌표(픽셀) 기준 버전.</summary>
        public static void FloatTextScreen(Vector2 screenPos, string text, Color color, int size = 28)
        {
            Vector2 local;
            if (ScreenToLocal(screenPos, out local)) SpawnText(local, text, color, size, false);
        }

        static RectTransform SpawnText(Vector2 local, string text, Color color, int size, bool keepInside = false)
        {
            Text t = HbUI.Label("float", HbHud.FxLayer, text, size, color, TextAnchor.MiddleCenter, true);
            RectTransform rt = t.rectTransform;
            Vector2 start = local + new Vector2(Rand(-14f, 14f), 0f);
            float tw = Mathf.Max(300f, Mathf.Ceil(t.preferredWidth) + 8f);
            if (keepInside)
            {
                // 떠오른 끝(위로 Rise, 튀는 크기 1.2배)까지 안쪽에 머물게 시작점을 당긴다. 예전: 기지 위 7m의 강화 이름이 연료 막대 위로 올라가 화면 위 끝에서 잘렸다
                Rect area = HbHud.FxLayer.rect;
                float halfH = Mathf.Ceil(t.preferredHeight) * 0.6f, halfW = Mathf.Ceil(t.preferredWidth) * 0.6f;
                float top = area.yMax - Mathf.Max(SafeTop, TopReserve) - Rise - halfH, bottom = area.yMin + SafeBottom + halfH;
                float left = area.xMin + SafeSide + halfW, right = area.xMax - SafeSide - halfW;
                if (top >= bottom) start.y = Mathf.Clamp(start.y, bottom, top);
                start.x = left <= right ? Mathf.Clamp(start.x, left, right) : (area.xMin + area.xMax) * 0.5f;
            }
            HbUI.Place(rt, HbUI.MC, HbUI.MC, start, new Vector2(tw, 40f));
            HbTween.Run(1.1f, k =>
            {
                // k 는 시간 그대로(Linear). 위치만 감속시키고, 투명도는 끝에서 빠르게 빠지게 합니다.
                rt.anchoredPosition = start + new Vector2(0f, 80f * HbTween.Evaluate(HbEase.OutCubic, k));
                float pop = k < 0.12f ? Mathf.Lerp(0.6f, 1.2f, k / 0.12f) : Mathf.Lerp(1.2f, 1f, Mathf.Clamp01((k - 0.12f) / 0.18f));
                rt.localScale = new Vector3(pop, pop, 1f);
                t.color = HbUI.A(color, 1f - Mathf.Pow(k, 4f));
            }, () => HbUI.Kill(rt.gameObject), HbEase.Linear, 0f, rt);
            return rt;
        }

        // ── 날아가는 광물 ────────────────────────────────────

        /// <summary>
        /// 광물 아이콘 여러 개가 월드의 한 지점에서 튀어나와 HUD 오른쪽 위의 보유량 칸으로 날아갑니다.
        /// 마지막 조각이 닿을 때 onArrive 가 불리므로, 거기서 HbHud.SetOre 로 숫자를 올리면
        /// "들어와서 숫자가 오른다"는 흐름이 눈에 보입니다. 기지에 화물을 제출하는 순간에 어울립니다.
        /// </summary>
        public static void FlyOre(int oreIndex, Vector3 worldPos, int pieces = 3, Action onArrive = null)
        {
            Vector2 local;
            Fly(Target.OreCounter, oreIndex, ToLocal(worldPos, out local), local, pieces, onArrive);
        }

        /// <summary>화면 좌표(픽셀) 기준 버전.</summary>
        public static void FlyOreScreen(int oreIndex, Vector2 screenPos, int pieces = 3, Action onArrive = null)
        {
            Vector2 local;
            Fly(Target.OreCounter, oreIndex, ScreenToLocal(screenPos, out local), local, pieces, onArrive);
        }

        /// <summary>
        /// 광물 아이콘이 월드의 한 지점에서 튀어나와 HUD 왼쪽 아래의 화물칸으로 날아갑니다.
        /// 채굴한 순간에 어울립니다. onArrive 에서 HbHud.SetCargo 를 올리면 도착과 함께 숫자가 오릅니다.
        /// </summary>
        public static void FlyToCargo(int oreIndex, Vector3 worldPos, int pieces = 3, Action onArrive = null)
        {
            Vector2 local;
            Fly(Target.Cargo, oreIndex, ToLocal(worldPos, out local), local, pieces, onArrive);
        }

        /// <summary>화면 좌표(픽셀) 기준 버전.</summary>
        public static void FlyToCargoScreen(int oreIndex, Vector2 screenPos, int pieces = 3, Action onArrive = null)
        {
            Vector2 local;
            Fly(Target.Cargo, oreIndex, ScreenToLocal(screenPos, out local), local, pieces, onArrive);
        }

        static void Fly(Target target, int oreIndex, bool hasPoint, Vector2 from, int pieces, Action onArrive)
        {
            RectTransform icon = HbHud.OreIconRect(oreIndex);
            RectTransform targetRt = target == Target.Cargo ? HbHud.CargoRect() : icon;
            if (!hasPoint || targetRt == null)
            {
                // 화면 밖이거나 카메라가 없으면 연출 없이 바로 완료 처리합니다.
                if (onArrive != null) onArrive();
                return;
            }
            RectTransform layer = HbHud.FxLayer;
            Vector2 to = layer.InverseTransformPoint(targetRt.position);
            if (target == Target.Cargo) to += new Vector2(-targetRt.rect.width * 0.5f + 30f, 26f); // 화물 글자 근처
            Image src = icon != null ? icon.GetComponent<Image>() : null;
            pieces = Mathf.Clamp(pieces, 1, 8);

            for (int i = 0; i < pieces; i++)
            {
                bool last = i == pieces - 1;
                Image img = HbUI.Img("fly", layer, src != null ? src.sprite : HbSprites.Dot, src != null ? src.color : Color.white);
                img.preserveAspect = true;
                RectTransform rt = img.rectTransform;
                HbUI.Place(rt, HbUI.MC, HbUI.MC, from, new Vector2(40f, 40f));

                // 먼저 사방으로 튀었다가(burst) 곡선을 그리며 목표로 빨려 들어갑니다.
                Vector2 burst = from + new Vector2(Rand(-70f, 70f), Rand(20f, 90f));
                Vector2 ctrl = Vector2.Lerp(burst, to, 0.35f) + new Vector2(Rand(-60f, 60f), Rand(40f, 120f));
                float delay = i * 0.05f;
                HbTween.Run(0.22f, k =>
                {
                    rt.anchoredPosition = Vector2.LerpUnclamped(from, burst, k);
                    float s = Mathf.Lerp(0.4f, 1f, k);
                    rt.localScale = new Vector3(s, s, 1f);
                }, () =>
                {
                    HbTween.Run(0.5f, k =>
                    {
                        float u = 1f - k;
                        rt.anchoredPosition = u * u * burst + 2f * u * k * ctrl + k * k * to;
                        float s = Mathf.Lerp(1f, 0.7f, k);
                        rt.localScale = new Vector3(s, s, 1f);
                    }, () =>
                    {
                        HbUI.Kill(rt.gameObject);
                        if (target == Target.Cargo) HbHud.PulseCargo();
                        else HbHud.PulseOre(oreIndex);
                        HbTheme.Sfx(HbSfx.Collect);
                        if (last && onArrive != null) onArrive();
                    }, HbEase.InQuad);
                }, HbEase.OutCubic, delay);
            }
        }

        internal static void ResetStatics()
        {
            Camera = null;
            slots.Clear();
        }
    }
}
