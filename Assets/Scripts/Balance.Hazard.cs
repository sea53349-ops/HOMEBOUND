// 재해 수치 (Balance의 일부). 이 파일은 재해 담당만 고친다. 드론 재사용 대기(DroneCooldowns)는 Balance.cs
public static partial class Balance
{
    // 회차별 재해 변주. 칸: 1회차, 2회차, 3회차 이상(무한 모드 포함)
    public static readonly float[] HazardRunIntervalMul = { 1f, 0.8f, 0.7f };   // 낙하·분출·번개 간격 배율 (작을수록 잦다)
    public static readonly float[] HazardRunRadiusMul = { 1f, 1.1f, 1.2f };     // 낙하·분출·번개 원 크기 배율
    public static readonly int[] HazardRunRareDeposits = { 0, 0, 1 };           // 재해 중에만 드러나는 금빛 희귀 매장지 수
    public const double HazardRareYieldMul = 3.0;                                // 희귀 매장지 채굴량 배율
    public static readonly float[] HazardRunGapMul = { 1f, 0.85f, 0.75f };      // 재해 사이 간격 배율 (1회차 60~100초 → 3회차 45~75초)
    public static readonly float[] HazardRunDurationMul = { 1f, 1.1f, 1.2f };   // 재해 지속 시간 배율 (20초 → 3회차 24초)
    // 겹침: 다른 재해의 원이 함께 오는 확률. 2회차는 가끔, 3회차는 한 판에 여러 번
    public static readonly float[] HazardRunOverlapChance = { 0f, 0.12f, 0.3f };
    // 겹침 보장: 이 횟수만큼 연달아 겹침이 없었으면 다음 재해는 반드시 겹친다 (0 = 보장 없음). 운이 나빠 한 판 내내 못 보는 일을 막는다
    public static readonly int[] HazardRunOverlapPity = { 0, 5, 3 };
    // 연쇄: 원이 터진 직후 그 옆(탐사선 쪽)에 원이 하나 더 생기는 확률 (2회차부터). 피한 뒤에도 멈추지 말아야 한다
    public static readonly float[] HazardRunChainChance = { 0f, 0.3f, 0.3f };
    public const float HazardChainDistMul = 1.8f;          // 연쇄 원은 터진 원 중심에서 반지름 × 이만큼 떨어진 곳에
    public const float HazardOverlapStagger = 2f;          // 겹친 재해의 경고·원은 주 재해보다 이만큼 늦게 (두 경고가 한꺼번에 뜨지 않게)
    public const float HazardOverlapIntervalMul = 1.6f;    // 겹친 재해의 원은 이만큼 드물게
    public const float HazardFrostWideDist = 70f;          // 서리 매장지 후보가 없으면 이 거리까지 넓혀 다시 찾는다
    public const int ForkDodgeMaxPerHazard = 3;            // '회피 반응' 보너스: 재해 한 번에 이 횟수까지, 합이 그 원의 피해 비율을 넘지 않게
    public static int HazardRunIndex(int run) => UnityEngine.Mathf.Clamp(run - 1, 0, HazardRunIntervalMul.Length - 1);

    // 이번 재해가 겹치는가. sinceLast: 지난 겹침 뒤 겹치지 않고 지나간 재해 수, roll: 0~1 난수
    public static bool HazardOverlapRoll(int runIdx, int sinceLast, float roll)
    {
        float chance = HazardRunOverlapChance[runIdx];
        if (chance <= 0f) return false;
        int pity = HazardRunOverlapPity[runIdx];
        return roll < chance || (pity > 0 && sinceLast >= pity);
    }

    // 드론 기지 대기의 대가: 재해 중 기지에 머문 시간만큼 재사용 대기가 늘어난다 (상한 있음).
    // '경고 직전에 보내 두면 손실 0'이 공짜가 아니게: 화물은 지키지만 재해 뒤 한동안 드론 없이 캐야 한다
    public const float DroneShelterCooldownMul = 1f;       // 머문 1초당 재사용 +1초
    public const float DroneShelterExtraMax = 30f;         // 늘어나는 재사용 대기 상한 (초)
    public static float DroneShelterExtra(float shelteredSec)
        => UnityEngine.Mathf.Clamp(shelteredSec * DroneShelterCooldownMul, 0f, DroneShelterExtraMax);
}
