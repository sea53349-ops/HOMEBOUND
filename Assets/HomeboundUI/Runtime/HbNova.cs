using System.Collections.Generic;

namespace HbUiKit
{
    /// <summary>
    /// NOVA 의 "상황에 반응하는 한마디"를 관리합니다. 같은 종류의 말은 한동안 다시 하지 않고,
    /// 다른 대사가 나오는 중이면 끼어들지 않습니다.
    ///
    ///   HbNova.React(HbNova.ScanEmpty);     // 스캔했는데 아무것도 없을 때
    ///   HbNova.Set("lowHealth", HbMood.Worried, "조심하세요.", "그러다 큰일 나요.");   // 상황 추가 또는 대사 바꾸기
    ///
    /// 대사는 원본의 말투에 맞게 Set 으로 바꿔 쓰세요. 들어 있는 문장은 예시입니다.
    /// </summary>
    public static class HbNova
    {
        public const string ScanEmpty = "scanEmpty";         // 스캔했는데 아무것도 없음
        public const string CargoFullMine = "cargoFullMine"; // 화물이 가득 찼는데 계속 캐려 함
        public const string CargoAlmost = "cargoAlmost";     // 화물 80%
        public const string FuelHalf = "fuelHalf";           // 귀환 연료 50%
        public const string FuelFull = "fuelFull";           // 귀환 연료 100%
        public const string CruiseFirst = "cruiseFirst";     // 처음 가는 행성으로 순항 중
        public const string Revisit = "revisit";             // 다시 찾은 행성
        public const string Idle = "idle";                   // 한참 가만히 있음
        public const string Loaded = "loaded";               // 불러오기 직후

        /// <summary>말하는 이의 이름.</summary>
        public static string Speaker = "NOVA";
        /// <summary>반응 대사를 한 번 하면 이 시간(초) 사이의 무작위 시간 동안 다른 반응 대사를 하지 않습니다.</summary>
        public static float CooldownMin = 60f, CooldownMax = 90f;
        /// <summary>같은 상황의 말을 다시 하기까지의 최소 시간(초).</summary>
        public static float SameKeyCooldown = 180f;

        class Entry
        {
            public string mood;
            public string[] lines;
            public int next;
            public float readyAt;
        }

        static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
        static readonly System.Random rng = new System.Random(5);
        static float quietUntil;
        static bool defaults;

        /// <summary>상황 key 의 표정과 대사를 정합니다. 대사가 여러 줄이면 부를 때마다 차례로 돌아가며 말합니다.</summary>
        public static void Set(string key, string mood, params string[] lines)
        {
            EnsureDefaults();
            entries[key] = new Entry { mood = mood, lines = lines ?? new string[0] };
        }

        /// <summary>
        /// 상황 key 의 한마디를 합니다. 쿨다운 중이거나 다른 대사가 나오는 중이면 하지 않고 false 를 돌려줍니다.
        /// force 를 주면 쿨다운을 무시합니다(연료 100% 처럼 꼭 말해야 하는 순간).
        /// </summary>
        public static bool React(string key, bool force = false)
        {
            EnsureDefaults();
            Entry e;
            if (key == null || !entries.TryGetValue(key, out e) || e.lines.Length == 0) return false;
            float now = HbRuntime.Now;
            if (!force && (now < quietUntil || now < e.readyAt || HbDialogue.IsBusy)) return false;
            string line = e.lines[e.next % e.lines.Length];
            e.next++;
            e.readyAt = now + SameKeyCooldown;
            quietUntil = now + CooldownMin + (float)rng.NextDouble() * (CooldownMax - CooldownMin);
            HbDialogue.SayMood(Speaker, line, e.mood);
            return true;
        }

        /// <summary>쿨다운을 없앱니다. 불러오기 직후나 새 회차를 시작할 때 부릅니다.</summary>
        public static void ResetCooldowns()
        {
            quietUntil = 0f;
            foreach (var kv in entries) kv.Value.readyAt = 0f;
        }

        static void EnsureDefaults()
        {
            if (defaults) return;
            defaults = true;
            entries[ScanEmpty] = new Entry { mood = HbMood.Smug, lines = new[] { "깨끗하네요. 광물만 빼고요.", "아무것도 없어요. 제 탓은 아닙니다." } };
            entries[CargoFullMine] = new Entry { mood = HbMood.Normal, lines = new[] { "더 넣을 데가 없다니까요.", "화물칸은 늘어나지 않아요. 기지부터 다녀오시죠." } };
            entries[CargoAlmost] = new Entry { mood = HbMood.Worried, lines = new[] { "슬슬 돌아갈 생각은 있으신 거죠?" } };
            entries[FuelHalf] = new Entry { mood = HbMood.Smug, lines = new[] { "반 왔습니다. 반 남았다는 뜻이기도 하고요." } };
            entries[FuelFull] = new Entry { mood = HbMood.Happy, lines = new[] { "연료가 다 찼어요! 이제 정말 집에 갈 수 있습니다." } };
            entries[CruiseFirst] = new Entry { mood = HbMood.Worried, lines = new[] { "저기 보이죠? 예쁘다고 방심하면 안 됩니다." } };
            entries[Revisit] = new Entry { mood = HbMood.Normal, lines = new[] { "또 여기네요. 정들겠어요." } };
            entries[Idle] = new Entry { mood = HbMood.Normal, lines = new[] { "…저 혼자 일하는 기분인데요.", "쉬는 것도 일이긴 하죠. 조금만요." } };
            entries[Loaded] = new Entry { mood = HbMood.Happy, lines = new[] { "다시 오셨네요. 자리는 그대로 지켜 놨습니다." } };
        }

        internal static void ResetStatics()
        {
            entries.Clear();
            defaults = false;
            quietUntil = 0f;
            Speaker = "NOVA";
            CooldownMin = 60f; CooldownMax = 90f; SameKeyCooldown = 180f;
        }
    }
}
