using System;
using System.Collections.Generic;
using UnityEngine;

namespace HbUiKit
{
    /// <summary>
    /// 강화의 갈림길: 기지 단계를 올릴 때 둘 중 하나만 고릅니다(설계안 3장).
    /// 고른 것은 이번 회차 동안 유지되고, 회차가 끝나면 ResetRun() 으로 지웁니다.
    ///
    ///   HbForks.Offer(HbForks.Haul, pick => { /* 1 = 가, 2 = 나 */ });   // 기지 1 → 2단계가 된 순간
    ///   if (HbForks.Picked(HbForks.Haul) == 1) 화물한도 *= 1.5f;          // 효과는 원본에서 적용합니다
    ///
    /// 이 클래스는 "무엇을 골랐는지"만 기억합니다. 효과의 숫자는 원본 코드가 정합니다.
    /// </summary>
    public static class HbForks
    {
        public const string Haul = "haul", Dig = "dig", Earn = "earn";

        public sealed class Fork
        {
            public string id, caption, heading;
            public HbChoiceCard a, b;
        }

        public static readonly List<Fork> All = new List<Fork>();
        /// <summary>고를 때마다 불립니다 (갈림길 id, 1 또는 2).</summary>
        public static event Action<string, int> Picking;

        const string Pref = "hb.fork.";

        /// <summary>갈림길 하나를 등록합니다. 같은 id 가 있으면 바꿉니다.</summary>
        public static void Define(string id, string caption, string heading, HbChoiceCard a, HbChoiceCard b)
        {
            Fork f = Find(id, false);
            if (f == null) { f = new Fork { id = id }; All.Add(f); }
            f.caption = caption; f.heading = heading; f.a = a; f.b = b;
        }

        /// <summary>설계안 3장의 세 갈림길.</summary>
        public static void DefineDefaults()
        {
            Define(Haul, "기지 2단계", "나르는 방식을 고르세요",
                new HbChoiceCard("큰 화물칸", "화물 한도 +50%\n\n한 번에 많이 싣고 옵니다. 가득 차면 느려지는 것은 그대로입니다.", "손으로 하는 쪽"),
                new HbChoiceCard("가벼운 선체", "화물로 느려지는 정도가 절반\n\n가득 실어도 빠르게 돌아옵니다. 한도는 그대로입니다.", "맡겨 두는 쪽"));
            Define(Dig, "기지 3단계", "캐는 방식을 고르세요",
                new HbChoiceCard("정밀 타격", "완벽 구간이 넓어지고\n완벽 타격이 2배에서 2.5배로\n\n박자를 맞출수록 많이 캡니다.", "손으로 하는 쪽"),
                new HbChoiceCard("자동 드릴", "누르고 있는 채굴이 2배 빨라짐\n\n박자를 맞추지 않아도 꾸준히 캡니다.", "맡겨 두는 쪽"));
            Define(Earn, "기지 4단계", "버는 방식을 고르세요",
                new HbChoiceCard("현장 정제", "직접 제출한 광물의 연료 효율 +40%\n\n내가 나른 만큼 더 빨리 돌아갑니다.", "손으로 하는 쪽"),
                new HbChoiceCard("무인 기지", "시추 설비와 드론의 생산량 +80%\n\n자리를 비운 사이에 더 많이 쌓입니다.", "맡겨 두는 쪽"));
        }

        static Fork Find(string id, bool ensure = true)
        {
            if (ensure && All.Count == 0) DefineDefaults();
            for (int i = 0; i < All.Count; i++) if (All[i].id == id) return All[i];
            return null;
        }

        /// <summary>이번 회차에 고른 쪽. 0 = 아직 안 고름, 1 = 가, 2 = 나.</summary>
        public static int Picked(string id) { return Mathf.Clamp(PlayerPrefs.GetInt(Pref + id, 0), 0, 2); }

        /// <summary>고른 쪽의 이름. 안 골랐으면 null. 강화 창의 잠김 설명에 쓸 수 있습니다.</summary>
        public static string PickedName(string id)
        {
            Fork f = Find(id);
            int p = Picked(id);
            return f == null || p == 0 ? null : p == 1 ? f.a.title : f.b.title;
        }

        /// <summary>화면 없이 바로 정합니다(저장 불러오기, 테스트).</summary>
        public static void Pick(string id, int choice)
        {
            choice = Mathf.Clamp(choice, 0, 2);
            PlayerPrefs.SetInt(Pref + id, choice);
            if (choice != 0 && Picking != null)
            {
                try { Picking(id, choice); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>
        /// 고르기 화면을 띄웁니다. 이미 골랐으면 화면 없이 그 값으로 done 을 부르고 false 를 돌려줍니다.
        /// </summary>
        public static bool Offer(string id, Action<int> done = null)
        {
            Fork f = Find(id);
            if (f == null) return false;
            int already = Picked(id);
            if (already != 0) { if (done != null) done(already); return false; }
            HbChoice.Show(f.caption, f.heading, new[] { f.a, f.b }, index =>
            {
                Pick(id, index + 1);
                HbToast.Show(f.caption, (index == 0 ? f.a.title : f.b.title) + " 을(를) 골랐습니다", HbToastKind.Reward);
                if (done != null) done(index + 1);
            });
            return true;
        }

        /// <summary>회차가 끝났을 때: 고른 것을 모두 지웁니다.</summary>
        public static void ResetRun()
        {
            if (All.Count == 0) DefineDefaults();
            for (int i = 0; i < All.Count; i++) PlayerPrefs.DeleteKey(Pref + All[i].id);
        }

        internal static void ResetStatics() { All.Clear(); Picking = null; }
    }

    /// <summary>
    /// 회차 보상: 지구에 도착할 때마다 세 장 중 하나를 골라 다음 회차로 가져갑니다(설계안 6장).
    /// 고른 것은 계속 쌓입니다.
    ///
    ///   HbPerks.Offer(3, id => 다음_회차_시작());        // 회차 요약 화면을 닫은 뒤
    ///   화물한도 *= 1f + HbPerks.Value(HbPerks.Cargo);    // 0.1씩 쌓여 최대 0.5
    /// </summary>
    public static class HbPerks
    {
        public const string Road = "road", Arm = "arm", Cargo = "cargo", Fuel = "fuel", Eye = "eye", Drone = "drone", Memory = "memory";

        public sealed class Perk
        {
            public string id, name, body;
            public int maxLevel;
            /// <summary>한 번 고를 때마다 Value 에 더해지는 양.</summary>
            public float step;
        }

        public static readonly List<Perk> All = new List<Perk>();
        public static string Caption = "귀환 보상", Heading = "다음 탐사에 가져갈 것을 고르세요";
        public static string LevelText = "지금 {0} / {1}단계";
        /// <summary>내놓을 카드를 뽑는 난수의 씨앗. 0이면 매번 다릅니다.</summary>
        public static int Seed = 0;

        const string Pref = "hb.perk.";
        static System.Random rng;

        public static void Define(string id, string name, string body, int maxLevel, float step)
        {
            Perk p = Find(id, false);
            if (p == null) { p = new Perk { id = id }; All.Add(p); }
            p.name = name; p.body = body; p.maxLevel = maxLevel; p.step = step;
        }

        /// <summary>설계안 6장의 일곱 가지.</summary>
        public static void DefineDefaults()
        {
            Define(Road, "낯익은 길", "시작할 때 암석 기지가 한 단계 더 지어져 있습니다", 2, 1f);
            Define(Arm, "단련된 팔", "채굴의 밝은 구간이 6도 넓어집니다", 4, 6f);
            Define(Cargo, "넉넉한 짐칸", "화물 한도 +10%", 5, 0.1f);
            Define(Fuel, "예비 연료", "귀환 연료를 10% 채운 채로 시작합니다", 3, 0.1f);
            Define(Eye, "밝은 눈", "스캔 범위 +15%", 4, 0.15f);
            Define(Drone, "부지런한 드론", "자동 생산 +20%", 5, 0.2f);
            Define(Memory, "NOVA의 기억", "잠긴 강화의 조건이 처음부터 보입니다", 1, 1f);
        }

        static Perk Find(string id, bool ensure = true)
        {
            if (ensure && All.Count == 0) DefineDefaults();
            for (int i = 0; i < All.Count; i++) if (All[i].id == id) return All[i];
            return null;
        }

        /// <summary>지금까지 이 보상을 고른 횟수.</summary>
        public static int Level(string id)
        {
            Perk p = Find(id);
            return p == null ? 0 : Mathf.Clamp(PlayerPrefs.GetInt(Pref + id, 0), 0, p.maxLevel);
        }

        /// <summary>쌓인 효과의 크기 (고른 횟수 × step). 예: Cargo 를 세 번 골랐으면 0.3</summary>
        public static float Value(string id)
        {
            Perk p = Find(id);
            return p == null ? 0f : Level(id) * p.step;
        }

        /// <summary>화면 없이 한 단계 올립니다. 이미 최대면 false.</summary>
        public static bool Add(string id)
        {
            Perk p = Find(id);
            if (p == null || Level(id) >= p.maxLevel) return false;
            PlayerPrefs.SetInt(Pref + id, Level(id) + 1);
            return true;
        }

        /// <summary>아직 최대가 아닌 보상 가운데 count 장을 무작위로 뽑습니다.</summary>
        public static List<Perk> Draw(int count)
        {
            if (All.Count == 0) DefineDefaults();
            if (rng == null) rng = Seed != 0 ? new System.Random(Seed) : new System.Random();
            var pool = new List<Perk>();
            for (int i = 0; i < All.Count; i++) if (Level(All[i].id) < All[i].maxLevel) pool.Add(All[i]);
            var picked = new List<Perk>();
            while (picked.Count < count && pool.Count > 0)
            {
                int k = rng.Next(pool.Count);
                picked.Add(pool[k]);
                pool.RemoveAt(k);
            }
            return picked;
        }

        /// <summary>
        /// 보상 고르기 화면을 띄웁니다. 고르면 한 단계 올리고 그 id 로 done 을 부릅니다.
        /// 모두 최대라 내놓을 것이 없으면 화면 없이 done(null) 을 부르고 false 를 돌려줍니다.
        /// </summary>
        public static bool Offer(int count = 3, Action<string> done = null)
        {
            List<Perk> draw = Draw(count);
            if (draw.Count == 0) { if (done != null) done(null); return false; }
            var cards = new HbChoiceCard[draw.Count];
            for (int i = 0; i < cards.Length; i++)
                cards[i] = new HbChoiceCard(draw[i].name, draw[i].body, string.Format(LevelText, Level(draw[i].id), draw[i].maxLevel));
            HbChoice.Show(Caption, Heading, cards, index =>
            {
                Add(draw[index].id);
                if (done != null) done(draw[index].id);
            });
            return true;
        }

        /// <summary>쌓인 보상을 모두 지웁니다(저장 초기화).</summary>
        public static void ResetAll()
        {
            if (All.Count == 0) DefineDefaults();
            for (int i = 0; i < All.Count; i++) PlayerPrefs.DeleteKey(Pref + All[i].id);
        }

        internal static void ResetStatics() { All.Clear(); rng = null; Seed = 0; }
    }
}
