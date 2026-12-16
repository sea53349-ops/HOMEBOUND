using System.Collections.Generic;
using System;
using System.IO;
using UnityEngine;

// 저장 데이터. JsonUtility로 직렬화한다.
[Serializable]
public class SaveData
{
    public double[] warehouse = new double[Balance.OreName.Length]; // 기지 창고 (제출된 자원)
    public double[] cargo = new double[Balance.OreName.Length];     // 탐사선 화물칸
    public double[] mined = new double[Balance.OreName.Length];     // 누적 채굴량 (단계 목표 판정)
    public int[] levels = StartingLevels();
    public bool[] baseBuilt = new bool[Balance.Planets.Length];      // 행성별 탐사기지 설치 여부
    public bool[] harvested = new bool[Balance.TotalDeposits];       // 채굴해서 사라진 매장지 (DepositRegrowSeconds 뒤 다시 자란다)
    public bool[] scanned = new bool[Balance.TotalDeposits];         // 스캔으로 드러난 매장지 (계속 보인다)
    public bool endingSeen;                                          // 마지막 단계 엔딩 연출을 이미 봤는지
    public const int NovaLineCount = 13;
    public bool[] novaSaid = new bool[NovaLineCount];                // 탐사선 AI 노바가 이미 한 대사 (스토리)
    public int storyVer;                                             // 0: 스토리 이전 세이브 (불러올 때 이미 지난 대사는 건너뛴다)
    public int tutorialVer;     // 튜토리얼 세이브 판별 (1 = 판별 끝)
    public int tutorialStep;    // 현재 튜토리얼 단계 (6 = 끝)
    public bool droneHintShown; // 드론 구매 설명 카드를 한 번 보여 줬는지
    public bool areaHintShown;  // 광역 채굴 구매 설명 카드를 한 번 보여 줬는지
    public bool keyGuideShown;  // 처음 조작 키 안내(키캡)를 보여 줬는지
    public bool hopHintShown;   // 1회차에 다른 행성이 열렸을 때 1·2·3·4 이동 안내를 한 번 보여 줬는지
    // 인크리멘탈: 프레스티지 (귀환 = 다음 탐사)
    public int expedition = 1;                                       // 탐사 회차
    public double starData;                                          // 쓰지 않은 항성 데이터
    public double starDataTotal;                                     // 지금까지 받은 항성 데이터 합계
    public int[] perks = new int[Balance.Perks.Length];              // 영구 연구 레벨 (초기화되지 않는다)
    public int[] rewards = new int[Balance.Rewards.Length];          // 기지/탐사선 강화 보상으로 고른 횟수 (영구)
    public int rewardPending;                                        // (예전) 아직 고르지 않은 보상 수. 이제 늘지 않고, 불러올 때 0으로 비운다
    public int fuelLine;                                             // 이번 회차에 노바가 말한 연료 10% 단계 (0~10)
    public int[] runStartLevels;                                     // 이번 회차를 시작할 때의 강화 레벨 (2회차부터 연료 게이지 계산용)
    public bool finalSeen;                                           // 3회차 엔딩(미지의 행성 → 지구 귀환 → 크레딧)을 끝까지 봤는지
    public bool[] hazardSeen = new bool[Balance.HazardNames.Length]; // 재해 종류별로 큰 안내를 이미 봤는지 (Hazard.cs)
    public int[] forks = new int[Balance.ForkCount];                 // 이번 회차의 강화 갈림길 선택 (0 = 아직, 1 = 가, 2 = 나). 회차가 바뀌면 비운다 (Forks.cs)
    public double runSeconds;                                        // 이번 회차의 플레이 시간 (초). 회차 결과와 도전 과제에 쓴다
    public int runHazards;                                           // 이번 회차에 끝까지 겪은 재해 수 (기록용. 갈림길은 이제 강화 순번으로만 열린다). 회차가 바뀌면 비운다
    public long lastSeenUtc;                                         // 마지막으로 저장한 시각 (UTC 유닉스 초, 분 단위). 오프라인 보상 계산 (Idle.cs)
    public int harmonyLogs;                                          // 찾은 하모니 호 기록 조각 (비트마다 한 조각, 회차가 바뀌어도 남는다. HarmonyLogs.cs)
    public int[] runRewards = new int[Balance.Perks.Length];         // 지구 도착 때 고른 회차 보상(연구 무료 1레벨)의 횟수 (영구)
    // 회차 끝 화면을 아직 다 거치지 않았다: 이어하기 때 이어서 띄운다 (Prestige.cs, RunEnd.cs). CompleteExpedition이 1로 세운다
    //   0 없음 · 1 기록 화면 · 2 회차 보상 카드 · 3 연구·출발 창
    public int runEndStep;
    public int runEndRun;                                            // 끝낸 회차 (기록 화면용, 화면에는 숫자를 쓰지 않는다)
    public double runEndSeconds;                                     // 끝낸 회차의 플레이 시간
    public int runEndUpgrades;                                       // 끝낸 회차에 산 강화 수
    public int[] runEndForks = new int[Balance.ForkCount];           // 끝낸 회차에 고른 갈림길 (forks 그대로)
    public double runEndGain;                                        // 끝낸 회차에 받은 항성 데이터
    public int harmonyRunMask;                                       // 이번 회차에 기록 조각을 찾은(잔해를 조사한) 행성 (비트). 회차가 바뀌면 비운다 (HarmonyLogs.cs)
    public int harmonySignalMask;                                    // 이번 회차에 스캔으로 하모니 신호를 잡은 행성 (비트, 옛 세이브는 0). 회차가 바뀌면 비운다 (HarmonyLogs.cs)
    // ---- 세이브 형식 2 (메타 재채점): 옛 세이브는 모두 기본값(0·false)으로 시작한다 ----
    public int runEndHarmony;                                        // 끝낸 회차에 찾은 하모니 호 기록 조각 수 (기록 화면용. 누적이 아니라 그 회차 몫)
    public double runEndPrevSeconds, runEndPrevGain;                 // 그 앞 회차의 걸린 시간·항성 데이터 (기록 화면의 '지난 탐사 대비'. 0 = 없음)
    public double freeBestSeconds, freeBestGain;                     // 무한 모드 최단 시간·최고 항성 데이터 (0 = 아직 없음)
    public int freeRuns;                                             // 끝낸 무한 모드 탐사 수
    public bool runEndFreeBest;                                      // 끝낸 회차가 무한 모드 최단 기록을 새로 세웠는지 (기록 화면 표시)
    public int forkCardsSeen;                                        // 지금까지 골라 본 갈림길 카드 (비트: 갈림길 k의 c번 카드 = 1 << (k*3 + c-1)). 도전 과제 '모든 길'
    public int achRewarded;                                          // 이 세이브가 보상(항성 데이터)을 받은 도전 과제 (비트: Achievements.AchIds 순서)
    public int relicRun;                                             // 이번 회차에 고른 유물 + 1 (0 = 없음). 회차가 바뀌면 비운다 (RunEnd.cs, Balance.Relic*)
    // ---- 메타 4차 (유물 풀·무한 목표 사다리): 옛 세이브는 모두 기본값(0)으로 시작한다 ----
    public int relicPrevOffer;                                       // 직전 회차 보상에 나온 유물 (비트). 다음 회차 보상에서 뺀다. 회차가 바뀌어도 남는다
    public int relicUses;                                            // 이번 회차에 유물 효과를 쓴 횟수 ('방호 부표'). 회차가 바뀌면 비운다
    public int forkTwin;                                             // 유물 '두 갈래'로 고른 두 번째 카드 (0 = 아직). 회차가 바뀌면 비운다
    public double bestGain;                                          // 이 세이브의 한 탐사 최고 항성 데이터 (도전 과제·무한 목표 보상의 기준)
    public int ladderDone;                                           // 이룬 무한 모드 목표 (비트: Balance.EndlessGoals 순서)
    public int runEndLadder;                                         // 끝낸 회차에 새로 이룬 무한 모드 목표 (비트, 기록 화면용)
    public double runEndLadderGain;                                  // 그때 받은 항성 데이터 (기록 화면용)
    public int metaSeed;                                             // 유물 뽑기 시드 (세이브마다 다르게. 0이면 Load가 정한다)
    public int saveVersion;                                         // 세이브 형식 번호. 0 = 이 필드가 생기기 전의 옛 세이브 (Load에서 처리)
    public const int CurrentVersion = 3;   // 3: 엔진 레벨 ×2 (GameState.MigrateEngineLevels)

    // 새 게임 시작 레벨: 엔진과 스캐너는 1레벨로 시작한다
    static int[] StartingLevels()
    {
        var a = new int[Balance.Upgrades.Length];
        a[(int)Balance.Up.Engine] = 1;
        a[(int)Balance.Up.Scanner] = 1;
        return a;
    }
}

// 게임 규칙과 상태. Unity 오브젝트에 의존하지 않는 순수 로직이다.
public class GameState
{
    public SaveData Data { get; private set; } = new SaveData();

    // 세이브 칸: 1번 칸은 기존 파일(save_v4.json)을 그대로 쓴다 (기존 진행 보존), 2번 칸은 별도 파일
    public static int Slot = 1;
    public static int SlotCount => 2;
    public static string SaveDirOverride;   // 화면 검수(-uishots)용: 세이브를 임시 폴더에 쓰게 한다 (평소에는 null)
    public static string SlotPath(int s)
    {
        if (SaveDirOverride == null) MigrateLegacySaveDir();
        return Path.Combine(SaveDirOverride ?? Application.persistentDataPath, s <= 1 ? "save_v4.json" : "save_v4_slot" + s + ".json");
    }

    // 세이브 폴더 옮기기: 세이브는 Application.persistentDataPath(…/LocalLow/회사 이름/제품 이름)에 있다.
    // Player Settings의 회사 이름이 기본값 DefaultCompany에서 바뀌면 폴더도 바뀌므로, 새 폴더에 세이브가 하나도 없을 때
    // 옛 폴더(…/LocalLow/DefaultCompany/제품 이름)의 세이브 파일을 복사해 온다. 옛 파일은 지우지 않는다. 실행마다 한 번만 본다.
    const string LegacyCompany = "DefaultCompany";
    static bool legacyChecked;

    static void MigrateLegacySaveDir()
    {
        if (legacyChecked) return;
        legacyChecked = true;
        try
        {
            if (Application.companyName == LegacyCompany) return;
            string dir = Application.persistentDataPath;
            string root = Path.GetDirectoryName(Path.GetDirectoryName(dir));   // …/LocalLow
            if (string.IsNullOrEmpty(root)) return;
            string legacy = Path.Combine(root, LegacyCompany, Application.productName);
            if (!Directory.Exists(legacy)) return;
            if (Directory.Exists(dir) && Directory.GetFiles(dir, "save_v4*").Length > 0) return;   // 새 폴더에 이미 세이브가 있다
            var files = Directory.GetFiles(legacy, "save_v4*");
            if (files.Length == 0) return;
            Directory.CreateDirectory(dir);
            foreach (var f in files) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), false);
            Debug.Log("옛 세이브 " + files.Length + "개를 새 폴더로 옮겼습니다: " + legacy + " → " + dir);
        }
        catch (Exception e)
        {
            Debug.LogWarning("옛 세이브 옮기기 실패: " + e.Message);
        }
    }
    static string SavePath => SlotPath(Slot);
    public static string SaveFile => SavePath;

    // 본 파일이 깨졌어도 직전 저장본(.bak)이 읽히면 '세이브 있음'으로 본다: Load가 .bak으로 복구한다.
    // (본 파일만 보면 깨진 칸이 '비어 있음'으로 보여, 이어하기는 막히고 처음부터는 확인 없이 덮어쓴다)
    static SaveData TryReadSlot(int s) => TryRead(SlotPath(s)) ?? TryRead(SlotPath(s) + ".bak");
    public static bool SlotHasData(int s) => TryReadSlot(s) != null;

    // 칸 요약: "비어 있음", "2/4단계 진행 중", "엔딩 완료"
    public static string SlotSummary(int s)
    {
        var d = TryReadSlot(s);
        if (d == null) return "비어 있음";
        // 요약은 불러올 때와 같은 길이 보정을 거치지 않은 날것이라, 배열이 짧은 예전 세이브에서도 터지지 않게 맞춘다
        d.levels = FixLength(d.levels, Balance.Upgrades.Length);
        d.mined = FixLength(d.mined, Balance.OreName.Length);
        d.baseBuilt = FixLength(d.baseBuilt, Balance.Planets.Length);
        if (d.expedition < 1) d.expedition = 1;
        var g = new GameState();
        g.Data = d;
        int stage = g.CurrentStage;
        string run = "";   // 회차는 화면에 적지 않는다
        if (d.finalSeen) return d.expedition > Balance.FinalExpedition ? "엔딩 완료 · 무한 모드" : "엔딩 완료";
        if (stage >= Balance.Stages.Length) return run + "모든 단계 완료";
        return run + (stage + 1) + "/" + Balance.Stages.Length + "단계 진행 중";
    }

    // 칸을 고른 뒤 그 칸의 세이브를 불러온다 (없으면 호출하지 않는다)
    public void LoadSlot(int s)
    {
        Slot = s;
        ResetData();
        Load();
    }

    // 처음 상태로 되돌린다 (오토플레이용. 파일은 건드리지 않는다)
    public void ResetData() => Data = new SaveData { storyVer = 1, saveVersion = SaveData.CurrentVersion };

    public int Level(Balance.Up u) => Data.levels[(int)u];

    // 드론 해금 여부 (보라 광석으로 1레벨 강화하면 해금된다)
    public bool HasDrone => Level(Balance.Up.Drone) >= 1;

    // 드론 재사용 대기시간: 레벨별 표 (Lv1 30초, Lv2 10초)
    public float DroneInterval => Balance.DroneCooldowns[Mathf.Clamp(Level(Balance.Up.Drone) - 1, 0, Balance.DroneCooldowns.Length - 1)];

    // 드론이 나른 광석을 기지 창고에 넣는다 (정제 배율 적용. 갈림길 '무인 기지'면 더 늘어난다)
    public void DroneDeliver(double[] load)
    {
        double mul = RefineMultiplier * (ForkIs(Balance.ForkEarn, 2) ? Balance.ForkAutoMul : 1);
        for (int k = 0; k < load.Length && k < Data.warehouse.Length; k++)
            Data.warehouse[k] += Math.Round(load[k] * mul);
    }

    // ---------- 강화 갈림길 (Forks.cs) ----------
    // 이번 회차에 기지/탐사선 강화를 1·2·3번째로 살 때마다 갈림길을 고른다 (1번째 둘, 2번째 둘, 3번째 하나. 아래 ForkStep).
    // 고른 것은 그 회차 동안 바꿀 수 없고, 다음 회차가 시작되면 비워져 다시 고른다.
    public int Fork(int k) => Data.forks != null && k >= 0 && k < Data.forks.Length ? Data.forks[k] : 0;
    public bool ForkIs(int k, int choice) => Fork(k) == choice || (choice != 0 && k == Balance.RelicTwinFork && Data.forkTwin == choice && HasRelic(Balance.RelicTwinPath));
    // 유물 '두 갈래': 캐는 방식을 한 장 고른 뒤 두 번째 카드를 아직 안 골랐다
    public bool ForkTwinPending(int k) => k == Balance.RelicTwinFork && HasRelic(Balance.RelicTwinPath) && Fork(k) != 0 && Data.forkTwin == 0;
    // 이번 회차에 산 기지/탐사선 강화 수
    public int EvolvesThisRun
    {
        get
        {
            int i = (int)Balance.Up.BaseEvolve;
            int start = Data.runStartLevels != null && i < Data.runStartLevels.Length ? Data.runStartLevels[i] : 0;
            return Math.Max(0, Level(Balance.Up.BaseEvolve) - start);
        }
    }
    // 갈림길이 열리는 때는 하나뿐이다: 이번 회차의 기지/탐사선 강화를 n번째로 산 직후 (무한 모드도 같다).
    //   1번째 → 나르는 방식, 스캔 방식 · 2번째 → 캐는 방식, 재해 대응 · 3번째 → 버는 방식
    //   레벨 번호(회차 시작 레벨 + n)로만 묶는다: 강화 비용·광물이 바뀌어도, 단계 달성·재해·행성 도착으로는 열리지 않는다
    //   (예전에는 스캔은 1단계 달성 뒤, 재해 대응은 첫 재해 뒤에 열려 언제 뜨는지 예측하기 어려웠다)
    public static readonly int[] ForkOrder = { Balance.ForkHaul, Balance.ForkScan, Balance.ForkDig, Balance.ForkHazard, Balance.ForkEarn };
    // 갈림길 k가 열리는 강화 순번 (이번 회차의 1·2·3번째)
    public static int ForkStep(int k) => k == Balance.ForkHaul || k == Balance.ForkScan ? 1 : k == Balance.ForkDig || k == Balance.ForkHazard ? 2 : 3;
    // 회차 보상 유물 '선견'을 고른 회차는 갈림길이 강화 한 번 먼저 열린다 (나르는·스캔 방식은 출발하자마자)
    public int ForkStepShift => Data.relicRun == Balance.RelicEarlyFork + 1 ? 1 : 0;
    public bool ForkUnlocked(int k) => k >= 0 && k < Balance.ForkCount && EvolvesThisRun + ForkStepShift >= ForkStep(k);
    // 갈림길 k를 연 기지/탐사선 강화 레벨 (화면 안내 "기지·탐사선 N단계 완성"에 쓴다). 회차 시작 레벨과 같으면 출발하자마자 열린 것
    public int ForkEvolveLevel(int k)
    {
        int i = (int)Balance.Up.BaseEvolve;
        int start = Data.runStartLevels != null && i < Data.runStartLevels.Length ? Data.runStartLevels[i] : 0;
        return start + ForkStep(k) - ForkStepShift;
    }
    public int RunStartEvolveLevel
    {
        get
        {
            int i = (int)Balance.Up.BaseEvolve;
            return Data.runStartLevels != null && i < Data.runStartLevels.Length ? Data.runStartLevels[i] : 0;
        }
    }
    public int ForksChosen
    {
        get { int n = 0; for (int k = 0; k < Balance.ForkCount; k++) if (Fork(k) != 0) n++; return n; }
    }
    // 지금 골라야 하는 갈림길 번호 (없으면 -1)
    public int ForkDue
    {
        get
        {
            foreach (int k in ForkOrder) if ((Fork(k) == 0 || ForkTwinPending(k)) && ForkUnlocked(k)) return k;   // 두 갈래: 첫 장 바로 뒤에 두 번째 장
            return -1;
        }
    }
    // 갈림길 '회피 반응': 아슬아슬하게 피하면 화물을 조금 더 얻는다 (화물 한도까지). 얻은 양을 돌려준다
    public double GainCargo(double fraction)
    {
        double room = CargoCap - CargoTotal, got = 0;
        for (int k = 0; k < Data.cargo.Length && room > 0; k++)
        {
            double add = Math.Min(room, Math.Ceiling(Data.cargo[k] * fraction));
            if (add <= 0) continue;
            Data.cargo[k] += add; room -= add; got += add;
        }
        return got;
    }
    public void ChooseFork(int k, int choice)
    {
        if (Data.forks == null || Data.forks.Length < Balance.ForkCount) Data.forks = FixLength(Data.forks, Balance.ForkCount);
        if (k < 0 || k >= Data.forks.Length || Array.IndexOf(ForkOffered(k), choice) < 0) return;
        if (ForkTwinPending(k)) Data.forkTwin = choice;   // 유물 '두 갈래'의 두 번째 카드
        else Data.forks[k] = choice;
        Data.forkCardsSeen |= 1 << (k * 3 + choice - 1);   // 도전 과제 '모든 길' (골라 본 카드 모음)
    }
    // 이번 회차에 나오는 카드 번호 (1부터). 1회차는 1·2, 2회차부터는 1·2·3 (Balance.ForkThirdFromRun),
    //   무한 모드는 세 장 가운데 두 장이고 빠지는 카드가 회차·갈림길마다 돈다 (같은 세트가 되풀이되지 않게)
    //   유물 '두 갈래'의 두 번째 장은 이번 회차의 카드 전부(무한 모드에서 빠진 카드 포함) 가운데 첫 장을 뺀 것
    public int[] ForkOffered(int k)
    {
        if (!ForkTwinPending(k)) return ForkOfferedAt(k, Data.expedition);
        int all = Data.expedition < Balance.ForkThirdFromRun ? 2 : 3;
        var rest = new List<int>();
        for (int c = 1; c <= all; c++) if (c != Fork(k)) rest.Add(c);
        return rest.ToArray();
    }
    public static int[] ForkOfferedAt(int k, int run)
    {
        if (run < Balance.ForkThirdFromRun) return new[] { 1, 2 };
        if (run <= Balance.FinalExpedition) return new[] { 1, 2, 3 };
        int drop = (run + k) % 3 + 1;
        return drop == 1 ? new[] { 2, 3 } : drop == 2 ? new[] { 1, 3 } : new[] { 1, 2 };
    }
    public int ForkChoiceCount(int k) => ForkOffered(k).Length;
    public const int ForkCardTotal = Balance.ForkCount * 3;
    public int ForkCardsSeenCount { get { int n = 0; for (int i = 0; i < ForkCardTotal; i++) if ((Data.forkCardsSeen & (1 << i)) != 0) n++; return n; } }

    // 재해가 이어지는 중인지 (Hazard.cs가 적는다. 세이브하지 않는다). 갈림길 '폭풍 채굴'이 본다
    [NonSerialized] public bool HazardActive;
    public double StormYieldMul => ForkIs(Balance.ForkHazard, 3) && HazardActive ? Balance.ForkStormYieldMul : 1;

    // 갈림길 '자동 전송': 화물칸이 가득 차면 실은 광물 일부를 기지 창고로 보낸다. 정제는 일부만 붙는다 (AddCargo). 알림은 Forks.cs가 이 수를 보고 띄운다
    public int AutoSendCount { get; private set; }
    public double AutoSentLast { get; private set; }
    double AutoSend()
    {
        double total = 0;
        double mul = 1 + (RefineMultiplier - 1) * Balance.ForkAutoSendRefine;   // 정제 효과의 일부만 (Balance.ForkAutoSendRefine)
        for (int k = 0; k < Data.cargo.Length; k++)
        {
            double v = Math.Floor(Data.cargo[k] * Balance.ForkAutoSendShare);
            if (v <= 0) continue;
            Data.cargo[k] -= v;
            double got = Math.Floor(v * mul);
            Data.warehouse[k] += got;
            total += got;
        }
        if (total > 0) { AutoSendCount++; AutoSentLast = total; }
        return total;
    }

    // ---------- 자동 생산 (Drill.cs, Idle.cs) ----------
    // 1분 동안 시추 설비가 쌓는 양 (지금 행성의 기지 하나 기준. 다른 행성 기지는 쌓지 않는다). 시추 설비가 없으면 0
    public double DrillPerMinute => HasDrill ? DrillAmount * 60.0 / DrillInterval : 0;
    public int BaseCount
    {
        get
        {
            int n = 0;
            for (int p = 0; p < Data.baseBuilt.Length; p++) if (Data.baseBuilt[p]) n++;
            return n;
        }
    }

    // 오프라인 보상: 저장한 시각부터 지금까지 (최대 Balance.IdleCapSeconds)
    public static long NowUtcMinute => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60 * 60;
    public double OfflineSeconds
    {
        get
        {
            if (!Balance.OfflineRewardEnabled || Data.lastSeenUtc <= 0) return 0;   // 오프라인 보상은 꺼 두었다 (Balance.OfflineRewardEnabled)
            double s = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Data.lastSeenUtc;
            return s <= 0 ? 0 : Math.Min(s, IdleCap);
        }
    }
    // 오프라인 보상 상한 (지금은 꺼져 있다)
    public double IdleCap => Balance.IdleCapSeconds;
    // 연구 '정밀 착륙': 행성에 내리면 바로 드러나는 매장지 수
    public int LandingReveal => (int)Math.Round(Balance.Perks[Balance.PerkLanding].perLevel
        * (Balance.PerkLanding < Data.perks.Length ? Data.perks[Balance.PerkLanding] : 0));
    // 자리를 비운 seconds 동안 행성마다 쌓인 양 (광물 번호 순)
    public double[] OfflineGain(double seconds)
    {
        var g = new double[Balance.OreName.Length];
        if (!HasDrill || seconds <= 0) return g;
        double each = Math.Floor(DrillPerMinute * seconds / 60.0 * Balance.IdleRate);
        for (int p = 0; p < Balance.Planets.Length; p++)
            if (IsBaseBuilt(p)) g[Balance.Planets[p].ore] += each;
        return g;
    }

    // 행성 p에서 보이는 기지·탐사선 외형 단계: 행성 단계에 다음 기지/탐사선 강화 레벨을 더한다 (최대 마지막 단계)
    // 행성 단계 + 강화 레벨. 이번 회차의 강화 최대 레벨(3 → 6 → 9)을 넘는 모습은 보이지 않는다
    // 탐사선은 한 대뿐이라 행성과 상관없이 강화 레벨 그대로의 모습
    //   강화 레벨 0~12를 외형 0~9단계로 옮긴다 (Balance.EvolveTier)
    public int ProbeTier => Mathf.Min(Balance.EvolveTier(Mathf.Min(Level(Balance.Up.BaseEvolve), EvolveCap)), Balance.ProbeTiers.Length - 1);
    public int VisualTier(int p) => Mathf.Min(Mathf.Min(p + Balance.EvolveTier(Level(Balance.Up.BaseEvolve)), Balance.EvolveTier(EvolveCap)), Balance.BaseTiers.Length - 1);

    // 이번 회차에 올릴 수 있는 기지/탐사선 강화 최대 레벨
    public int EvolveCap => Balance.EvolveCapAt(Data.expedition);   // 3 → 6 → 9, 무한 모드는 회차마다 +3

    // 목표 레벨: 기지/탐사선 강화는 회차별 최대, 나머지는 maxLevel
    // 강화 레벨이 회차를 넘어 이어지므로, 핵심 강화의 귀환 목표는 회차마다 GoalLevelsPerRun씩 높아진다
    //   강화는 더 이상 귀환 조건이 아니다 (귀환은 용암 결정 채굴). 목표 레벨 = 이번 회차 최대 레벨 (업그레이드 창 표시·게이지용)
    public int GoalLevel(int i) => MaxLevelNow(i);
    // 10레벨마다 ×2
    public static double Milestone(int lv) => Math.Pow(2, lv / Balance.MilestoneEvery);
    // 항성 데이터(누적) 영구 배율: 모든 생산에 곱한다
    public double StarMul => Math.Pow(Balance.StarDataMul, Data.starDataTotal);

    // 보상은 고를 때마다 곱으로 쌓인다 (인크리멘탈): (1 + 보상%)^고른 횟수
    public double RewardBonus(int k) => Math.Pow(1 + Balance.Rewards[k].perPick, k < Data.rewards.Length ? Data.rewards[k] : 0);

    // 보상 고르기: 강화 레벨마다 정해진 세 가지 중 하나 (같은 레벨이면 늘 같은 후보)
    public int[] RewardOptions()
    {
        int lv = Level(Balance.Up.BaseEvolve);
        var rng = new System.Random(lv * 7919 + 13);
        var pool = new List<int>();
        for (int k = 0; k < Balance.Rewards.Length; k++)
            if (k != Balance.RewardRemovedSpeed && k != Balance.RewardStarData) pool.Add(k);   // 추진 강화·항성 데이터는 삭제됨 (번호는 저장 호환 때문에 남긴다)
        var pick = new int[3];
        for (int i = 0; i < 3; i++)
        {
            int j = rng.Next(pool.Count);
            pick[i] = pool[j];
            pool.RemoveAt(j);
        }
        return pick;
    }

    public void ChooseReward(int k)
    {
        if (Data.rewardPending <= 0 || k < 0 || k >= Balance.Rewards.Length) return;
        Data.rewardPending--;
        if (k == Balance.RewardStarData)
        {
            Data.starData += Balance.Rewards[k].perPick;
            Data.starDataTotal += Balance.Rewards[k].perPick;
        }
        Data.rewards[k]++;
    }

    // 탐사선 업그레이드 합계: 행성 도착 조건
    public int ProbeLevel
    {
        get
        {
            int s = 0;
            for (int i = 0; i < Balance.ProbeUpgradeCount; i++) s += Data.levels[i];
            return s;
        }
    }

    // 기지 업그레이드 합계: 기지 외형 성장
    public int BaseLevel
    {
        get
        {
            int s = 0;
            // 용암 코어는 기지 외형이 아니므로 제외 (마지막 단계 조건에 넣지 않는다)
        for (int i = Balance.ProbeUpgradeCount; i < (int)Balance.Up.LavaCore; i++) s += Data.levels[i];
            return s;
        }
    }

    // 행성 해금: 첫 행성은 처음부터, 이후 행성은 앞 단계를 끝내야 열린다.
    // 다음 행성 해금: 다음 기지/탐사선 강화를 한 번 할 때마다 다음 행성으로 넘어갈 수 있다 (Lv p면 행성 p까지 열린다)
    public bool IsPlanetUnlocked(int p) => p == 0 || Level(Balance.Up.BaseEvolve) >= p;

    public int InstalledCount
    {
        get
        {
            int n = 0;
            foreach (var l in Data.levels) if (l >= 1) n++;
            return n;
        }
    }

    public int FinalBaseLevel => EvolveCap;   // 4단계 조건: 이번 회차의 강화 최대 레벨

    public bool StageDone(int s)
    {
        // 마지막 단계: 4행성 기지 + 다음 기지/탐사선 강화 Lv 3까지 해야 끝난다 (4단계 목표 문구와 같은 조건) (기지만 세우면 1분 만에 끝났다)
        //   강화 레벨 조건은 뺐다: 행성 4곳 기지 + 용암 결정 채굴이면 귀환 준비 끝
        if (s == Balance.Stages.Length - 1) return BasesBuilt >= Balance.Planets.Length && FinalOreMet;
        var st = Balance.Stages[s];
        // 1단계는 첫 기지 건설까지 목표에 넣는다 (B 키를 모르면 제출·업그레이드를 못 해서 2단계에서 막혔다)
        if (s == 0 && !IsBaseBuilt(0)) return false;
        return Data.mined[st.ore] >= StageGoal(s) && ProbeLevel >= st.probeLevel;
    }

    // 회차 배율: 회차별 표 (Balance.ExpeditionGoalMul / ExpeditionCostMul). 마지막 회차를 넘으면 마지막 값
    int RunIndex(double[] table) => Mathf.Clamp(Data.expedition - 1, 0, table.Length - 1);
    // 표를 넘은 회차 수 (엔딩 뒤 자유 탐사: 5회차 = 1, 6회차 = 2 ...). 표 안이면 0
    int FreeRuns(double[] table) => Math.Max(0, Data.expedition - table.Length);
    // 단계 목표 배율. 무한 모드 k번째 회차는 FreeRunGoalGrowth^k × FreeRunGoalStep^(k(k-1)/2):
    //   항성 데이터가 회차마다 조금씩 더 많이 쌓여(채굴량 성장이 점점 빨라져) 같은 배율이면 뒤 회차가 3분대로 줄었다
    public double ExpScale
    {
        get
        {
            int k = FreeRuns(Balance.ExpeditionGoalMul);
            return Balance.ExpeditionGoalMul[RunIndex(Balance.ExpeditionGoalMul)]
                * Math.Pow(Balance.FreeRunGoalGrowth, k) * Math.Pow(Balance.FreeRunGoalStep, k * (k - 1) / 2.0);
        }
    }
    public double CostExpScale => CostExpScaleAt(Data.expedition);   // 업그레이드 비용 배율
    // run회차의 업그레이드 비용 배율 (표 + 자유 탐사 성장). 귀환 전 '다음 탐사 비용' 안내에도 쓴다
    public static double CostExpScaleAt(int run)
    {
        var t = Balance.ExpeditionCostMul;
        return t[Mathf.Clamp(run - 1, 0, t.Length - 1)] * Math.Pow(Balance.FreeRunCostGrowth, Math.Max(0, run - t.Length));
    }
    // 다음 탐사의 강화 비용이 지금의 몇 배인지 (회차 배율만 비교한 어림값)
    public double NextRunCostRatio => CostExpScaleAt(Data.expedition + 1) / CostExpScaleAt(Data.expedition);
    // 자유 탐사 중인지: 마지막 엔딩을 본 뒤의 회차
    public bool IsFreeRun => Data.finalSeen && Data.expedition > Balance.FinalExpedition;
    // 무한 모드(표를 넘은 회차)는 단계마다 FreeRunStageMul을 더 곱한다 (1단계가 0.1~0.3분 만에 끝나던 문제)
    public double StageGoal(int s) => Math.Round(Balance.Stages[s].oreAmount * ExpScale
        * (FreeRuns(Balance.ExpeditionGoalMul) > 0 ? Balance.FreeRunStageMul[Mathf.Clamp(s, 0, Balance.FreeRunStageMul.Length - 1)] : 1)
        * (HasRelic(Balance.RelicShortcut) && s >= 0 && s < Balance.RelicShortcutGoalMul.Length ? Balance.RelicShortcutGoalMul[s] : 1)   // 유물 '지름길 항로'
        * (s == Balance.Stages.Length - 1 && Data.expedition >= 1 && Data.expedition <= Balance.FinalStageGoalRunMul.Length
            ? Balance.FinalStageGoalRunMul[Data.expedition - 1] : 1));   // 마지막(용암) 단계 회차 배율 (무한 모드는 1)
    // 마지막 단계의 용암 결정 채굴 목표 (직접 캔 양만 센다. 시추 설비는 넣지 않는다)
    int FinalStage => Balance.Stages.Length - 1;
    public bool FinalOreMet => Balance.Stages[FinalStage].ore < 0 || Data.mined[Balance.Stages[FinalStage].ore] >= StageGoal(FinalStage);
    public double FinalOreFrac => Balance.Stages[FinalStage].ore < 0 ? 1.0 : Math.Min(1.0, Data.mined[Balance.Stages[FinalStage].ore] / Math.Max(1, StageGoal(FinalStage)));
    public bool IsFinalExpedition => Data.expedition >= Balance.FinalExpedition;

    // 연료(에너지) 진행률 0~1: 단계 진행 80% + 업그레이드 목표 진행 20%. 두 조건이 모두 끝나야(귀환 가능) 1이 된다.
    public double FuelProgress
    {
        get
        {
            if (Data.expedition >= 2) return RunFuelProgress();
            double stagePart = 0;
            for (int s = 0; s < Balance.Stages.Length; s++)
            {
                double f;
                if (s == Balance.Stages.Length - 1)
                    f = (Math.Min(1.0, BasesBuilt / (double)Balance.Planets.Length) + FinalOreFrac) / 2.0;
                else
                {
                    var st = Balance.Stages[s];
                    f = Math.Min(1.0, Data.mined[st.ore] / Math.Max(1, StageGoal(s)));
                    if (st.probeLevel > 0) f = Math.Min(f, ProbeLevel / (double)st.probeLevel);
                    if (s == 0 && !IsBaseBuilt(0)) f = Math.Min(f, 0.9);
                }
                stagePart += f;
            }
            stagePart /= Balance.Stages.Length;
            // 강화 목표는 게이지에 넣지 않는다 (귀환 조건이 아니다)
            double p = stagePart;
            if (CurrentStage < Balance.Stages.Length) p = Math.Min(p, 0.99);
            return p;
        }
    }

    // 2회차부터: 0%에서 시작해 행성 하나당 25%
    //   1~3번째 행성: 그 행성 광물을 목표만큼 캔 비율
    //   4번째 행성: 이번 회차에 새로 올려야 하는 강화 레벨(목표 - 시작 레벨)을 채운 비율 (기지/탐사선 강화 포함)
    double RunFuelProgress()
    {
        double sum = 0;
        for (int s = 0; s < Balance.Stages.Length - 1; s++)
        {
            var st = Balance.Stages[s];
            sum += Math.Min(1.0, Data.mined[st.ore] / Math.Max(1, StageGoal(s)));
        }
        sum += FinalOreFrac;   // 4번째 행성: 용암 결정 채굴 (강화는 귀환 조건이 아니다)
        double p = sum / 4.0;
        if (CurrentStage < Balance.Stages.Length) p = Math.Min(p, 0.99);
        return p;
    }

    // 현재 진행 중인 단계 (모두 끝나면 단계 수와 같다)
    public int CurrentStage
    {
        get
        {
            for (int s = 0; s < Balance.Stages.Length; s++)
                if (!StageDone(s)) return s;
            return Balance.Stages.Length;
        }
    }

    public void AddMined(int ore, double amount)
    {
        if (amount <= 0) return;
        Data.mined[ore] += amount;
    }

    public double Mined(int ore) => Data.mined[ore];

    public bool IsBaseBuilt(int p) => p >= 0 && p < Data.baseBuilt.Length && Data.baseBuilt[p];

    public int BasesBuilt
    {
        get
        {
            int n = 0;
            foreach (var b in Data.baseBuilt) if (b) n++;
            return n;
        }
    }

    // 행성 착륙 지점에 탐사기지를 세운다. 화물에서 해당 행성 자원을 BaseBuildCost만큼 쓴다.
    public bool TryBuildBase(int p)
    {
        if (IsBaseBuilt(p)) return false;
        int ore = Balance.Planets[p].ore;
        if (Data.cargo[ore] < Balance.BaseBuildCost) return false;
        Data.cargo[ore] -= Balance.BaseBuildCost;
        Data.baseBuilt[p] = true;
        return true;
    }

    // 이 회차에 열려 있는지 (광역 채굴처럼 특정 회차부터 열리는 강화)
    public bool IsOpenInRun(int i) => !Balance.IsRemoved(i) && Balance.Upgrades[i].minExpedition <= Data.expedition;

    public bool IsUnlocked(int i)
    {
        var def = Balance.Upgrades[i];
        if (!IsOpenInRun(i)) return false;
        if (!def.hasPrereq) return true;
        return Data.levels[(int)def.prereq] >= def.prereqLevel;
    }

    // 최대 레벨: 무한 업그레이드는 최대가 없다
    //   무한 강화도 회차마다 최대가 있다 (Balance.RunLevelCap: 강화 광물이 용암에 닿는 레벨까지)
    public bool IsMaxed(int i) => Data.levels[i] >= MaxLevelNow(i);
    // 이번 회차에 올릴 수 있는 최대 레벨: 기지/탐사선 강화는 3 → 6 → 9, 나머지는 Lv8 → 16 → 20 → +4 (자기 최대 레벨을 넘지 않는다)
    public int MaxLevelNow(int i)
    {
        if (i == (int)Balance.Up.BaseEvolve) return EvolveCap;
        var d = Balance.Upgrades[i];
        int cap = Balance.RunLevelCapFor(i, Data.expedition);   // 엔진은 회차 최대가 두 배 (Lv16)
        return d.infinite ? cap : Math.Min(d.maxLevel, cap);
    }
    // 이번 회차 최대가 마지막 최대보다 낮은지 (다음 탐사에 더 올릴 수 있다)
    public bool IsRunCapped(int i) => Balance.Upgrades[i].infinite || MaxLevelNow(i) < Balance.Upgrades[i].maxLevel;
    // 목표 레벨(귀환 조건)에 닿았는지: 무한 업그레이드도 목표 레벨까지는 올려야 한다
    public bool IsGoalMet(int i) => Data.levels[i] >= GoalLevel(i);

    public bool AllGoalsMet
    {
        get
        {
            for (int i = 0; i < Balance.Upgrades.Length; i++) if (IsOpenInRun(i) && !IsGoalMet(i)) return false;
            return true;
        }
    }

    public int GoalsMetCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Balance.Upgrades.Length; i++) if (IsGoalMet(i)) n++;
            return n;
        }
    }

    public double Cost(int i) => CostAt(i, Data.levels[i]);

    // lv레벨에서 다음 레벨을 살 때의 비용 (연료 게이지가 남은 비용을 미리 셀 때도 쓴다)
    //   비용 = 1레벨 비용(표 첫 칸) × 광물 배율(파랑 1 / 노랑 1.5 / 보라 2 / 용암 3) × 성장률 곡선 × 0.65 × 회차 배율
    //   광물 종류는 Balance.CostOreFor 한 곳에서 정한다. 표의 둘째 칸부터는 쓰지 않는다.
    //   아직 못 가는 행성의 광물이면 열린 가장 높은 광물로 내고, 한 단계 내려갈 때마다 변환 비율(ConvertRatio)만큼 더 낸다
    //   (변환 3:1로 바꿔 내는 것과 같은 값. 못 가는 행성의 광물을 요구하는 순간이 없게)
    // 늦게 열리는 기술(광역 채굴)도 Lv0 값부터 센다: 앞 회차 최대 레벨부터 세면 3회차에 열려도 끝내 살 수 없다.
    public double CostAt(int i, int lv)
    {
        var def = Balance.Upgrades[i];
        int want = Balance.CostOreFor(i, lv);
        int pay = Math.Min(want, HighestOpenOre);
        double c;
        if (def.tierCost != null && def.tierCost.Length > 0)
        {
            double g = def.costGrowth > 0 ? def.costGrowth : def.infinite ? 1.55 : Balance.FixedCostGrowth;
            c = def.tierCost[0] * Balance.OreCostMul[Mathf.Clamp(want, 0, Balance.OreCostMul.Length - 1)]
                * CostCurve(g, lv) * Balance.CostScale * CostExpScaleAt(CostRunFor(i, lv));
        }
        else c = def.baseCost * CostCurve(def.growth, lv) * Balance.CostScale * CostExpScaleAt(CostRunFor(i, lv));
        if (def.runCostMul != null && def.runCostMul.Length > 0)
            c *= def.runCostMul[Mathf.Clamp(Data.expedition - 1, 0, def.runCostMul.Length - 1)];
        // 1회차에만: 노랑 이상 광석 몫의 강화는 더 비싸다 (2회차부터는 원래 비용)
        if (Data.expedition == 1 && want >= 1) c *= Balance.Run1GoldPlusCostMul;
        if (pay < want) c *= Math.Pow(Math.Max(1, Balance.ConvertRatio), want - pay);
        return Math.Max(1, Math.Round(c));   // 비용은 정수로
    }

    // 따라잡기 가격 (Balance.CatchUpCost, 2026-12-16): lv레벨을 살 때 쓰는 회차 비용 배율의 회차.
    //   앞 회차에 살 수 있었는데 안 산 레벨(그 회차 최대 레벨 아래)은 그 회차 값으로 산다. 이번 회차에 새로 열린 레벨만 이번 회차 값이다.
    //   1회차에 정제 같은 강화를 미뤄 둔 사람이 2회차에 30배 값을 내느라 2회차가 1회차만큼 길어지던 것을 막는다.
    //   기지/탐사선 강화와 드론은 뺀다(회차마다 따로 세는 단계라서). 늦게 열리는 기술은 열린 회차부터 센다
    public int CostRunFor(int i, int lv)
    {
        int run = Math.Max(1, Data.expedition);
        if (!Balance.CatchUpCost || i == (int)Balance.Up.BaseEvolve || i == (int)Balance.Up.Drone) return run;
        int r = Math.Max(1, Balance.Upgrades[i].minExpedition);
        while (r < run && lv >= Balance.RunLevelCapFor(i, r)) r++;
        return Math.Min(r, run);
    }
    // 이 강화의 다음 레벨이 따라잡기 가격(앞 회차 값)인지 (강화 창 표시용)
    public bool IsCatchUpPrice(int i) => CostRunFor(i, Data.levels[i]) < Math.Max(1, Data.expedition);

    // 다음 레벨이 이번 회차 목표를 넘는 무한 강화인지 (업그레이드 창 안내용)
    //   회차별 최대 레벨이 생겨 목표를 넘을 수 없다 (늘 false)
    public bool IsOverGoal(int i) => false;
    // 레벨별 비용 성장: HighLevelFrom 레벨까지는 g^Lv, HighLevelUntil 레벨까지는 레벨마다 g × HighLevelCostGrowth,
    //   그 위(무한 모드 구간)는 다시 g. 무한 모드는 회차 배율(FreeRunCostGrowth)이 비용을 키운다
    static double CostCurve(double g, int lv)
    {
        int from = Balance.HighLevelFrom, until = Math.Max(from, Balance.HighLevelUntil);
        return Math.Pow(g, Math.Min(lv, from)) * Math.Pow(g * Balance.HighLevelCostGrowth, Math.Max(0, Math.Min(lv, until) - from))
            * Math.Pow(g, Math.Max(0, lv - until));
    }

    // 지금 열린 행성의 광물 가운데 가장 높은 것 (파랑 0 … 용암 3)
    public int HighestOpenOre
    {
        get
        {
            int best = 0;
            for (int p = 0; p < Balance.Planets.Length; p++)
                if (IsPlanetUnlocked(p)) best = Math.Max(best, Balance.Planets[p].ore);
            return best;
        }
    }

    // 구매 비용 광물 (강화 창·구매·연료 게이지가 모두 이것을 쓴다): Balance.CostOreFor, 못 가는 행성의 광물이면 열린 가장 높은 광물
    public int CostOre(int i) => Math.Min(Balance.CostOreFor(i, Data.levels[i]), HighestOpenOre);

    public int UpperOre(int i)
    {
        int ore = CostOre(i) + 1;
        return ore < Balance.OreName.Length ? ore : -1;
    }

    // 상위 광물 추가 요구(짝수 레벨에 위 단계 광물 UpperAmount개): 단계형 비용(tierOre)이 있는 업그레이드는
    // 레벨대가 이미 상위 광물로 올라가므로 제외한다. 지금은 모든 업그레이드가 단계형이거나 용암(최상위)이라 사실상 꺼져 있다.
    // 아직 캘 수 없는 광물(그 광물이 나는 행성이 잠겨 있음)은 요구하지 않는다.
    public bool NeedsUpper(int i) => Balance.Upgrades[i].tierCost == null && UpperOre(i) >= 0 && !IsMaxed(i)
        && (Data.levels[i] + 1) % Balance.UpperEvery == 0 && IsOreAvailable(UpperOre(i));

    // 그 광물이 나는 행성 중 하나라도 열려 있으면 캘 수 있는 광물이다
    public bool IsOreAvailable(int ore)
    {
        for (int p = 0; p < Balance.Planets.Length; p++)
            if (Balance.Planets[p].ore == ore && IsPlanetUnlocked(p)) return true;
        return false;
    }

    public bool CanBuy(int i)
    {
        if (!IsUnlocked(i) || IsMaxed(i) || Data.warehouse[CostOre(i)] < Cost(i)) return false;
        if (NeedsUpper(i) && Data.warehouse[UpperOre(i)] < Balance.UpperAmount) return false;
        return true;
    }

    public bool Buy(int i)
    {
        if (!CanBuy(i)) return false;
        Data.warehouse[CostOre(i)] -= Cost(i);
        if (NeedsUpper(i)) Data.warehouse[UpperOre(i)] -= Balance.UpperAmount;
        Data.levels[i]++;
        // 기지/탐사선 강화의 보상은 강화 갈림길이다 (ForkDue가 이번 회차 강화 수를 보고 연다). 예전의 영구 보상 고르기는 없앴다
        return true;
    }

    // 창고 광물로 지금 바로 살 수 있는 강화 수 (귀환 전 안내: 귀환하면 창고가 비워진다)
    public int AffordableUpgrades
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Balance.Upgrades.Length; i++) if (!Balance.IsRemoved(i) && CanBuy(i)) n++;
            return n;
        }
    }

    // ---------- 광물 변환 ----------
    // 2·3회차에는 하위 광물이 쓸 데 없이 쌓인다. 바로 위 광물로 ConvertRatio : 1 로 바꾼다 (강화 창 기지 쪽 아래 세 칸).
    // 위 광물이 나는 행성이 열려 있어야 하고, ConvertFromRun 회차부터 열린다.
    // 한 번에 바꾸는 양: 위 광물로 사는 강화 가운데 가장 적게 모자란 만큼을 채울 수 있으면 그만큼, 아니면 바꿀 수 있는 양의 절반.
    public bool ConvertOpenInRun => Balance.ConvertRatio > 0 && Data.expedition >= Balance.ConvertFromRun;
    public bool ConvertOpen(int from) => ConvertOpenInRun && from >= 0 && from + 1 < Balance.OreName.Length && IsOreAvailable(from + 1);

    // 위 광물(to)로 사는 강화 가운데 가장 적게 모자란 양 (모자란 강화가 없으면 0)
    public double ConvertShortfall(int to)
    {
        double best = 0;
        for (int i = 0; i < Balance.Upgrades.Length; i++)
        {
            if (Balance.IsRemoved(i) || !IsUnlocked(i) || IsMaxed(i) || CostOre(i) != to) continue;
            double lack = Cost(i) - Data.warehouse[to];
            if (lack > 0 && (best <= 0 || lack < best)) best = lack;
        }
        return best;
    }

    // 지금 누르면 받을 위 광물 수 (0이면 바꿀 수 없다). fillsShortfall: 모자란 강화 하나를 채우는 양인지
    public double ConvertGain(int from, out bool fillsShortfall)
    {
        fillsShortfall = false;
        if (!ConvertOpen(from)) return 0;
        double most = Math.Floor(Data.warehouse[from] / Balance.ConvertRatio);
        if (most < 1) return 0;
        double lack = Math.Ceiling(ConvertShortfall(from + 1));
        if (lack > 0 && lack <= most) { fillsShortfall = true; return lack; }
        return Math.Max(1, Math.Floor(most / 2));
    }

    // 변환한다. 받은 위 광물 수를 돌려준다 (0이면 바꾸지 않았다)
    public double Convert(int from)
    {
        double gain = ConvertGain(from, out _);
        if (gain <= 0) return 0;
        Data.warehouse[from] -= gain * Balance.ConvertRatio;
        Data.warehouse[from + 1] += gain;
        return gain;
    }

    // 탐사선 수치
    // 강화 효과는 레벨마다 체감이 나도록 크게 잡았다 (엔진·스캐너·채굴·화물칸 모두 이전보다 강함)
    // 엔진: Lv16이 최대 22m/s (레벨당 +1). 예전 Lv8 × 2m/s와 최고 속도는 같고 레벨당 효과는 절반 (옛 세이브는 Load에서 레벨 ×2)
    public float MoveSpeed => Balance.EngineSpeedBase + Balance.EngineSpeedPerLevel * Mathf.Min(Level(Balance.Up.Engine), Balance.Upgrades[(int)Balance.Up.Engine].maxLevel);
    // 스캔 범위는 심층 스캐너만 늘린다. 스캐너는 재사용 대기시간만 줄인다.
    // 광역 채굴(R): 일정 시간 동안 범위 안의 광물을 한꺼번에 캔다. 스캔은 E
    // 광역 채굴은 Signal 칸의 강화로 연다 (Lv1부터 사용). 레벨마다 범위 +1m, 지속 +1초
    public bool HasAreaBuff => IsUnlocked((int)Balance.Up.Signal) && Level(Balance.Up.Signal) >= 1;
    public float AreaRadius => 4f + 1f * Mathf.Min(Level(Balance.Up.Signal), 20);              // Lv1 5m → Lv20 24m
    public float AreaDuration => 5f + 0.75f * Mathf.Min(Level(Balance.Up.Signal), 20);         // Lv1 5.8초 → Lv20 20초
    public float AreaCooldown => 30f;                                                           // 재사용 대기시간 (지속 시간 포함)
    public float ScanRadius => (8f + 4f * Level(Balance.Up.DeepScanner))
        * (ForkIs(Balance.ForkScan, 1) ? Balance.ForkFocusRadiusMul : ForkIs(Balance.ForkScan, 2) ? Balance.ForkWideRadiusMul : 1f);   // 갈림길 '집중 스캔'·'넓은 스캔'
    public float ScanCooldown => Mathf.Max(0.8f, 4f - 0.2f * Level(Balance.Up.Scanner)) * (ForkIs(Balance.ForkScan, 1) ? Balance.ForkFocusCooldownMul : 1f);   // Lv1 3.8초 → Lv16에서 최소 0.8초 (그래서 스캐너 최대 레벨은 16)
    public float SignalRange => 16f * Level(Balance.Up.Signal);
    // 목표 레벨을 넘은 만큼 (무한 업그레이드 효과 배율에 쓴다)
    int Over(Balance.Up u) => Math.Max(0, Level(u) - Balance.Upgrades[(int)u].maxLevel);
    int Capped(Balance.Up u) => Math.Min(Level(u), Balance.Upgrades[(int)u].maxLevel);
    public double PerkBonus(int k) => Math.Pow(1 + Balance.Perks[k].perLevel, k < Data.perks.Length ? Data.perks[k] : 0);   // 연구도 곱으로 쌓인다

    // 채굴 팔: 단단함 1인 광물을 캐는 시간 = 1.6초 ÷ Balance.MinePower(레벨) (레벨마다 ×1.1, 새 도구 Lv6·12·18·24마다 ×2).
    //   실제 광물 하나의 시간은 여기에 광물·회차 단단함을 곱한다 (MineSecondsAt). 이 값만으로는 아주 작아진다 (Lv24 약 0.01초)
    public float MineTime
    {
        get
        {
            float t = Balance.MineBaseTime / Balance.MinePower(Level(Balance.Up.Mining));
            t *= Mathf.Pow(0.9f, Data.rewards[Balance.RewardMineSpeed]);   // 보상: 채굴 속도
            if (ForkIs(Balance.ForkDig, 2)) t *= Balance.ForkFastMineMul;   // 갈림길 '빠른 채굴'
            return Mathf.Max(1e-5f, t);
        }
    }
    // 이 광물 하나를 캐는 데 걸리는 시간(초): GameManager.MineStep·HbMineSeconds와 같은 식 (재해 배율은 빼고)
    public float MineSecondsAt(int ore) => MineTime * Balance.OreHardness[Mathf.Clamp(ore, 0, Balance.OreHardness.Length - 1)]
        * Balance.RunHardnessAt(Data.expedition);

    // 인크리멘탈: 레벨마다 ×1.35 (30 → Lv12 1.1K → Lv25 54K ...)
    public double CargoCap => CargoCapAt(Level(Balance.Up.Cargo));
    public double CargoCapAt(int lv) => Math.Round(Balance.CargoBase * Math.Pow(Balance.CargoGrowth, lv) * Milestone(lv) * PerkBonus(3) * RewardBonus(1) * StarMul
        * (ForkIs(Balance.ForkHaul, 1) ? Balance.ForkCargoMul : 1)   // 갈림길 '큰 화물칸'
        * (HasRelic(Balance.RelicOverload) ? Balance.RelicOverloadCargoMul : 1));   // 유물 '과적 허가'   // 채집량과 같은 배율을 받아 한 번 캐면 꽉 차는 일이 없게

    public double CargoTotal
    {
        get
        {
            double s = 0;
            foreach (var c in Data.cargo) s += c;
            return s;
        }
    }

    // 기지 수치
    public double RefineMultiplier => RefineAt(Level(Balance.Up.Refine), Level(Balance.Up.LavaCore));
    //   용암 코어는 없앴다: lava는 효과가 없다 (옛 세이브에 레벨이 남아 있어도 무시)
    //   Lv8을 넘은 레벨은 RefineGrowthHigh만큼만 오른다 (정제가 비용보다 빨리 커지지 않게)
    public double RefineAt(int refine, int lava) => Math.Pow(Balance.RefineGrowth, Math.Min(refine, Balance.HighLevelFrom))
        * Math.Pow(Balance.RefineGrowthHigh, Math.Max(0, refine - Balance.HighLevelFrom)) * Milestone(refine) * PerkBonus(1) * RewardBonus(2);
    // 매장지 1곳 채굴량 (10레벨 ×2는 붙지 않는다)
    //   기본 양(회차별 3·6·9…) × (1 + 채굴 팔 레벨) × (1 + 채집 증폭 25% × 레벨) × 연구·보상·항성 데이터
    public double DepositAmount => DepositAt(Level(Balance.Up.Collect));
    public double DepositAt(int lv) => DepositAt(lv, Level(Balance.Up.Mining));
    public double DepositAt(int collectLv, int armLv) => Math.Max(1, Math.Round(Balance.BaseYield(Data.expedition) * (1 + Math.Max(0, armLv))
        * (1 + Balance.CollectPerLevel * Math.Max(0, collectLv)) * PerkBonus(0) * RewardBonus(0) * StarMul
        * (ForkIs(Balance.ForkDig, 1) ? Balance.ForkDepositMul : 1) * StormYieldMul));   // 갈림길 '깊은 채굴'·'폭풍 채굴'(재해 중)

    // 시추 설비 한 번에 쌓는 양: 3 × 1.45^(Lv-1) × 10레벨마다 ×2 (Lv1 3, Lv5 13, Lv8 40, Lv10 ~170). 시추 효율 연구로 더 늘어난다
    // 회차 비용 배율을 곱한다: 비용이 회차마다 커지는데 시추량만 그대로라 2회차부터 쓸모가 없어졌다.
    //   예전에는 목표 배율(더 큼)을 곱해 시추를 먼저 사면 2·3회차가 5분 안팎으로 끝났다 (2026-12-15)
    public double DrillAmount => DrillAt(Level(Balance.Up.Drill));
    // Lv8을 넘은 레벨은 DrillGrowthHigh만큼만 오른다
    public double DrillAt(int lv) => Math.Max(1, Math.Round(Balance.DrillBase
        * Math.Pow(Balance.DrillGrowth, Math.Min(Math.Max(0, lv - 1), Balance.HighLevelFrom - 1))
        * Math.Pow(Balance.DrillGrowthHigh, Math.Max(0, lv - Balance.HighLevelFrom))
        * Milestone(lv) * PerkBonus(2) * RewardBonus(3) * StarMul * CostExpScale
        * (ForkIs(Balance.ForkEarn, 2) ? Balance.ForkAutoMul : 1)));   // 갈림길 '무인 기지'

    // 업그레이드 창 '지금 → 다음' 미리보기 (효과가 숫자인 무한 업그레이드만)
    public string EffectPreview(int i)
    {
        int lv = Data.levels[i];
        switch ((Balance.Up)i)
        {
            case Balance.Up.Cargo:   return "화물 " + Balance.Format(CargoCapAt(lv)) + " → " + Balance.Format(CargoCapAt(lv + 1));
            case Balance.Up.Collect: return "채집량 +" + (lv * Balance.CollectPerLevel * 100).ToString("0") + "% → +" + ((lv + 1) * Balance.CollectPerLevel * 100).ToString("0") + "%";
            case Balance.Up.Mining:  return "채굴량 " + Balance.Format(DepositAt(Level(Balance.Up.Collect), lv)) + " → " + Balance.Format(DepositAt(Level(Balance.Up.Collect), lv + 1));
            case Balance.Up.Drill:   return "시추 " + Balance.Format(DrillAt(Math.Max(1, lv))) + " → " + Balance.Format(DrillAt(lv + 1))
                                         + (lv > 0 ? "  ·  지금 1분에 +" + Balance.Format(DrillPerMinute) + " (지금 행성 기지)" : "");
            case Balance.Up.Refine:  return "제출 ×" + Balance.Ratio(RefineAt(lv, Level(Balance.Up.LavaCore))) + " → ×" + Balance.Ratio(RefineAt(lv + 1, Level(Balance.Up.LavaCore)));
            case Balance.Up.LavaCore:return "제출 ×" + Balance.Ratio(RefineAt(Level(Balance.Up.Refine), lv)) + " → ×" + Balance.Ratio(RefineAt(Level(Balance.Up.Refine), lv + 1));
            default: return null;
        }
    }

    // 시추 설비: 강화하면 지금 서 있는 행성에 기지가 있을 때 그 행성의 광석만 저절로 창고에 쌓인다 (Drill.cs)
    public bool HasDrill => Level(Balance.Up.Drill) >= 1;

    // 시추 한 번 (Drill.cs가 주기마다 부른다): planet = 지금 서 있는 행성 (비행 중이면 -1).
    //   그 행성에 기지가 있으면 그 행성 광물만 DrillAmount만큼 창고에 넣고 광물 번호를 돌려준다. 안 쌓였으면 -1.
    //   다른 행성 기지는 쌓지 않는다 (예전에는 기지 네 곳이 한꺼번에 쌓아 다른 지역 광물까지 들어왔다)
    public int DrillTick(int planet, out double amount)
    {
        amount = 0;
        if (!HasDrill || planet < 0 || planet >= Balance.Planets.Length || !IsBaseBuilt(planet)) return -1;
        int ore = Balance.Planets[planet].ore;
        amount = DrillAmount;
        Data.warehouse[ore] += amount;
        return ore;
    }

    // 시추 주기(초): 강화할수록 짧아진다
    public float DrillInterval => Math.Max(Balance.DrillMinInterval,
        Balance.DrillInterval - Balance.DrillIntervalStep * (Math.Max(1, Level(Balance.Up.Drill)) - 1));

    public bool IsScanned(int index) => index >= 0 && index < Data.scanned.Length && Data.scanned[index];

    public void MarkScanned(int index)
    {
        if (index >= 0 && index < Data.scanned.Length) Data.scanned[index] = true;
    }

    public bool IsHarvested(int index) => index >= 0 && index < Data.harvested.Length && Data.harvested[index];

    public void MarkHarvested(int index)
    {
        if (index >= 0 && index < Data.harvested.Length) Data.harvested[index] = true;
    }

    public void ClearHarvested(int index)
    {
        if (index >= 0 && index < Data.harvested.Length) Data.harvested[index] = false;
    }

    // 다시 자란 매장지는 새로 스캔해야 보인다 (스캔 기록이 남아 있으면 스캔 없이 바로 나타나므로 지운다)
    public void ClearScanned(int index)
    {
        if (index >= 0 && index < Data.scanned.Length) Data.scanned[index] = false;
    }

    // ---------- 프레스티지 ----------
    public double StarDataGain => Math.Floor(Balance.StarDataFor(Data.mined) * (HasRelic(Balance.RelicDataCore) ? Balance.RelicDataMul : 1));   // 유물 '데이터 코어'

    // 세이브 이관 (형식 3 전): 엔진 레벨(지금 레벨·회차 시작 레벨)을 ×2 (최대 Lv16). 형식 3 이상은 건드리지 않는다
    public static void MigrateEngineLevels(SaveData d)
    {
        if (d == null || d.saveVersion >= 3) return;
        int e = (int)Balance.Up.Engine, max = Balance.Upgrades[e].maxLevel;
        if (d.levels != null && e < d.levels.Length) d.levels[e] = Math.Min(max, d.levels[e] * 2);
        if (d.runStartLevels != null && e < d.runStartLevels.Length) d.runStartLevels[e] = Math.Min(max, d.runStartLevels[e] * 2);
    }

    // 세이브 이관 (형식 2 전, 정밀 착륙 칸이 '긴 정박'이던 세이브): 최대를 넘은 레벨을 최대로 내리고
    // 넘은 레벨들의 값(지금 정밀 착륙 비용 곡선 Balance.PerkCost 기준)을 항성 데이터로 돌려준다. 돌려준 양을 돌려준다.
    // 옛 '긴 정박' 비용 곡선은 커밋에 남아 있지 않아 지금 곡선으로 셈한다. 형식 2 이상 세이브는 건드리지 않는다
    public static double RefundLandingOverflow(SaveData d)
    {
        if (d == null || d.saveVersion >= 2 || d.perks == null || Balance.PerkLanding >= d.perks.Length) return 0;
        int max = Balance.Perks[Balance.PerkLanding].maxLevel;
        int lv = d.perks[Balance.PerkLanding];
        if (max <= 0 || lv <= max) return 0;
        double refund = 0;
        for (int l = max; l < lv; l++) refund += Balance.PerkCost(Balance.PerkLanding, l);
        d.perks[Balance.PerkLanding] = max;
        d.starData += refund;
        return refund;
    }

    public bool CanBuyPerk(int k) => k >= 0 && k < Data.perks.Length && !Balance.PerkMaxed(k, Data.perks[k]) && Data.starData >= Balance.PerkCost(k, Data.perks[k]);

    public bool BuyPerk(int k)
    {
        if (!CanBuyPerk(k)) return false;
        Data.starData -= Balance.PerkCost(k, Data.perks[k]);
        Data.perks[k]++;
        return true;
    }

    // 이어하기 때 회차 끝 화면을 어디부터 다시 띄우는가 (Idle.ResumeAfterLoad → Prestige.ResumeRunEnd). 세이브 값만 보는 순수 함수
    //   runEndStep 1: 기록 화면부터 (기록 → 보상 → 연구) · 2: 보상 카드부터 · 3: 연구·출발 창만 · 그 밖: 없음(바로 탐사)
    public enum RunEndResume { None = 0, Summary = 1, Reward = 2, Research = 3 }
    public static RunEndResume RunEndResumeOf(SaveData d)
    {
        if (d == null) return RunEndResume.None;
        switch (d.runEndStep)
        {
            case 1: return RunEndResume.Summary;
            case 2: return RunEndResume.Reward;
            case 3: return RunEndResume.Research;
            default: return RunEndResume.None;
        }
    }
    // 마지막 엔딩(미지의 행성 → 지구)을 막 본 뒤의 회차 끝 화면인가 (기록 화면 제목 '귀향', 연구 창의 무한 모드 안내)
    public static bool RunEndIsFinal(SaveData d) => d != null && d.finalSeen && d.runEndRun == Balance.FinalExpedition;

    // ---------- 회차 보상 유물 (RunEnd.cs, Balance.Relic*) ----------
    public bool HasRelic(int r) => Data.relicRun == r + 1;
    // 지금 유물을 주면 효과가 있는가 (이미 최대인 강화를 올리는 유물은 내지 않는다)
    public bool RelicUseful(int r)
    {
        if (r == Balance.RelicFreeEvolve) return !IsMaxed((int)Balance.Up.BaseEvolve);
        if (r == Balance.RelicCargo) return !IsMaxed((int)Balance.Up.Cargo);
        return r >= 0 && r < Balance.RelicCount;
    }
    // 회차 보상에 나오는 유물 (Balance.RelicOfferCount장). 세이브 시드 + 끝낸 회차로 정해 같은 화면을 다시 띄워도 같은 카드이고,
    //   직전 회차 보상에 나온 유물(prevMask)은 뺀다 (후보가 모자라면 다시 넣는다). 무한 모드에서 같은 조합이 되풀이되지 않게
    public static int[] RelicOfferAt(int seed, int run, int prevMask, Func<int, bool> useful)
    {
        var fresh = new List<int>();
        var again = new List<int>();
        for (int r = 0; r < Balance.RelicCount; r++)
        {
            if (useful != null && !useful(r)) continue;
            if ((prevMask & (1 << r)) != 0) again.Add(r); else fresh.Add(r);
        }
        var rng = new System.Random(unchecked(seed * 7919 + run * 104729 + 17));
        var pick = new List<int>();
        while (pick.Count < Balance.RelicOfferCount && (fresh.Count > 0 || again.Count > 0))
        {
            var from = fresh.Count > 0 ? fresh : again;
            int j = rng.Next(from.Count);
            pick.Add(from[j]);
            from.RemoveAt(j);
        }
        return pick.ToArray();
    }
    // 이번 회차 보상의 유물 카드. 이미 유물을 받았으면 없다
    public int[] RelicOffer()
    {
        if (Data.relicRun != 0) return new int[0];
        if (Data.metaSeed == 0) Data.metaSeed = NewMetaSeed();
        return RelicOfferAt(Data.metaSeed, Data.runEndRun, Data.relicPrevOffer, RelicUseful);
    }
    // 회차 보상을 고른 뒤 (연구를 골랐어도): 이번에 나온 유물을 적어 두어 다음 회차 보상에서 뺀다
    public void MarkRelicOffer(int[] offered)
    {
        int m = 0;
        if (offered != null) foreach (int r in offered) if (r >= 0 && r < 31) m |= 1 << r;
        Data.relicPrevOffer = m;
    }
    static int NewMetaSeed() => new System.Random(Guid.NewGuid().GetHashCode()).Next(1, int.MaxValue);

    // 회차 보상 유물: 고르는 순간 이미 새 회차라 바로 적용한다 (RunEnd.cs). 한 회차에 하나
    public void ApplyRelic(int r)
    {
        if (r < 0 || r >= Balance.RelicCount || Data.relicRun != 0) return;
        Data.relicRun = r + 1;
        Data.relicUses = 0;
        if (r == Balance.RelicFreeEvolve)
        {
            int evo = (int)Balance.Up.BaseEvolve;
            if (!IsMaxed(evo)) Data.warehouse[CostOre(evo)] += Cost(evo);   // 첫 기지/탐사선 강화 비용만큼
        }
        else if (r == Balance.RelicCargo)
        {
            int cargo = (int)Balance.Up.Cargo;
            if (!IsMaxed(cargo)) Data.levels[cargo]++;
        }
    }
    // 유물 카드 효과 설명 (지금 수치를 넣는다)
    public string RelicLine(int r)
    {
        int evo = (int)Balance.Up.BaseEvolve, cargo = (int)Balance.Up.Cargo;
        switch (r)
        {
            case Balance.RelicEarlyFork: return "이번 탐사의 갈림길이 강화 한 번 먼저 열림\n나르는·스캔 방식은 출발하자마자";
            case Balance.RelicFreeEvolve: return "첫 기지/탐사선 강화 비용을 창고에 넣어 둠\n" + Balance.OreName[CostOre(evo)] + " +" + Balance.Format(Cost(evo));
            case Balance.RelicAegis: return "재해에 맞아도 화물을 안 잃음\n이번 탐사에 " + Balance.RelicAegisHits + "번까지";
            case Balance.RelicTwinPath: return "캐는 방식 갈림길에서 카드 두 장\n두 효과가 함께 붙음";
            case Balance.RelicShortcut:
                return "1단계 목표 면제\n2단계 목표 " + Balance.Format(StageGoal(1)) + " → " + Balance.Format(Math.Round(StageGoal(1) * Balance.RelicShortcutGoalMul[1]))
                    + "\n대가 · 덜 캐면 항성 데이터도 줄어듦";
            case Balance.RelicDataCore:
                return "탐사를 끝낼 때 항성 데이터 ×" + Balance.RelicDataMul.ToString("0.0#")
                    + (Data.runEndGain > 0 ? "\n지난 탐사였다면 " + Balance.Format(Data.runEndGain) + " → " + Balance.Format(Math.Floor(Data.runEndGain * Balance.RelicDataMul)) + "개" : "");
            case Balance.RelicOverload:
                return "화물 한도 ×" + Balance.RelicOverloadCargoMul.ToString("0.0#") + " (" + Balance.Format(CargoCap) + " → " + Balance.Format(Math.Round(CargoCap * Balance.RelicOverloadCargoMul)) + ")"
                    + "\n대가 · 재해로 잃는 화물 ×" + Balance.RelicOverloadLossMul.ToString("0.0#");
            default: return IsMaxed(cargo) ? "화물칸 강화 +1레벨 (이미 최대라 효과 없음)"
                    : "화물칸 강화가 바로 1레벨 올라요 (광물 안 듦)\n화물 한도 " + Balance.Format(CargoCap) + " → " + Balance.Format(CargoCapAt(Level(Balance.Up.Cargo) + 1));
        }
    }

    // ---------- 무한 모드 목표 사다리 · 도전 과제 보상 (Balance.EndlessGoals, Achievements.cs) ----------
    // 이 세이브의 한 탐사 최고 항성 데이터. 옛 세이브(bestGain 없음)는 남은 기록과 지금 회차 몫 가운데 큰 값
    public static double BestRunGainOf(SaveData d)
    {
        if (d == null) return 0;
        double b = Math.Max(Math.Max(d.bestGain, d.runEndGain), Math.Max(d.runEndPrevGain, d.freeBestGain));
        if (d.mined != null) b = Math.Max(b, Balance.StarDataFor(d.mined));
        return b;
    }
    // 무한 모드 목표 i를 이루었는가 (조건만. 보상을 받았는지는 ladderDone)
    public static bool EndlessGoalMet(SaveData d, int i)
    {
        if (d == null || i < 0 || i >= Balance.EndlessGoals.Length) return false;
        var g = Balance.EndlessGoals[i];
        return (g.freeRuns <= 0 || d.freeRuns >= g.freeRuns) && (g.dataTotal <= 0 || d.starDataTotal >= g.dataTotal) && (g.freeRuns > 0 || g.dataTotal > 0);
    }
    public static double EndlessGoalReward(SaveData d, int i) => Math.Max(1, Math.Round(BestRunGainOf(d) * Balance.EndlessGoals[i].rewardMul));
    // 무한 모드 목표 조건 문구 ("무한 탐사 5번 끝내기" / "항성 데이터 모두 300개 받기")
    public static string EndlessGoalText(int i)
    {
        var g = Balance.EndlessGoals[i];
        return g.freeRuns > 0 ? "무한 탐사 " + g.freeRuns + "번 끝내기" : "항성 데이터 모두 " + Balance.Format(g.dataTotal) + "개 받기";
    }
    // 아직 안 이룬 첫 목표 (없으면 -1)
    public static int NextEndlessGoal(SaveData d)
    {
        for (int i = 0; i < Balance.EndlessGoals.Length; i++) if ((d.ladderDone & (1 << i)) == 0) return i;
        return -1;
    }
    // 새로 이룬 목표를 모두 준다 (한 번씩). 새로 이룬 목표 비트와 준 항성 데이터를 runEndLadder/runEndLadderGain에 남긴다
    public static double PayEndlessGoals(SaveData d)
    {
        if (d == null) return 0;
        int mask = 0;
        double gain = 0;
        for (int i = 0; i < Balance.EndlessGoals.Length && i < 31; i++)
        {
            if ((d.ladderDone & (1 << i)) != 0 || !EndlessGoalMet(d, i)) continue;
            d.ladderDone |= 1 << i;
            mask |= 1 << i;
            gain += EndlessGoalReward(d, i);
        }
        d.starData += gain;   // 쓸 수 있는 양에만 (생산 배율 StarMul은 그대로)
        d.runEndLadder = mask;
        d.runEndLadderGain = gain;
        return gain;
    }

    // 도전 과제 한 개의 보상: 이 세이브의 한 탐사 최고 항성 데이터 × AchievementGainShare (최소 AchievementStarDataMin)
    public static double AchievementRewardOf(SaveData d) => Math.Max(Balance.AchievementStarDataMin, Math.Round(BestRunGainOf(d) * Balance.AchievementGainShare));
    // 보상을 주지 않는 도전 과제 자리 (Achievements.AchIds 순서): 1번은 없어진 옛 '갈림길'(id "forks")
    public const int AchNoRewardMask = 1 << 1;
    // 달성했고(unlocked[i]) 아직 보상을 받지 않은 과제 비트
    public static int AchievementPayMask(int rewarded, bool[] unlocked)
    {
        int m = 0;
        for (int i = 0; unlocked != null && i < unlocked.Length && i < 31; i++)
            if (unlocked[i] && (rewarded & (1 << i)) == 0 && (AchNoRewardMask & (1 << i)) == 0) m |= 1 << i;
        return m;
    }

    // 지구 귀환: 항성 데이터를 받고 다음 탐사로 초기화한다. 연구·항성 데이터·회차는 남는다. 받은 양을 돌려준다.
    public double CompleteExpedition()
    {
        double gain = StarDataGain;
        var old = Data;
        // 기록 화면용: 이번 회차에 산 강화 수 (회차 시작 레벨과 비교)
        int bought = 0;
        for (int i = 0; i < old.levels.Length; i++)
        {
            int start = old.runStartLevels != null && i < old.runStartLevels.Length ? old.runStartLevels[i]
                : (i == (int)Balance.Up.Engine || i == (int)Balance.Up.Scanner ? 1 : 0);
            bought += Math.Max(0, old.levels[i] - start);
        }
        // 무한 모드 기록 (최단 시간·최고 항성 데이터)
        bool free = old.expedition > Balance.FinalExpedition;
        bool newBest = free && old.runSeconds > 0 && (old.freeBestSeconds <= 0 || old.runSeconds < old.freeBestSeconds);
        int harmonyThisRun = 0;
        for (int p = 0; p < 31; p++) if ((old.harmonyRunMask & (1 << p)) != 0) harmonyThisRun++;
        Data = new SaveData
        {
            storyVer = 1,
            saveVersion = SaveData.CurrentVersion,
            // 회차 끝 화면(기록 → 회차 보상 → 연구)을 아직 거치지 않았다. 결과 창이 바로 띄우고, 끄거나 마지막 엔딩(FinalEnding)처럼
            // 창을 거치지 않으면 이어하기 때 띄운다 (Idle.cs ResumeAfterLoad)
            runEndStep = 1,
            runEndRun = old.expedition,
            runEndSeconds = old.runSeconds,
            runEndUpgrades = bought,
            runEndForks = FixLength(old.forks, Balance.ForkCount),
            runEndGain = gain,
            runEndHarmony = harmonyThisRun,
            runEndPrevSeconds = old.runEndSeconds,   // 앞 회차 기록 (회차 끝마다 덮어쓰므로 지금 남은 것이 바로 앞 회차)
            runEndPrevGain = old.runEndGain,
            runEndFreeBest = newBest,
            freeRuns = old.freeRuns + (free ? 1 : 0),
            freeBestSeconds = newBest ? old.runSeconds : old.freeBestSeconds,
            freeBestGain = free ? Math.Max(old.freeBestGain, gain) : old.freeBestGain,
            forkCardsSeen = old.forkCardsSeen,
            achRewarded = old.achRewarded,   // 도전 과제 보상은 세이브마다 한 번 (Achievements.cs)
            relicPrevOffer = old.relicPrevOffer,   // 직전 회차 보상에 나온 유물 (다음 보상에서 뺀다)
            bestGain = Math.Max(BestRunGainOf(old), gain),
            ladderDone = old.ladderDone,
            metaSeed = old.metaSeed != 0 ? old.metaSeed : NewMetaSeed(),
            expedition = old.expedition + 1,
            starData = old.starData + gain,
            starDataTotal = old.starDataTotal + gain,
            perks = (int[])old.perks.Clone(),
            rewards = (int[])old.rewards.Clone(),
            rewardPending = old.rewardPending,
            endingSeen = old.endingSeen,
            finalSeen = old.finalSeen,   // 마지막 엔딩을 본 기록은 자유 탐사 내내 남는다
            // 한 번 본 안내는 다음 회차에 다시 띄우지 않는다 (드론·광역 채굴 '구매' 카드와 튜토리얼 판별이 되풀이되지 않게)
            tutorialVer = old.tutorialVer,
            tutorialStep = old.tutorialStep,
            droneHintShown = old.droneHintShown,
            areaHintShown = old.areaHintShown,
            keyGuideShown = old.keyGuideShown,
            hazardSeen = old.hazardSeen != null ? (bool[])old.hazardSeen.Clone() : new bool[Balance.HazardNames.Length],   // 한 번 크게 본 재해 안내는 다음 탐사에도 작게
            hopHintShown = old.hopHintShown,
            harmonyLogs = old.harmonyLogs,   // 찾은 하모니 호 기록 조각은 다음 회차에도 남는다
            runRewards = old.runRewards != null ? (int[])old.runRewards.Clone() : new int[Balance.Perks.Length],
            lastSeenUtc = old.lastSeenUtc,
        };   // 갈림길(forks, forkTwin)·회차 플레이 시간(runSeconds)·유물(relicRun, relicUses)은 새 회차에서 비운다
        PayEndlessGoals(Data);   // 무한 모드 목표 사다리: 새로 이룬 목표의 보상 (한 번씩, runEndLadder에 기록)
        // 강화 레벨 전부와 화물칸의 광물은 다음 회차로 이어진다. 기지도 남는다 (2회차부터 기지를 다시 세우지 않는다)
        Data.levels = (int[])old.levels.Clone();
        Data.runStartLevels = (int[])old.levels.Clone();
        Data.cargo = (double[])old.cargo.Clone();
        for (int p = 0; p < Data.baseBuilt.Length; p++) Data.baseBuilt[p] = true;
        // 다음 탐사에서는 1회차 대사를 반복하지 않는다 (회차 시작 대사는 따로 한다)
        for (int i = 0; i < Data.novaSaid.Length; i++) Data.novaSaid[i] = true;
        return gain;
    }

    public void AddCargo(int ore, double amount)
    {
        if (amount <= 0) return;
        Data.cargo[ore] += amount;
        if (ForkIs(Balance.ForkHaul, 3) && CargoTotal >= CargoCap) AutoSend();   // 갈림길 '자동 전송'
    }

    // 재해로 화물을 잃는다: 광물마다 비율만큼(올림) 줄인다. 잃은 총량을 돌려준다.
    //   유물 '방호 부표'가 막았으면 0을 돌려주고 LastLossShielded를 켠다 (화물이 비었으면 횟수를 쓰지 않는다)
    [NonSerialized] public bool LastLossShielded;
    public double LoseCargo(double fraction)
    {
        LastLossShielded = false;
        if (HasRelic(Balance.RelicAegis) && Data.relicUses < Balance.RelicAegisHits && CargoTotal > 0 && fraction > 0)
        {
            Data.relicUses++;
            LastLossShielded = true;
            return 0;
        }
        if (ForkIs(Balance.ForkHazard, 3)) fraction = Math.Min(1, fraction * Balance.ForkStormLossMul);   // 갈림길 '폭풍 채굴'의 대가
        if (HasRelic(Balance.RelicOverload)) fraction = Math.Min(1, fraction * Balance.RelicOverloadLossMul);   // 유물 '과적 허가'의 대가
        double lost = 0;
        for (int k = 0; k < Data.cargo.Length; k++)
        {
            double cut = Math.Min(Data.cargo[k], Math.Ceiling(Data.cargo[k] * fraction - 1e-9));   // 부동소수 오차로 1개 더 잃지 않게
            if (cut <= 0) continue;
            Data.cargo[k] -= cut;
            lost += cut;
        }
        return lost;
    }

    // 다른 행성으로 떠날 때의 자동 보관: 정제 없이 화물 그대로 창고에 넣는다.
    // (정제 배율은 기지에서 직접 제출하거나 드론을 쓸 때만. 재해 속에서 기지까지 돌아갈 이유가 된다)
    public double BankCargoRaw()
    {
        double total = 0;
        for (int k = 0; k < Data.cargo.Length; k++)
        {
            // 갈림길 '궤도 수송': 떠날 때 실은 화물에도 정제 배율이 붙는다
            double v = ForkIs(Balance.ForkHaul, 2) ? Math.Floor(Data.cargo[k] * RefineMultiplier) : Data.cargo[k];
            Data.warehouse[k] += v;
            total += v;
            Data.cargo[k] = 0;
        }
        return total;
    }

    // 화물을 기지 창고로 내린다. 정제 장치 레벨만큼 양이 늘어난다. 제출된 총량을 돌려준다.
    public double Submit()
    {
        double total = 0;
        double mul = RefineMultiplier * (ForkIs(Balance.ForkEarn, 1) ? Balance.ForkSubmitMul : 1);   // 갈림길 '현장 정제'
        if (ForkIs(Balance.ForkEarn, 3) && CargoTotal >= CargoCap * Balance.ForkFullShare) mul *= Balance.ForkFullSubmitMul;   // 갈림길 '만선 정제'
        for (int k = 0; k < Data.cargo.Length; k++)
        {
            double got = Math.Round(Data.cargo[k] * mul);   // 제출량은 정수로
            Data.warehouse[k] += got;
            total += got;
            Data.cargo[k] = 0;
        }
        return total;
    }

    static SaveData TryRead(string path)
    {
        FlushSaves();   // 백그라운드 저장이 아직 쓰는 중이면 끝난 파일을 읽는다
        try
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return null;
            return JsonUtility.FromJson<SaveData>(text);
        }
        catch (Exception e)
        {
            Debug.LogWarning("세이브 읽기 실패 (" + Path.GetFileName(path) + "): " + e.Message);
            return null;
        }
    }

    public void Load()
    {
        FlushSaves();
        if (!File.Exists(SavePath) && !File.Exists(SavePath + ".bak")) return;

        // 본 파일이 깨졌으면 직전 저장본(.bak)을 읽는다. 둘 다 깨졌으면 손상 파일을 옮겨 두고 새로 시작한다.
        var loaded = TryRead(SavePath);
        if (loaded == null)
        {
            loaded = TryRead(SavePath + ".bak");
            if (loaded != null) Debug.LogWarning("세이브가 손상되어 직전 저장본으로 복구했습니다");
            else if (File.Exists(SavePath))
            {
                try { File.Copy(SavePath, SavePath + ".corrupt", true); } catch { }
                Debug.LogWarning("세이브 로드 실패, 새로 시작합니다 (손상 파일은 .corrupt로 보관)");
            }
        }
        Data = loaded ?? new SaveData { saveVersion = SaveData.CurrentVersion };   // 둘 다 깨져 새로 시작하면 이관(엔진 ×2 등)을 하지 않는다

        Data.levels = FixLength(Data.levels, Balance.Upgrades.Length);
        Data.warehouse = FixLength(Data.warehouse, Balance.OreName.Length);
        Data.cargo = FixLength(Data.cargo, Balance.OreName.Length);
        Data.mined = FixLength(Data.mined, Balance.OreName.Length);
        Data.baseBuilt = FixLength(Data.baseBuilt, Balance.Planets.Length);
        Data.novaSaid = FixLength(Data.novaSaid, SaveData.NovaLineCount);
        Data.perks = FixLength(Data.perks, Balance.Perks.Length);
        Data.rewards = FixLength(Data.rewards, Balance.Rewards.Length);
        Data.hazardSeen = FixLength(Data.hazardSeen, Balance.HazardNames.Length);
        Data.forks = FixLength(Data.forks, Balance.ForkCount);
        Data.rewardPending = 0;   // 예전 세이브에 밀려 있던 보상 고르기는 버린다 (이미 고른 보상 배율은 남는다)
        // 예전 세이브(회차마다 강화 4번, 최대 Lv12)의 기지/탐사선 강화 레벨을 새 최대(회차마다 3번)로 줄인다
        int evoIdx = (int)Balance.Up.BaseEvolve;
        if (Data.levels[evoIdx] > EvolveCap) Data.levels[evoIdx] = EvolveCap;
        if (Data.runStartLevels != null && evoIdx < Data.runStartLevels.Length && Data.runStartLevels[evoIdx] > Data.levels[evoIdx])
            Data.runStartLevels[evoIdx] = Data.levels[evoIdx];
        Data.runRewards = FixLength(Data.runRewards, Balance.Perks.Length);
        Data.runEndForks = FixLength(Data.runEndForks, Balance.ForkCount);
        // 정밀 착륙 칸이 '긴 정박'(최대 6)이던 세이브(형식 2 전): 최대를 넘은 레벨만큼 항성 데이터를 돌려준다 (그다음 줄에서 최대로 자른다)
        double landingRefund = RefundLandingOverflow(Data);
        if (landingRefund > 0) Debug.Log("세이브 이관: 정밀 착륙 최대 초과분 항성 데이터 +" + landingRefund + " 환급");
        for (int k = 0; k < Data.perks.Length; k++)   // 최대가 있는 연구(정밀 착륙)는 최대로 자른다
            if (Balance.Perks[k].maxLevel > 0 && Data.perks[k] > Balance.Perks[k].maxLevel) Data.perks[k] = Balance.Perks[k].maxLevel;
        if (Data.runEndStep < 0 || Data.runEndStep > 3) Data.runEndStep = 0;
        if (Data.expedition < 1) Data.expedition = 1;
        if (Data.relicRun < 0 || Data.relicRun > Balance.RelicCount) Data.relicRun = 0;
        // 메타 4차 필드 (옛 세이브는 0): 유물 사용 횟수·두 번째 갈림길 카드는 범위만 맞추고, 유물 뽑기 시드는 없으면 정한다
        if (Data.relicUses < 0) Data.relicUses = 0;
        if (Data.forkTwin < 0 || Data.forkTwin > 3) Data.forkTwin = 0;
        if (Data.metaSeed == 0) Data.metaSeed = NewMetaSeed();
        // 세이브 형식 2 (무한 기록·도전 과제 보상 비트·유물·골라 본 카드): 옛 세이브는 모두 0에서 시작한다.
        //   도전 과제 보상 비트가 0이라 이미 달성한 과제의 보상은 이어하기 때 한 번 몰아서 받는다 (Achievements.PayPendingAchievements)
        if (Data.saveVersion <= 0)
        {
            // 옛 세이브 (saveVersion이 생기기 전): 새 필드는 기본값(회차 끝 화면 없음, 이번 회차 기록 조각 없음)으로 시작한다.
            // 형식이 바뀌어 옮겨 담을 것이 생기면 여기에 버전별로 적는다
        }
        // 형식 3 (엔진 최대 Lv8 → Lv16, 레벨당 +2 → +1m/s): 옛 엔진 레벨을 ×2로 옮겨 같은 속도를 지킨다 (Lv1 8m/s → Lv2 8m/s)
        if (Data.saveVersion < 3) MigrateEngineLevels(Data);
        Data.saveVersion = SaveData.CurrentVersion;
        // 캔 매장지 기록은 그대로 불러온다. 다시 자라는 시간은 GameManager.ResetRunSession이 불러온 시점부터 새로 잰다.
        // (불러올 때 전부 다시 자란 것으로 치면 저장하고 이어하기만 해도 재생 대기 없이 광물이 가득 찬다)
        if (Data.harvested == null) Data.harvested = new bool[Balance.TotalDeposits];
        if (Data.scanned == null) Data.scanned = new bool[Balance.TotalDeposits];
        // 행성별 매장지 수가 바뀌면 뒤 행성들의 매장지 번호가 밀린다. 이전 세이브는 행성마다 기록을 새 번호로 옮겨 담는다.
        Data.harvested = RemapDeposits(Data.harvested);
        Data.scanned = RemapDeposits(Data.scanned);
        Data.harvested = FixLength(Data.harvested, Balance.TotalDeposits);
        Data.scanned = FixLength(Data.scanned, Balance.TotalDeposits);

        // 업그레이드 레벨이 최대를 넘으면 최대로 맞춘다 (기지 확장 → 다음 기지/탐사선 강화로 바뀐 세이브 대응)
        for (int i = 0; i < Data.levels.Length; i++)
            if (!Balance.Upgrades[i].infinite) Data.levels[i] = Math.Min(Data.levels[i], Balance.Upgrades[i].maxLevel);

        // 이전 세이브에 남은 소수점 자원량을 정수로 맞춘다
        for (int k = 0; k < Data.warehouse.Length; k++)
        {
            Data.warehouse[k] = Math.Round(Data.warehouse[k]);
            Data.cargo[k] = Math.Round(Data.cargo[k]);
            Data.mined[k] = Math.Round(Data.mined[k]);
        }
    }

    // 지금까지 쓰였던 행성별 매장지 수 (세이브 길이로 어느 판인지 알아낸다)
    static readonly int[][] OldDepositLayouts =
    {
        new[] { 120, 160, 200, 200 },   // 처음 판 (합 680)
        new[] { 220, 160, 200, 200 },   // 암석 행성만 늘린 판 (합 780)
    };

    static bool[] RemapDeposits(bool[] src)
    {
        if (src == null || src.Length == Balance.TotalDeposits) return src;
        foreach (var layout in OldDepositLayouts)
        {
            int sum = 0;
            foreach (var n in layout) sum += n;
            if (sum != src.Length || layout.Length != Balance.Planets.Length) continue;
            var dst = new bool[Balance.TotalDeposits];
            int oldOff = 0;
            for (int p = 0; p < layout.Length; p++)
            {
                int n = Math.Min(layout[p], Balance.Planets[p].deposits);
                Array.Copy(src, oldOff, dst, Balance.DepositOffset(p), n);
                oldOff += layout[p];
            }
            return dst;
        }
        return src;   // 모르는 길이면 FixLength가 길이만 맞춘다
    }

    static T[] FixLength<T>(T[] src, int len)
    {
        var dst = new T[len];
        if (src != null) Array.Copy(src, dst, Math.Min(src.Length, len));
        return dst;
    }

    // 마지막으로 쓴 내용: 10초 자동 저장 때 바뀐 게 없으면 디스크에 다시 쓰지 않는다
    static string lastSavedPath, lastSavedJson;

    // 디스크 쓰기는 백그라운드에서 차례대로 한다 (메인 스레드에서 쓰면 저장 한 번에 약 21ms 멈춰
    // 기지 제출·건설, 채굴 2초 뒤, 10초 자동 저장마다 화면이 멈칫한다). JSON은 여기(메인 스레드)서 다 만들어 넘기므로
    // 쓰는 동안 게임 데이터가 바뀌어도 상관없다. 읽기(불러오기·칸 요약)와 종료 직전에는 FlushSaves로 밀린 쓰기를 끝까지 기다린다.
    static readonly object saveQueueLock = new object();
    static System.Threading.Tasks.Task saveQueue = System.Threading.Tasks.Task.CompletedTask;

    public void Save()
    {
        try
        {
            // 한 줄 JSON: 매장지 기록(bool 1,820개 × 2)이 줄마다 들여쓰기되어 55KB였다 → 약 1/4. 불러오기는 두 형식 모두 읽는다
            Data.lastSeenUtc = NowUtcMinute;   // 오프라인 보상 기준 시각 (분 단위라 같은 분 안의 저장은 내용이 같으면 건너뛴다)
            string json = JsonUtility.ToJson(Data, false);
            string path = SavePath;
            if (json == lastSavedJson && path == lastSavedPath && File.Exists(path)) return;
            lastSavedPath = path;
            lastSavedJson = json;
            lock (saveQueueLock)
                saveQueue = saveQueue.ContinueWith(_ => WriteSaveFile(path, json), System.Threading.Tasks.TaskScheduler.Default);
        }
        catch (Exception e)
        {
            Debug.LogWarning("세이브 실패: " + e.Message);
        }
    }

    // 원자적 저장: 임시 파일에 다 쓴 뒤 교체한다 (쓰는 도중 꺼져도 원본이 깨지지 않는다). 직전 저장본은 .bak으로 남긴다.
    static void WriteSaveFile(string path, string json)
    {
        try
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, json);
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
            else File.Move(tmp, path);
        }
        catch (Exception e)
        {
            if (ReferenceEquals(lastSavedJson, json)) lastSavedJson = null;   // 실패한 내용은 다음 저장 때 다시 쓴다
            Debug.LogWarning("세이브 실패: " + e.Message);
        }
    }

    // 밀린 저장 쓰기가 끝날 때까지 기다린다 (불러오기·칸 요약 전, 게임 종료 직전)
    public static void FlushSaves()
    {
        System.Threading.Tasks.Task pending;
        lock (saveQueueLock) pending = saveQueue;
        if (pending.IsCompleted) return;
        try { pending.Wait(5000); } catch (Exception) { }
    }
}
