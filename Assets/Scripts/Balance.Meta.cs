// 메타 진행 수치 (Balance의 일부): 회차 보상 유물, 도전 과제 보상, 무한 모드 목표. 이 파일은 메타 진행 담당만 고친다
public static partial class Balance
{
    // ---------- 회차 보상 유물 (RunEnd.cs): 연구 카드 둘 + 유물 카드 둘 가운데 하나. 유물은 고른 그 회차(곧 시작할 탐사)에만 ----------
    //   영구 연구 +1과 맞서도록 '이번 탐사의 규칙'을 바꾼다. 번호는 세이브(relicRun, relicPrevOffer)에 남으므로 뒤에만 붙인다
    //   0 '선견': 이번 탐사의 갈림길이 강화 한 번 먼저 열린다 (나르는·스캔 방식은 출발하자마자)
    //   1 '보급 상자': 첫 기지/탐사선 강화 비용만큼의 광물을 창고에 넣어 둔다 (첫 강화 1회 무료)
    //   2 '확장 모듈': 화물칸 강화 +1레벨 (거저, 회차 최대 레벨 안에서. 화물칸 레벨은 다음 탐사에도 남는다)
    //   3 '방호 부표': 이번 탐사에서 재해에 맞아 화물을 잃는 일을 RelicAegisHits번 막는다
    //   4 '두 갈래': 이번 탐사의 '캐는 방식' 갈림길에서 카드를 두 장 고른다 (두 효과가 함께 붙는다)
    //   5 '지름길 항로': 이번 탐사의 1단계 목표를 면제하고 2단계 목표를 줄인다 (대신 덜 캐서 항성 데이터가 조금 준다)
    //   6 '데이터 코어': 이번 탐사를 끝낼 때 받는 항성 데이터 ×RelicDataMul
    //   7 '과적 허가': 이번 탐사의 화물 한도 ×RelicOverloadCargoMul, 대신 재해로 잃는 화물 ×RelicOverloadLossMul
    public const int RelicCount = 8, RelicEarlyFork = 0, RelicFreeEvolve = 1, RelicCargo = 2, RelicAegis = 3, RelicTwinPath = 4,
        RelicShortcut = 5, RelicDataCore = 6, RelicOverload = 7;
    public static readonly string[] RelicNames = { "선견", "보급 상자", "확장 모듈", "방호 부표", "두 갈래", "지름길 항로", "데이터 코어", "과적 허가" };
    public const int RelicOfferCount = 2;              // 회차 보상에 나오는 유물 카드 수 (직전 회차에 나온 유물은 빼고 시드로 뽑는다)
    public const int RelicAegisHits = 6;               // 방호 부표가 막는 재해 피해 횟수 (sim 4차: 3번은 연구 +1보다 약함)
    public const int RelicTwinFork = ForkDig;          // 두 갈래가 두 장을 고르게 하는 갈림길
    public static readonly double[] RelicShortcutGoalMul = { 0, 0.75 };   // 지름길 항로: 1·2단계 목표 배율 (그 뒤 단계는 그대로)
    public const double RelicDataMul = 1.15;           // 데이터 코어 (sim 기준 2~3회차 +6~8개: 연구 1레벨 값 + 생산 배율 StarMul 몫)
    public const double RelicOverloadCargoMul = 1.5, RelicOverloadLossMul = 1.5;

    // ---------- 도전 과제 보상 (Achievements.cs) ----------
    // 달성하면 지금 세이브에 항성 데이터를 준다: 이 세이브의 한 탐사 최고 항성 데이터 × AchievementGainShare (최소 AchievementStarDataMin).
    //   예전 +1은 연구 비용(2×1.6^L) 중반 이후 의미가 없었다. sim 기준 1회차 21개 → 4개, 무한 모드 50개 → 10개.
    //   쓸 수 있는 양에만 더한다 (생산 배율 StarMul에는 넣지 않는다)
    public const double AchievementGainShare = 0.2, AchievementStarDataMin = 1;
    // 시간 과제: '20분'(아무 탐사)과 '궤도 위의 일상'(무한 탐사). sim 무한 탐사 6~8분(최적 플레이) → 실제 1.5~2배라 15분은 잘 짠 판이면 닿는다
    public const int AchSpeedrunSeconds = 20 * 60, AchFreeFastSeconds = 15 * 60;

    // ---------- 무한 모드 목표 사다리 (GameState.EndlessGoals, RunEnd.Records.cs) ----------
    //   엔딩 뒤 탐사를 끝낼 때마다 확인한다. 이루면 한 번만, 이 세이브의 한 탐사 최고 항성 데이터 × rewardMul을 준다.
    //   sim(Tools/balance_sim.py): 무한 탐사 한 판 6~8분, 탐사마다 데이터 35 → 84. 누적 300은 무한 탐사 5번 즈음, 600은 10번 즈음.
    //   순서는 세이브의 비트(SaveData.ladderDone)이므로 뒤에만 붙인다
    public struct EndlessGoal
    {
        public string name;
        public int freeRuns;        // 끝낸 무한 탐사 수 (0이면 이 조건 없음)
        public double dataTotal;    // 지금까지 받은 항성 데이터 합계 (0이면 이 조건 없음)
        public double rewardMul;    // 보상 = 최고 데이터 × 이 값
    }
    public static readonly EndlessGoal[] EndlessGoals =
    {
        new EndlessGoal { name = "첫 무한 항로",   freeRuns = 1,  rewardMul = 0.5 },
        new EndlessGoal { name = "세 번의 항해",   freeRuns = 3,  rewardMul = 0.75 },
        new EndlessGoal { name = "데이터 300",     dataTotal = 300, rewardMul = 1.0 },
        new EndlessGoal { name = "다섯 번의 항해", freeRuns = 5,  rewardMul = 1.0 },
        new EndlessGoal { name = "일곱 번의 항해", freeRuns = 7,  rewardMul = 1.25 },
        new EndlessGoal { name = "데이터 600",     dataTotal = 600, rewardMul = 1.5 },
        new EndlessGoal { name = "열두 번의 항해", freeRuns = 12, rewardMul = 2.0 },
    };
}
