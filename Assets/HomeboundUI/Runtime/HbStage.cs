using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HbUiKit
{
    /// <summary>
    /// 3D 물체에 붙이는 짧은 연출 모음입니다. 물체(Transform)는 원본의 것을 그대로 넘기면 됩니다.
    ///
    ///   HbStage.MineHit(ore.transform, 몇번째, 총몇번);   // 찌그러짐 + 멈칫 + 흔들림 + 불꽃 + 올라가는 음높이
    ///   HbStage.ScanReveal(플레이어위치, 광물위치들, 링속도, i => 빛기둥켜기(i));
    ///   HbStage.SwapModel(옛모델, 새모델);                  // 강화 때 모델 교체
    ///   HbStage.Burst(위치, 색);  HbStage.Ring(위치, 색);  HbStage.SpendText(위치, 120);
    ///
    /// 불꽃과 링은 화면 위(2D)에 그립니다. 월드 좌표를 화면으로 옮길 때 HbWorldFx.Camera(비우면 Camera.main)를 씁니다.
    /// </summary>
    public static class HbStage
    {
        /// <summary>
        /// 음높이를 바꿔 효과음을 재생하는 함수(파일 이름, 음높이 배율). 원본의 재생 함수에 연결하세요.
        /// 비워 두면 HbTheme.PlaySfx 로 음높이 없이 재생합니다.
        /// </summary>
        public static Action<string, float> PlayPitched;

        /// <summary>연달아 칠 때 한 번에 올리는 반음 수와, 더 올리지 않는 상한(반음).</summary>
        public static float SemitonesPerStep = 1f;
        public static float MaxSemitones = 7f;

        static readonly Dictionary<Transform, Vector3> baseScale = new Dictionary<Transform, Vector3>();
        static readonly Dictionary<Transform, HbTweenHandle> squashing = new Dictionary<Transform, HbTweenHandle>();
        static readonly System.Random rng = new System.Random(23);
        static readonly Color[] FestiveColors = { new Color(1f, 0.82f, 0.30f), new Color(0.30f, 0.92f, 0.96f), Color.white };

        static float Rand(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

        // ── 소리 ─────────────────────────────────────────────

        /// <summary>step 번째(0부터) 소리의 음높이 배율. 반음씩 올라가다 상한에서 멈춥니다. jitter 는 ± 흔들림(0.05 = 5%).</summary>
        public static float Pitch(int step, float jitter = 0f)
        {
            float semis = Mathf.Min(Mathf.Max(0, step) * SemitonesPerStep, MaxSemitones);
            return Mathf.Pow(2f, semis / 12f) * (1f + Rand(-jitter, jitter));
        }

        /// <summary>음높이를 바꿔 효과음을 재생합니다.</summary>
        public static void Sfx(string id, float pitch = 1f)
        {
            if (PlayPitched != null)
            {
                try { PlayPitched(id, pitch); }
                catch (Exception e) { Debug.LogException(e); }
            }
            else HbTheme.Sfx(id);
        }

        // ── 찌그러짐 ─────────────────────────────────────────

        /// <summary>
        /// 물체가 0.12초 동안 찌그러졌다 돌아옵니다(높이 0.9배 → 1.05배 → 1배). amount 를 키우면 더 크게.
        /// 연달아 불러도 원래 크기를 기억하고 있어 크기가 틀어지지 않습니다.
        /// </summary>
        public static void Squash(Transform t, float amount = 1f, float duration = 0.12f)
        {
            if (t == null) return;
            Forget();
            HbTweenHandle old;
            if (squashing.TryGetValue(t, out old) && old != null && old.Alive) { old.Kill(); t.localScale = baseScale[t]; }
            Vector3 b = t.localScale;
            baseScale[t] = b;
            squashing[t] = HbTween.Run(duration, k =>
            {
                if (t == null) return;
                float s = k < 0.3f ? Mathf.Lerp(1f, 0.9f, k / 0.3f)
                    : k < 0.65f ? Mathf.Lerp(0.9f, 1.05f, (k - 0.3f) / 0.35f)
                    : Mathf.Lerp(1.05f, 1f, (k - 0.65f) / 0.35f);
                float y = 1f + (s - 1f) * amount, xz = 1f - (s - 1f) * amount * 0.6f;
                t.localScale = new Vector3(b.x * xz, b.y * y, b.z * xz);
            }, () => { if (t != null) t.localScale = b; }, HbEase.Linear);
        }

        static void Forget()
        {
            // 지워진 물체의 기록을 치웁니다.
            if (baseScale.Count < 32) return;
            var dead = new List<Transform>();
            foreach (var kv in baseScale) if (kv.Key == null) dead.Add(kv.Key);
            for (int i = 0; i < dead.Count; i++) { baseScale.Remove(dead[i]); squashing.Remove(dead[i]); }
        }

        /// <summary>물체의 보이는 부분의 가운데(월드 좌표). 그릴 것이 없으면 물체의 위치.</summary>
        public static Vector3 Center(Transform t)
        {
            if (t == null) return Vector3.zero;
            Renderer[] rs = t.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return t.position;
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b.center;
        }

        // ── 채굴 ─────────────────────────────────────────────

        /// <summary>
        /// 곡괭이가 광물에 맞은 순간. hit 은 이 광물을 몇 번째 치는지(1부터), hitsTotal 은 깨지는 데 필요한 횟수.
        /// 광물이 찌그러지고, 화면이 멈칫하고 흔들리고, 불꽃이 튀고, pick_hit 이 칠 때마다 반음씩 올라갑니다.
        /// 마지막 한 방(hit >= hitsTotal)은 더 세게, 링과 harvest 소리가 더해집니다.
        /// </summary>
        public static void MineHit(Transform ore, int hit, int hitsTotal, Color? sparkColor = null)
        {
            bool last = hitsTotal > 0 && hit >= hitsTotal;
            Color c = sparkColor ?? HbTheme.Gold;
            Squash(ore, last ? 1.8f : 1f);
            HbScreenFx.HitStop(last ? 0.07f : 0.04f);
            HbScreenFx.Shake(last ? 0.10f : 0.05f, 0.18f);
            Sfx((hit & 1) == 0 ? "pick_hit_b" : "pick_hit", Pitch(hit - 1, 0.015f));
            if (ore == null) return;
            Burst(Center(ore), c, last ? 16 : 6, last ? 170f : 100f);
            if (last)
            {
                Ring(ore.position, c, 260f);
                Sfx("harvest_" + (hit & 1), 1f);
            }
        }

        // ── 스캔 ─────────────────────────────────────────────

        /// <summary>
        /// 스캔 링이 퍼져 나가는 속도에 맞춰 광물을 차례로 드러냅니다.
        /// origin 은 스캔을 쏜 위치, targets 는 찾은 광물들의 위치, ringSpeed 는 링이 퍼지는 속도(월드 단위/초).
        /// 링이 닿는 순간마다 reveal(번호)가 불리고(거기서 빛기둥을 켜세요) scan_find 가 반음씩 올라가며 납니다.
        /// 하나도 없으면 nothing 이 0.5초 뒤에 불립니다. 돌려주는 값은 마지막 광물이 드러나는 시간(초).
        /// </summary>
        public static float ScanReveal(Vector3 origin, IList<Vector3> targets, float ringSpeed, Action<int> reveal, Action nothing = null, float maxDelay = 2.5f)
        {
            int n = targets == null ? 0 : targets.Count;
            if (n == 0)
            {
                HbTween.Delay(0.5f, () => { Sfx("scan_cooldown", 0.8f); if (nothing != null) nothing(); });
                return 0.5f;
            }
            var order = new int[n];
            var dist = new float[n];
            for (int i = 0; i < n; i++) { order[i] = i; dist[i] = Vector3.Distance(origin, targets[i]); }
            Array.Sort(dist, order);
            float lastDelay = 0f;
            for (int k = 0; k < n; k++)
            {
                int index = order[k], rank = k;
                // 링이 닿는 시간. 가까이 붙은 광물끼리도 소리가 겹치지 않게 최소 간격을 둡니다.
                float delay = Mathf.Min(dist[k] / Mathf.Max(0.01f, ringSpeed), maxDelay);
                if (k > 0) delay = Mathf.Max(delay, lastDelay + 0.07f);
                lastDelay = delay;
                Vector3 pos = targets[index];
                HbTween.Delay(delay, () =>
                {
                    if (reveal != null) reveal(index);
                    Ring(pos, HbTheme.Accent, 150f);
                    Sfx("scan_find", Pitch(rank));
                });
            }
            return lastDelay;
        }

        // ── 제출 ─────────────────────────────────────────────

        /// <summary>
        /// 광물 종류마다 gap 초 간격으로 each(번호)를 부릅니다. amounts[i] 가 0 인 종류는 건너뜁니다.
        /// each 안에서 그 종류의 제출 연출(다리의 OnCargoSubmitted)을 부르면 "차례로 쏟아붓는" 느낌이 됩니다.
        /// </summary>
        public static void Staggered(IList<int> amounts, Action<int> each, float gap = 0.15f)
        {
            if (amounts == null || each == null) return;
            int slot = 0;
            for (int i = 0; i < amounts.Count; i++)
            {
                if (amounts[i] <= 0) continue;
                int index = i, order = slot++;
                if (order == 0) each(index);
                else HbTween.Delay(order * gap, () => each(index));
            }
        }

        // ── 강화: 모델 교체 ──────────────────────────────────

        /// <summary>
        /// 강화로 모델이 바뀌는 순간(1초 안). 번쩍 → 옛 모델이 0.85배로 줄어듦 → 새 모델이 1.15배에서 1배로 튕기며 등장(0.35초)
        /// → 링과 불꽃. newModel 은 꺼 둔 채로 넘기면 알맞은 순간에 켜집니다. 둘이 같은 물체여도 됩니다(그때는 swapped 에서 겉모습을 바꾸세요).
        /// swapped 는 모델이 바뀌는 프레임에 불립니다.
        /// </summary>
        public static void SwapModel(Transform oldModel, Transform newModel, Action swapped = null, Color? color = null)
        {
            Color c = color ?? HbTheme.Accent;
            Vector3 oldScale = oldModel != null ? oldModel.localScale : Vector3.one;
            Vector3 newScale = newModel != null ? newModel.localScale : Vector3.one;
            bool same = oldModel == newModel;
            if (!same && newModel != null) newModel.gameObject.SetActive(false);
            HbScreenFx.Flash(Color.white, 0.3f, 0.35f);
            Sfx("build", 1f);
            HbTween.Run(0.14f, k =>
            {
                if (oldModel != null) oldModel.localScale = oldScale * Mathf.Lerp(1f, 0.85f, k);
            }, () =>
            {
                if (oldModel != null)
                {
                    oldModel.localScale = oldScale;
                    if (!same) oldModel.gameObject.SetActive(false);
                }
                if (swapped != null) swapped();
                if (newModel == null) return;
                newModel.gameObject.SetActive(true);
                Vector3 at = newModel.position;
                Ring(at, c, 420f);
                Burst(Center(newModel), c, 20, 240f);
                HbScreenFx.Shake(0.08f, 0.25f);
                Sfx("upgrade", 1f);
                HbTween.Run(0.35f, k =>
                {
                    if (newModel != null) newModel.localScale = newScale * Mathf.LerpUnclamped(1.15f, 1f, k);
                }, () => { if (newModel != null) newModel.localScale = newScale; }, HbEase.OutBack);
            }, HbEase.InQuad);
        }

        // ── 불꽃, 링, 글자 ───────────────────────────────────

        /// <summary>월드의 한 지점에서 불꽃 조각이 사방으로 튀었다 떨어지며 사라집니다. radius 는 화면 픽셀(1080 기준).</summary>
        public static void Burst(Vector3 worldPos, Color color, int count = 8, float radius = 110f)
        {
            Vector2 local;
            if (HbWorldFx.ToLocal(worldPos, out local)) SpawnBurst(local, color, count, radius, false);
        }

        /// <summary>화면 좌표(픽셀) 기준 버전.</summary>
        public static void BurstScreen(Vector2 screenPos, Color color, int count = 8, float radius = 110f)
        {
            Vector2 local;
            if (HbWorldFx.ScreenToLocal(screenPos, out local)) SpawnBurst(local, color, count, radius, false);
        }

        /// <summary>
        /// 축하 폭죽. 크기와 수명이 제각각인 조각이 세 가지 색으로 0.8초 안에 터졌다 아래로 떨어지며 사라집니다.
        /// 목표 달성이나 강화 완료처럼 큰 순간에 화면 좌표로 부릅니다.
        /// </summary>
        public static void CelebrateScreen(Vector2 screenPos, int count = 34, float radius = 300f)
        {
            Vector2 local;
            if (HbWorldFx.ScreenToLocal(screenPos, out local)) SpawnBurst(local, Color.white, count, radius, true);
        }

        public static void Celebrate(Vector3 worldPos, int count = 34, float radius = 300f)
        {
            Vector2 local;
            if (HbWorldFx.ToLocal(worldPos, out local)) SpawnBurst(local, Color.white, count, radius, true);
        }

        // 불꽃 조각 풀: 채굴 타격마다 Image 7~14개를 만들고 지우지 않게, 다 쓴 조각은 숨겨 두었다가 다시 쓴다
        static readonly Stack<Image> sparkPool = new Stack<Image>();
        const int SparkPoolMax = 96;

        static Image TakeSpark(Color c)
        {
            Transform layer = HbHud.FxLayer;
            while (sparkPool.Count > 0)
            {
                Image img = sparkPool.Pop();
                if (img == null || img.transform.parent != layer) { if (img != null) HbUI.Kill(img.gameObject); continue; }   // HUD를 다시 만들었다
                img.sprite = HbSprites.Dot;
                img.color = c;
                img.rectTransform.localScale = Vector3.one;
                img.rectTransform.localRotation = Quaternion.identity;
                img.gameObject.SetActive(true);
                img.transform.SetAsLastSibling();
                return img;
            }
            return HbUI.Img("spark", layer, HbSprites.Dot, c);
        }

        static void ReturnSpark(Image img)
        {
            if (img == null) return;
            if (sparkPool.Count >= SparkPoolMax) { HbUI.Kill(img.gameObject); return; }
            img.gameObject.SetActive(false);
            sparkPool.Push(img);
        }

        static void SpawnBurst(Vector2 local, Color color, int count, float radius, bool festive)
        {
            for (int i = 0; i < count; i++)
            {
                // 일반 불꽃은 받은 색에 흰색을 조금만 섞고 반투명으로 (채굴 불꽃이 너무 밝았다)
                Color c = festive ? FestiveColors[i % FestiveColors.Length] : HbUI.A(Color.Lerp(color, Color.white, Rand(0f, 0.15f)), 0.7f);
                Image img = TakeSpark(c);
                img.raycastTarget = false;
                RectTransform rt = img.rectTransform;
                float size = festive ? Rand(8f, 22f) : Rand(7f, 15f);
                HbUI.Place(rt, HbUI.MC, HbUI.MC, local, new Vector2(size, size));
                float ang = Rand(0f, Mathf.PI * 2f);
                float reach = radius * Rand(0.35f, 1f);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang) * 0.85f + 0.25f) * reach;
                float fall = radius * (festive ? Rand(0.5f, 1.1f) : Rand(0.25f, 0.6f));
                float life = festive ? Rand(0.45f, 0.8f) : Rand(0.28f, 0.5f);
                HbTween.Run(life, k =>
                {
                    float o = HbTween.Evaluate(HbEase.OutCubic, k);
                    rt.anchoredPosition = local + dir * o + new Vector2(0f, -fall * k * k);
                    float s = 1f - k * 0.6f;
                    rt.localScale = new Vector3(s, s, 1f);
                    img.color = HbUI.A(c, c.a * (1f - Mathf.Pow(k, 3f)));
                }, () => ReturnSpark(img), HbEase.Linear);
            }
        }

        /// <summary>월드의 한 지점에서 링 하나가 퍼지며 사라집니다. size 는 다 퍼졌을 때의 지름(화면 픽셀, 1080 기준).</summary>
        public static void Ring(Vector3 worldPos, Color color, float size = 200f)
        {
            Vector2 local;
            if (HbWorldFx.ToLocal(worldPos, out local)) SpawnRing(local, color, size);
        }

        public static void RingScreen(Vector2 screenPos, Color color, float size = 200f)
        {
            Vector2 local;
            if (HbWorldFx.ScreenToLocal(screenPos, out local)) SpawnRing(local, color, size);
        }

        static void SpawnRing(Vector2 local, Color color, float size)
        {
            Image img = HbUI.Img("ring", HbHud.FxLayer, HbSprites.Ring, color);
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            HbUI.Place(rt, HbUI.MC, HbUI.MC, local, new Vector2(size, size * 0.42f)); // 바닥에 누운 링처럼 납작하게
            HbTween.Run(0.5f, k =>
            {
                float s = Mathf.Lerp(0.15f, 1f, k);
                rt.localScale = new Vector3(s, s, 1f);
                img.color = HbUI.A(color, 0.9f * (1f - k * k));
            }, () => HbUI.Kill(rt.gameObject), HbEase.OutCubic);
        }

        /// <summary>쓴 만큼 "-N" 이 떠오릅니다. 업그레이드를 살 때 광물이 줄어든 것을 보여 줍니다.</summary>
        public static void SpendText(Vector3 worldPos, long amount)
        {
            if (amount > 0) HbWorldFx.FloatText(worldPos, "-" + HbUI.Num(amount), HbTheme.Warn);
        }

        public static void SpendTextScreen(Vector2 screenPos, long amount)
        {
            if (amount > 0) HbWorldFx.FloatTextScreen(screenPos, "-" + HbUI.Num(amount), HbTheme.Warn);
        }

        internal static void ResetStatics()
        {
            baseScale.Clear(); squashing.Clear(); sparkPool.Clear();
            PlayPitched = null;
            SemitonesPerStep = 1f; MaxSemitones = 7f;
        }
    }
}
