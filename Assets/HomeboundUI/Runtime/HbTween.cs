using System;
using System.Collections.Generic;
using UnityEngine;

namespace HbUiKit
{
    public enum HbEase { Linear, InQuad, OutQuad, InOutQuad, InCubic, OutCubic, InOutCubic, OutBack, OutQuint }

    public sealed class HbTweenHandle
    {
        internal bool dead;
        public bool Alive { get { return !dead; } }
        public void Kill() { dead = true; }
    }

    /// <summary>
    /// 아주 작은 트윈 실행기. 0→1 로 흐르는 값을 콜백에 넘겨 줍니다.
    /// 대상 오브젝트가 파괴되면 해당 트윈은 조용히 멈춥니다. (이때 onDone 은 불리지 않습니다)
    /// </summary>
    public static class HbTween
    {
        sealed class Item
        {
            public float t, dur, delay;
            public Action<float> fn;
            public Action done;
            public HbEase ease;
            public HbTweenHandle handle;
            public object owner;
        }

        static readonly List<Item> items = new List<Item>();
        static readonly Predicate<Item> isDead = x => x.handle.dead;
        static bool registered;

        public static HbTweenHandle Run(float duration, Action<float> onUpdate, Action onDone = null,
            HbEase ease = HbEase.OutCubic, float delay = 0f, object owner = null)
        {
            if (!registered) { registered = true; HbRuntime.AddTicker(Tick); }
            var it = new Item
            {
                dur = Mathf.Max(0.0001f, duration),
                fn = onUpdate,
                done = onDone,
                ease = ease,
                delay = delay,
                owner = owner,
                handle = new HbTweenHandle()
            };
            items.Add(it);
            if (delay <= 0f && onUpdate != null) SafeUpdate(it, 0f);
            return it.handle;
        }

        /// <summary>일정 시간 뒤에 한 번 실행합니다.</summary>
        public static HbTweenHandle Delay(float seconds, Action onDone, object owner = null)
        {
            return Run(0.0001f, null, onDone, HbEase.Linear, seconds, owner);
        }

        /// <summary>같은 owner 로 등록된 트윈을 모두 멈춥니다.</summary>
        public static void KillOwner(object owner)
        {
            if (owner == null) return;
            for (int i = 0; i < items.Count; i++)
                if (ReferenceEquals(items[i].owner, owner)) items[i].handle.dead = true;
        }

        static void Tick(float dt)
        {
            int n = items.Count;
            for (int i = 0; i < n; i++)
            {
                var it = items[i];
                if (it.handle.dead) continue;
                if (it.delay > 0f)
                {
                    it.delay -= dt;
                    if (it.delay > 0f) continue;
                }
                else it.t += dt;
                float k = Mathf.Clamp01(it.t / it.dur);
                if (it.fn != null) SafeUpdate(it, Evaluate(it.ease, k));
                if (k >= 1f && !it.handle.dead)
                {
                    it.handle.dead = true;
                    if (it.done != null)
                    {
                        try { it.done(); }
                        catch (MissingReferenceException) { }
                        catch (Exception e) { Debug.LogException(e); }
                    }
                }
            }
            items.RemoveAll(isDead);
        }

        static void SafeUpdate(Item it, float v)
        {
            try { it.fn(v); }
            // 움직이던 대상이 파괴된 경우입니다. 에디터에서는 MissingReferenceException,
            // 빌드에서는 NullReferenceException 으로 나타나므로 둘 다 조용히 멈춥니다.
            catch (MissingReferenceException) { it.handle.dead = true; }
            catch (NullReferenceException) { it.handle.dead = true; }
            catch (Exception e) { it.handle.dead = true; Debug.LogException(e); }
        }

        public static float Evaluate(HbEase e, float t)
        {
            switch (e)
            {
                case HbEase.InQuad: return t * t;
                case HbEase.OutQuad: return 1f - (1f - t) * (1f - t);
                case HbEase.InOutQuad: return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
                case HbEase.InCubic: return t * t * t;
                case HbEase.OutCubic: return 1f - Mathf.Pow(1f - t, 3f);
                case HbEase.InOutCubic: return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
                case HbEase.OutQuint: return 1f - Mathf.Pow(1f - t, 5f);
                case HbEase.OutBack:
                {
                    const float c1 = 1.70158f, c3 = c1 + 1f;
                    return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                }
                default: return t;
            }
        }

        internal static void ResetStatics()
        {
            items.Clear();
            registered = false;
        }
    }
}
