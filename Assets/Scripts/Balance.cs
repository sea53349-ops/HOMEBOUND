using UnityEngine;

// 밸런스 테이블: 행성 4곳, 광물 4종, 탐사선/기지 강화, 회차(프레스티지) 배율. 현재 규칙 요약은 Docs/GAME_DESIGN_v5.md
public static partial class Balance
{
    // 광물 4종. 행성 하나당 광물 하나가 나온다.
    public static readonly string[] OreName = { "청색 결정", "금빛 광석", "보라 성운 결정", "용암 결정" };
    // 회차별 광물 모델 (VARCO): 회차가 오를수록 더 단단하고 큰 광물. 없으면 OreModel을 크기만 바꿔 쓴다
    static readonly string[] OreRunName = { "blue", "gold", "violet", "lava" };
    // 회차별 모델 (사용자 지정): 1회차 = 새 1단계(r1), 2회차 = 원래 광물(OreModel), 3·4회차 = 새 2단계(r2)
    //   (VARCO 3·4단계는 모델이 깨져서 쓰지 않는다)
    //   용암 결정은 3회차부터 전용 모델 ore_lava_r3.glb (r2 용암 모델이 깨져 보였다). 파일이 없으면 null → 기본 모델을 크기만 바꿔 쓴다
    public static string OreRunModel(int ore, int run) =>
        run == 2 ? OreModel[ore] : ore == 3 && run >= 3 ? "Models/ore_lava_r3.glb" : "Models/ore_" + OreRunName[ore] + "_r" + (run <= 1 ? 1 : 2) + ".glb";
    // 광물 크기: 1회차 파랑 1.3m에서 4회차 빨강 1.8m까지 천천히 커진다
    public static float OreSize(int ore, int run)
    {
        int k = (UnityEngine.Mathf.Clamp(run, 1, 4) - 1) * 4 + UnityEngine.Mathf.Clamp(ore, 0, 3);
        return 1.3f + (1.8f - 1.3f) * k / 15f;   // 1회차 파랑 1.3m → 4회차 빨강 1.8m
    }
    // ---------- 광물 단단함과 채굴 팔 (2026-12-15 사용자: "곡괭이 강화를 할 이유를 못 느끼겠어. 후반 강도를 크게") ----------
    // 광물 하나를 캐는 시간 = GameState.MineTime(= MineBaseTime ÷ MinePower(채굴 팔 레벨)) × OreHardness[광물] × RunHardnessAt(회차).
    //   곡괭이는 0.5초마다 한 번 내리쳐서 타격 수 = 시간 ÷ 0.5 (HbStaging.HbMineHitsTotal, 최소 2).
    // 예전(1.8·2.8·4.0, 채굴 팔 Lv8에서 0.25초 바닥)에는 2회차부터 모든 광물이 강화와 상관없이 2타였다.
    // 지금: 그 행성을 캘 때의 적정 레벨이면 3~4타(1회차 첫 광물 4~5타와 비슷), 이번 회차에 채굴 팔을 안 올리면
    //   그 회차 뒤 행성 광물이 3~4배(1회차 용암 12타, 2회차 용암 11타, 3회차 용암 11타 vs 적정 3~4타).
    //   회차마다 채굴 팔 최대가 오르는 구간(1회차 0→8, 2회차 8→16, 3회차 16→20, 4회차 20→24)에 새 도구가 하나씩 들어 있어
    //   도구가 바뀌는 순간 타격 수가 절반으로 준다 (MineToolBoost). 표는 Docs/GAME_DESIGN_v5.md 밸런스 장, 근거는 Tools/balance_sim.py
    public static readonly float[] OreHardness = { 1.3f, 1.8f, 2.6f, 3.6f };   // 파랑 < 노랑 < 보라 < 용암 (예전 1.3·1.5·2.1·2.8)
    public static readonly float[] RunHardness = { 1f, 4f, 16f, 48f };          // 회차별 단단함 (예전 1·1.8·2.8·4)
    // 표를 넘은 무한 모드: 회차마다 ×1.46 (= 채굴 팔 회차 최대 +4레벨의 속도 1.1^4. 적정 강화면 타격 수가 회차마다 그대로)
    public const float RunHardnessFreeGrowth = 1.46f;
    public static float RunHardnessAt(int run) => run <= RunHardness.Length ? RunHardness[UnityEngine.Mathf.Max(1, run) - 1]
        : RunHardness[RunHardness.Length - 1] * UnityEngine.Mathf.Pow(RunHardnessFreeGrowth, run - RunHardness.Length);
    public const float MineBaseTime = 1.6f;       // 채굴 팔 Lv0, 단단함 1인 광물을 캐는 시간(초)
    public const float MineLevelGrowth = 1.1f;    // 채굴 팔 레벨마다 채굴 속도 ×1.1
    public const float MineToolBoost = 2f;        // 새 도구(Lv6·12·18·24, MiningTools)마다 채굴 속도 ×2
    // 채굴 속도 배율: Lv0 1, Lv6 3.5, Lv8 4.3, Lv12 12.6, Lv16 18.4, Lv18 44.5, Lv20 54, Lv24 158
    public static float MinePower(int miningLevel) => UnityEngine.Mathf.Pow(MineLevelGrowth, UnityEngine.Mathf.Max(0, miningLevel))
        * UnityEngine.Mathf.Pow(MineToolBoost, MiningToolAt(miningLevel));
    public static readonly string[] OreModel = { "Models/ore_crystal_blue.glb", "Models/ore_crystal_gold.glb", "Models/ore_crystal_violet.glb", "Models/ore_crystal_lava.glb" };

    // 채굴 1회당 얻는 자원 양
    // 광물 한 번 캘 때의 기본 양: 1회차 3, 2회차 10, 3회차 14, 그 뒤 회차마다 +3. 채굴 팔 1레벨마다 이 기본 양만큼 더 나온다
    //   예전 3·6·9: 2·3회차 광물이 단단해져(RunHardness) 한 곳에 드는 시간이 2배 남짓 늘어난 만큼 한 곳의 양을 올렸다 (balance_sim forks)
    public static readonly double[] BaseYieldByRun = { 3, 10, 14 };
    public static double BaseYield(int run)
    {
        int n = BaseYieldByRun.Length;
        run = UnityEngine.Mathf.Max(1, run);
        return run <= n ? BaseYieldByRun[run - 1] : BaseYieldByRun[n - 1] + 3.0 * (run - n);
    }
    public const double CollectPerLevel = 0.25;   // 채집 증폭: 레벨마다 채집량 +25% (더하기)
    public const double DepositYield = 6;   // 매장지 1곳당 기준 채굴량 (암석 행성 320곳 × 6 = 1,920). 실제 회차 기본량은 BaseYield. 여기에 채집 증폭·보상·연구·항성 데이터 배율이 곱해진다 (GameState.DepositAt)

    // 화물칸 기본 용량. 레벨마다 ×CargoGrowth (GameState.CargoCapAt)
    public const int CargoBase = 30;

    // 행성마다 탐사기지 하나를 세울 때 화물에서 쓰는 해당 행성 자원 양
    public const int BaseBuildCost = 5;

    // 업그레이드 상위 광물 요구: 이 레벨마다(짝수 레벨) 바로 위 단계 광물을 UpperAmount개 추가로 낸다.
    // 단계형 비용(UpgradeDef.tierCost)이 있는 업그레이드에는 적용하지 않는다 (CostOreFor가 이미 상위 광물로 올린다).
    // 지금은 모든 업그레이드에 tierCost가 있어 꺼져 있다.
    public const int UpperEvery = 2;
    // 업그레이드 비용 배율 (tierCost·baseCost에 곱한다). 단계 목표 광물량 배율(StageGoalScale)과 함께 맞춘다.
    // 플레이타임 모델: 세 회차 숙련 38~55분(실제 약 1.5배), 1회차 > 2회차 > 3회차. 수치 근거는 아래 ExpeditionGoalMul 설명과 Tools/balance_sim.py forks
    public const double CostScale = 0.65;

    // 다음 기지/탐사선 강화 비용 표. 실제 비용은 GameState.CostAt이 첫 칸(100)만 기준으로 삼아
    //   100 × 광물 배율(OreCostMul) × FixedCostGrowth^레벨 × CostScale × 회차 배율 로 계산한다 (둘째 칸부터는 쓰이지 않는다. 광물 종류는 CostOreFor: 1·4·7 파랑, 2·5·8 노랑, 3·6·9 보라)
    public static readonly double[] EvolveCosts = { 100, 125, 150, 170, 100, 120, 140, 160, 180 };
    public const int UpperAmount = 2;

    // 드론: 1단계(보라 광석) 해금 후 기지 밖에서 F를 누르면 화물 전부를 기지로 나른다. 재사용 대기시간은 DroneCooldowns.
    // 2단계(용암 광석, 비용은 Upgrades의 tierCost)는 그때 가진 화물을 전부 나른다.
    // 드론 재사용 대기시간(초): 레벨별 (Lv1 30초, Lv2 10초). 한 번에 화물 전부를 나른다.
    public static readonly float[] DroneCooldowns = { 30f, 10f };
    public const float DroneSpeed = 12f;

    // 시추 설비: 지금 서 있는 행성에 기지가 있으면 그 행성의 광석만 주기마다 창고에 쌓는다 (다른 행성 기지·비행 중은 쌓지 않는다, GameState.DrillTick).
    // 주기: Lv1 15초에서 레벨마다 DrillIntervalStep초씩 줄어 최소 DrillMinInterval초 (Lv8 4.5초, Lv9부터 4초).
    // 한 번에 쌓는 양은 GameState.DrillAt (DrillBase × DrillGrowth^(Lv-1) × 회차 비용 배율). 단계 목표 누적량에는 들어가지 않는 보조 수입.
    public const float DrillInterval = 15f;
    public const float DrillIntervalStep = 1.5f;
    public const float DrillMinInterval = 4f;

    // 행성 맵의 매장지 번호: 행성 p의 첫 매장지 번호 (세이브의 채굴 기록에 쓴다)
    public static int DepositOffset(int p)
    {
        int s = 0;
        for (int i = 0; i < p; i++) s += Planets[i].deposits;
        return s;
    }

    public static int TotalDeposits => DepositOffset(Planets.Length);

    public struct PlanetDef
    {
        public string name;
        public string desc;
        public int ore;             // 나오는 자원 종류
        public float half;          // 행성 맵 반경
        public int deposits;        // 자원 매장지 수
        public int rocks;           // 바위 수
        public string mapFile;      // 지표 2D 이미지
        public string model;        // 우주에서 보이는 3D 행성
        public Vector3 spacePos;    // 우주 공간의 위치
        public Color tint;          // 배경색
        public string sky;          // 스카이박스 이미지 (파노라마)
        public string prop;         // 지형 소품 3D (랜드마크)
        public string hero;         // 행성 고유 대형 소품 3D (맵당 1개, 바깥쪽에 놓는다)
        public string[] decor;      // 콘셉트 장식 오브젝트 2종 (빽빽하게 흩뿌린다)
        public float[] decorSize;   // 장식 기본 크기 (m)
        public float objScale;      // 랜드마크·장식 크기 배율 (0이면 1). 바위에는 적용하지 않는다
        public float objCount;      // 랜드마크·장식 개수 배율 (0이면 1)
        public float objSizeMin, objSizeMax;   // 랜드마크·장식 하나하나의 무작위 크기 범위 (0이면 기본: 장식 0.7~1.4배, 랜드마크 1배)
        public float ObjScale => objScale > 0f ? objScale : 1f;
        public float ObjCount => objCount > 0f ? objCount : 1f;
    }

    public static readonly PlanetDef[] Planets =
    {
        // 맵 반경(half)은 작게 잡고, 그만큼 바위·장식을 빽빽하게 채운다
        new PlanetDef { name = "암석 행성", desc = "회색 암반과 크레이터", ore = 0, half = 110f, deposits = 320, rocks = 90,
                        decor = new[] { "Models/decor_rock_drill.glb", "Models/decor_rock_boulders.glb" }, decorSize = new[] { 6.5f, 6f },
                        mapFile = "Art/surface_rock_v5.png", model = "Models/planet_rock.glb",
                        sky = "Art/Sky/sky_rock.png", prop = "Models/prop_rock.glb", hero = "Models/prop_hero_rock.glb", spacePos = new Vector3(-110f, 30f, 70f), tint = new Color(0.08f, 0.07f, 0.06f) },
        // 얼음 행성: 얼음 오브젝트(얼음 탑 랜드마크·얼음 첨탑·간헐천)를 2.4배 크게, 개수는 70%로. 바위는 그대로
        new PlanetDef { name = "얼음 행성", desc = "푸른 얼음 평원", ore = 1, half = 120f, deposits = 400, rocks = 115, objScale = 1.6f, objCount = 0.7f, objSizeMin = 0.4f, objSizeMax = 1.3f,   // 크기 편차를 크게: 작은 것은 0.4배, 큰 것은 1.9배
                        decor = new[] { "Models/decor_ice_spires.glb", "Models/decor_ice_geyser.glb" }, decorSize = new[] { 8f, 5f },
                        mapFile = "Art/surface_ice_v5.png", model = "Models/planet_ice.glb",
                        sky = "Art/Sky/sky_ice.png", prop = "Models/prop_ice.glb", hero = "Models/prop_hero_ice.glb", spacePos = new Vector3(120f, -20f, 60f), tint = new Color(0.05f, 0.09f, 0.13f) },
        new PlanetDef { name = "크리스탈 행성", desc = "보라 결정이 솟은 지표", ore = 2, half = 130f, deposits = 450, rocks = 140,
                        decor = new[] { "Models/decor_crystal_cluster.glb", "Models/decor_crystal_plant.glb" }, decorSize = new[] { 7f, 5f },
                        mapFile = "Art/surface_crystal_v5.png", model = "Models/planet_crystal.glb",
                        sky = "Art/Sky/sky_crystal.png", prop = "Models/prop_crystal.glb", hero = "Models/prop_hero_crystal.glb", spacePos = new Vector3(30f, 40f, -130f), tint = new Color(0.07f, 0.03f, 0.10f) },
        new PlanetDef { name = "용암 행성", desc = "검은 현무암과 용암 균열", ore = 3, half = 140f, deposits = 650, rocks = 140,   // 용암 결정 (이 행성에서만 나온다). Lv7~8 업그레이드가 용암을 쓰므로 450 → 650, 맵도 조금 넓혔다
                        decor = new[] { "Models/decor_lava_vent.glb", "Models/decor_lava_obsidian.glb" }, decorSize = new[] { 6f, 6f },
                        mapFile = "Art/surface_lava_v5.png", model = "Models/planet_lava.glb",
                        spacePos = new Vector3(-150f, -40f, -60f), tint = new Color(0.10f, 0.03f, 0.02f),
                        sky = "Art/Sky/sky_lava.png", prop = "Models/prop_lava.glb", hero = "Models/prop_hero_lava.glb", },
    };

    // 4단계 진행. 단계를 끝내면 다음 행성이 열린다. 4단계는 기지 모듈을 모두 설치하면 클리어.
    public struct StageDef
    {
        public string title;
        public string goal;
        public int ore;            // 채굴 목표 자원 (-1이면 자원 목표 없음)
        public double oreAmount;   // 누적 채굴량 목표
        public int probeLevel;     // 탐사선 업그레이드 합계 목표
    }

    public static readonly StageDef[] Stages =
    {
        new StageDef { title = "1단계 첫 착륙",   goal = "기지를 세우고 청색 결정 {0}개 채굴",              ore = 0,  oreAmount = 200, probeLevel = 0 },
        // 강화 레벨 조건은 뺐다 (사용자: 귀환은 광물 채굴로만). 다음 행성은 기지/탐사선 강화로 연다
        new StageDef { title = "2단계 얼음 탐사", goal = "금빛 광석 {0}개 채굴",              ore = 1,  oreAmount = 1200, probeLevel = 0 },
        new StageDef { title = "3단계 결정 채집", goal = "보라 성운 결정 {0}개 채굴",               ore = 2,  oreAmount = 1600, probeLevel = 0 },   // 3000 → 1600: 보라 단계가 회차의 절반을 차지했다 (balance_sim forks)
        // 4단계에도 용암 결정 채굴을 넣는다: 용암을 직접 캘 목표가 없으면 시추 설비만 세우고 넘어가기 쉽다 (시추량은 단계 목표에 들어가지 않는다)
        // 지구 귀환 조건: 용암 결정 채굴 (+ 행성 4곳 기지). 강화 레벨 조건은 없다
        // 600 → 1500: 누적 채굴량이라 3단계에 강화 몫으로 캔 용암이 600을 먼저 채워 4단계 길이가 0이었다 (1·2회차 단계 끝 시각이 3단계와 같았다).
        //   지금 4단계만의 길이(balance_sim forks, 20조합): 1회차 2~7분, 2회차 중앙 2.4분, 3회차 중앙 1.4분.
        //   다만 용암 강화를 많이 사는 순서(2회차 '시추 먼저', 3회차 '정제 먼저')는 여전히 0분이다: 3단계 동안 캔 용암을 빼려면 GameState가 단계 시작 뒤 채굴량만 세야 한다
        new StageDef { title = "4단계 용암 채굴", goal = "용암 결정 {0}개 채굴, 행성 4곳에 탐사기지", ore = 3, oreAmount = 1500, probeLevel = 0 },
    };

    // 업그레이드 순서: 앞 6개(ProbeUpgradeCount)가 탐사선, 그 뒤는 기지 쪽. 세이브의 levels 배열 순서와 같으므로 중간에 끼워 넣지 않는다
    // Collect는 맨 끝에 추가했다 (기존 세이브의 레벨 배열 순서가 깨지지 않게)
    public enum Up { Engine, Scanner, DeepScanner, Signal, Mining, Cargo, Refine, Drill, BaseEvolve, LavaCore, Collect, Drone }
    public const int ProbeUpgradeCount = 6;

    // 기지·탐사선 외형 단계 0~9. 기지는 min(행성 번호 + 강화 레벨, 회차별 최대), 탐사선은 강화 레벨 그대로 (GameState.VisualTier / ProbeTier).
    // 외형 단계 0~9 (기지/탐사선 강화 Lv0~9). 4~9단계(파일 5~10)는 VARCO로 만든 모델이고, 없으면 가장 가까운 아래 단계 모델을 쓴다.
    public static readonly string[] BaseTiers = { "Models/base_station.glb", "Models/base_stage2.glb", "Models/base_stage3.glb", "Models/base_stage4.glb",
        "Models/base_stage5.glb", "Models/base_stage6.glb", "Models/base_stage7.glb", "Models/base_stage8.glb", "Models/base_stage9.glb", "Models/base_stage10.glb" };
    public static readonly string[] ProbeTiers = { "Models/probe_stage1.glb", "Models/probe_ship.glb", "Models/probe_stage3.glb", "Models/probe_stage4.glb",
        "Models/probe_stage5.glb", "Models/probe_stage6.glb", "Models/probe_stage7.glb", "Models/probe_stage8.glb", "Models/probe_stage9.glb", "Models/probe_stage10.glb" };

    // 회차별 기지/탐사선 강화 최대 레벨: 1회차 3, 2회차 6, 3회차부터 9 (강화 1번 = Lv 1. 강화 레벨과 기지는 회차가 바뀌어도 남는다)
    //   예전에는 회차마다 4번이었는데 외형은 3단계씩만 바뀌어 한 번은 모습이 그대로였다. 강화 1번 = 외형 1단계로 맞췄다
    public static readonly int[] EvolveCapByRun = { 3, 6, 9 };
    public const int EvolveMaxLevel = 9;          // 엔딩까지의 최대 (외형 마지막 단계, 도전 과제 '최종 강화')
    // 무한 모드(표를 넘은 회차)는 회차마다 3번씩 더 강화할 수 있다 (12, 15, …). 외형은 9단계에서 멈추고 갈림길 셋(나르는·캐는·버는 방식)이 다시 뜬다.
    //   예전에는 Lv9에서 멈춰 4회차부터 갈림길 셋이 열리지 않았다 (2026-12-15 디렉터 채점)
    public const int EvolveFreeStep = 3;
    public const int EvolveLevelLimit = 999;      // 강화 정의의 최대 레벨 (실제 최대는 EvolveCapAt)
    public static int EvolveCapAt(int run)
    {
        int n = EvolveCapByRun.Length;
        return run <= n ? EvolveCapByRun[Mathf.Max(0, run - 1)] : EvolveCapByRun[n - 1] + EvolveFreeStep * (run - n);
    }
    // 강화 레벨(0~9) → 외형 모델 단계(0~9)
    public static int EvolveTier(int lv) => Mathf.Clamp(lv, 0, BaseTiers.Length - 1);

    // 회차별 일반 강화 최대 레벨: 강화 광물이 용암에 닿는 레벨까지.
    //   1회차 Lv8 (Lv7~8 용암), 2회차 Lv16 (Lv15~16 용암), 3회차 Lv20 (Lv20 용암), 그 뒤(무한 모드)는 4레벨마다 용암이라 회차마다 +4
    //   용암 다음 레벨에서 끊는다 (다시 파랑 광석으로 싸지면 한 회차 안에서 끝없이 오른다)
    public static int RunLevelCap(int run) => run <= 1 ? 8 : run == 2 ? 16 : 20 + 4 * (run - 3);
    // 강화별 회차 최대: 엔진은 레벨당 효과를 절반으로 나눠 최대 레벨이 두 배(16)라 회차 최대도 두 배 (1회차 Lv16 = 예전 1회차 Lv8과 같은 최고 속도)
    public static int RunLevelCapFor(int kind, int run) => kind == (int)Up.Engine ? 2 * RunLevelCap(run) : RunLevelCap(run);
    // 엔진 이동 속도: EngineSpeedBase + EngineSpeedPerLevel × 레벨 (최대 Lv16 = 22m/s, 예전 6 + 2 × Lv8과 같은 최고 속도)
    public const float EngineSpeedBase = 6f, EngineSpeedPerLevel = 1f;

    // (예전) 기지/탐사선 강화 보상: 강화할 때마다 셋 중 하나를 고르던 영구 배율. 지금은 강화 갈림길로 바뀌어 새로 얻지 않는다.
    //   예전 세이브에 남은 고른 횟수(SaveData.rewards)는 배율로 계속 쓴다 (GameState.RewardBonus)
    public struct RewardDef
    {
        public string name;
        public string desc;
        public double perPick;
    }

    public static readonly RewardDef[] Rewards =
    {
        new RewardDef { name = "채굴 증폭",   desc = "매장지 채집량 +15%",      perPick = 0.15 },
        new RewardDef { name = "화물칸 확장", desc = "화물 용량 +25%",          perPick = 0.25 },
        new RewardDef { name = "정제 강화",   desc = "제출·드론 운반량 +15%",   perPick = 0.15 },
        new RewardDef { name = "시추 가속",   desc = "시추 설비 생산량 +30%",   perPick = 0.30 },
        new RewardDef { name = "추진 강화",   desc = "이동 속도 +10%",          perPick = 0 },   // 삭제됨 (번호를 지키려고 자리만 남긴다. 보상 후보에 나오지 않는다)
        new RewardDef { name = "채굴 속도",   desc = "채굴 시간 -10%",          perPick = 0.10 },
        // 삭제됨: +2는 귀환 때 받는 양에 비해 너무 작아 고를 이유가 없었다. 번호를 지키려고 자리만 남긴다 (보상 후보에 나오지 않는다)
        new RewardDef { name = "항성 데이터", desc = "항성 데이터 +2 (바로 지급)", perPick = 2 },
    };
    public const int RewardStarData = 6;       // 삭제한 바로 지급형 보상(항성 데이터) 번호
    public const int RewardMineSpeed = 5;      // '채굴 속도' 보상 번호 (GameState.MineTime)
    public const int RewardRemovedSpeed = 4;   // 삭제한 '추진 강화' 보상 번호

    // 채굴 도구: 채굴 팔 레벨에 따라 바뀐다 (minLevel 이상이면 그 도구). 모델은 StreamingAssets/Models
    public struct MiningToolDef { public int minLevel; public string name; public string model; public Vector3 fixRot; public bool drill; }   // fixRot: 모델 방향 보정. drill: 휘두르지 않고 앞으로 밀며 떤다
    public static readonly MiningToolDef[] MiningTools =
    {
        // 낡은 도구에서 시작해 마지막엔 드릴: 강화할수록 손에 든 것이 좋아지는 게 보이게
        // 곡괭이 넷은 2026-12-16 VARCO(나노바나나3 컨셉 → 3D)로 새로 만들었다. 파일 안에서 이미 자루 +Y·양날 X로 세워 두었으므로 fixRot가 필요 없다
        // 6레벨마다 다음 도구 (사용자 지정 2026-12-15). 채굴 팔 회차 최대(RunLevelCap 8·16·20·24)와 맞물려 1회차 Lv6, 2회차 Lv12, 3회차 Lv18, 4회차(무한 모드) Lv24에 하나씩
        new MiningToolDef { minLevel = 0,  name = "낡은 곡괭이",      model = "Models/pickaxe_old.glb" },
        new MiningToolDef { minLevel = 6,  name = "유압 곡괭이",      model = "Models/pickaxe_hydraulic.glb" },
        new MiningToolDef { minLevel = 12, name = "플라즈마 곡괭이",  model = "Models/pickaxe_plasma.glb" },
        new MiningToolDef { minLevel = 18, name = "항성핵 곡괭이",    model = "Models/pickaxe_starcore.glb" },
        // 채굴 드릴(Lv24)은 의도적으로 3회차 본편(최대 Lv20)에서는 닿지 않는다: 엔딩 뒤 무한 모드 첫 회차(4회차, 최대 Lv24)의 보상이다
        new MiningToolDef { minLevel = 24, name = "채굴 드릴",        model = "Models/mining_drill.glb", drill = true, fixRot = new Vector3(0, -98, 0) },   // 모델의 날 끝이 +X: -90으로 앞(+Z)을 보게 하고, 조준점 쪽으로 8도 더 돌린다
    };
    public static int MiningToolAt(int miningLevel)
    {
        int t = 0;
        for (int k = 0; k < MiningTools.Length; k++) if (miningLevel >= MiningTools[k].minLevel) t = k;
        return t;
    }

    public struct UpgradeDef
    {
        public string name;
        public string desc;
        public double baseCost;     // tierCost가 없을 때만 쓴다: baseCost × growth^레벨
        public double growth;
        public int maxLevel;
        public int ore;             // Lv1~8 구간의 시작 광물 (CostOreFor)
        public bool hasPrereq;
        public Up prereq;
        public int prereqLevel;
        public int minExpedition;   // 이 회차부터 열린다 (0 = 처음부터). 열리기 전에는 해금·목표(귀환 조건)에서 뺀다
        // 단계형 비용: 다음 레벨(현재 레벨 index)을 살 때의 광물과 개수. 길이 = maxLevel.
        // 레벨이 오를수록 광물 단계가 올라가고(파랑 → 금빛 → 보라 → 용암), 단계가 높을수록 개수는 줄어든다.
        public int[] tierOre;       // (쓰지 않음) 예전 레벨별 광물 표. 지금은 Balance.CostOreFor 규칙
        public double[] tierCost;
        // 인크리멘탈: 무한 업그레이드. maxLevel은 '목표 레벨'(귀환 조건)이 되고, 그 뒤로도 계속 올릴 수 있다.
        // 표를 넘은 레벨의 비용은 표의 마지막 광물로, 마지막 칸 × InfiniteCostGrowth^(넘은 레벨)
        public bool infinite;
        public double costGrowth;          // 무한 업그레이드: 레벨마다 비용 배율 (0이면 1.55)
        // 회차별 최대 레벨 (예: 채굴 팔 1회차 8 → 2회차 16). 있으면 이번 회차 최대가 곧 귀환 목표 레벨이 된다. 마지막 칸은 그 뒤 회차에도 쓴다
        public int[] capByRun;
        // 회차별 비용 배율 (회차 배율 ExpeditionCostMul에 더 곱한다). 마지막 칸은 그 뒤 회차에도 쓴다
        public double[] runCostMul;
    }

    // 회차 배율 (인크리멘탈): 1회차 K → 2회차 수백 K → 3회차 M → 4회차 B
    //   강화 레벨·화물은 이어지고, 항성 데이터가 모든 생산에 곱해지는 영구 배율이 되어 벽을 넘는다.
    //   Lv8부터 비용이 더 가파르게 오르고(HighLevelCostGrowth), 정제·시추 효과 성장은 줄여(RefineGrowthHigh, DrillGrowthHigh)
    //   한 번 제출로 강화를 몰아 사는 폭주를 막는다.
    //   목표 배율은 회차 길이를, 비용 배율은 회차마다 강화를 꾸준히 사는지를 정한다. 강화 갈림길(회차마다 기지/탐사선 강화 1~3번째에
    //   고르는 화물·드론·채굴량·광역 채굴·제출·시추 배율)이 들어간 수입 기준으로 맞춘다.
    //   영구 강화 보상(+15%·+25%… 곱으로 쌓이던 것)을 갈림길로 바꾸면서 2회차 이후 배율을 낮췄다 (140/1700/13600 → 60/450/3600).
    //   2026-12-15 다시 맞춤 (목표 60/450/3600 → 20/300/1000, 비용 30/300/2400 → 20/130/700, 시추량은 비용 배율을 따름).
    //   2026-12-15 둘째 맞춤 (목표 20/300 → 18/120): 비용 광물 순환(CostOreFor, Lv9부터 용암 배율 고정을 없앰), 시추 지역 한정,
    //   높은 레벨 가중 1.35 → 1.1, 채굴 팔 20·1.4, 정제 1레벨 90, 시추 기본 5와 함께 맞췄다.
    //   2026-12-15 셋째 맞춤 (목표 18/120/1000 → 14/200/800, 비용 20/130/700 → 30/160/450, 보라 단계 3000 → 1600, 용암 단계 600 → 1500,
    //   정제 1레벨 90 → 120, 광역 채굴 성장 1.3 → 1.6·회차 배율 ×6 → ×9, 기지/탐사선 강화 3회차부터 비용 ×2):
    //   - 2회차는 단계 목표보다 '살 강화를 다 사는 시간'이 길이를 정한다. 정제를 먼저 올린 플레이는 수입이 10배 넘게 많아 2회차가 8분이었다.
    //     목표를 낮추고 비용을 올리면 부자 플레이는 늘고(8 → 11분) 수입이 모자란 플레이는 거의 그대로다 (목표만 올리면 둘 다 늘었다)
    //   - 3회차 3.9~9.5분 · 시작 1분에 강화 20번 몰림: 목표 ×200, 광역 채굴(새로 열려 Lv0부터 20레벨을 한 회차에 사던 것)과 기지 강화 비용을 올렸다
    //   Tools/balance_sim.py forks (구매 순서 4가지 × 갈림길 5가지 × 이동 가정 6가지 평균, 숙련 플레이, 실제는 약 1.5배):
    //   20가지 모두 1회차 > 2회차 > 3회차, 1회차 19~26분, 2회차 11~19분, 3회차 7.5~14분(16가지가 10~14분, '정제 먼저'만 7.5~10분),
    //   합계 44~53분(중앙 49), 강화 사이 최장 공백 132초, 3회차 60초 안 최다 구매 14번(예전 20번)
    //   ('정제 먼저'의 3회차를 10분 위로 올리면 그 2회차(11분)보다 길어져 순서가 깨진다)
    //   2026-12-16 결정: 마지막(용암) 단계가 의미 있는 것을 우선한다. 용암 단계 배율(FinalStageGoalRunMul)로 '정제 먼저'의 3회차가 2회차보다 최대 2.5분 길어지는 것을 받아들인다 (balance_sim forks 기준: 1회차 > 2회차, 3회차 <= 2회차 + 2.5분)
    //   2026-12-16 따라잡기 가격(CatchUpCost): 구매 순서에 따라 2회차가 9~22분으로 벌어지고 일부는 1회차만큼 길던 문제.
    //   앞 회차에 안 산 레벨을 그 회차 값으로 사게 하고 2회차 목표를 14 → 17로 올렸다. forks 20/20 통과,
    //   1회차 21~28분, 2회차 7.6~14.9분, 3회차 6.0~10.3분, 합계 38.0~46.4분(중앙 43.7)
    public const bool CatchUpCost = true;
    public static readonly double[] ExpeditionGoalMul = { 1, 17, 200, 800 };       // 단계 목표 광물량 배율 (1~4회차)
    // 마지막(용암) 단계 목표에만 더 곱하는 회차별 배율 (1·2·3회차. 표를 넘은 회차는 1)
    //   2·3회차는 3단계 동안 강화 비용으로 캔 용암이 4단계 목표를 미리 채워 용암 단계가 1분도 안 걸렸다 (2회차 25%, 3회차 46%)
    public static readonly double[] FinalStageGoalRunMul = { 1, 2, 2 };
    // 강화 비용 배율 (1~4회차). 늦게 열리는 기술(광역 채굴)도 그 회차에 Lv0 값으로 바로 살 수 있다 (광역 채굴은 runCostMul로 더 비싸게)
    //   4회차 1000/700 → 800/450: 무한 모드 첫 회차('기지 강화 먼저')의 강화 사이 공백이 156초였다 → 4~12회차 최장 114초
    //   1회차 1 → 0.9 (2026-12-15 광물 단단함·엔진 Lv16 맞춤): 엔진 레벨당 속도가 절반이 되어 1회차가 2~4분 늘어난 만큼 1회차 강화 비용만 낮췄다
    public static readonly double[] ExpeditionCostMul = { 0.9, 30, 160, 450 };
    // 높은 레벨의 비용 곡선: HighLevelFrom 레벨부터는 레벨마다 (성장률 × HighLevelCostGrowth)로 오른다 (1회차는 최대 Lv8이라 그대로)
    public const int HighLevelFrom = 8;
    public const double HighLevelCostGrowth = 1.1;    // 1.35 → 1.1: 2·3회차에 레벨마다 비용이 ×2씩 뛰어 강화 사이 공백이 3~5분까지 났다
    // 이 레벨부터(3회차 최대 Lv20 위, 무한 모드 구간)는 가중을 빼고 원래 성장률만 쓴다. 무한 모드의 비용은 회차 배율(FreeRunCostGrowth)이 키운다
    public const int HighLevelUntil = 20;
    // 광물 변환 (강화 창 기지 쪽 아래 세 칸): 바로 아래 광물 ConvertRatio개 → 위 광물 1개. 남아도는 하위 광물의 쓸모.
    // 위 광물이 나는 행성이 열려 있어야 한다. ConvertRatio를 0으로 하면 변환 칸이 사라진다.
    // 1회차부터 연다: 2회차부터 열면 시뮬레이션에서 '채굴 팔 먼저' 순서의 2회차가 21분까지 늘었다 (1회차 끝 강화가 덜 갖춰져서).
    //   1회차 시간은 변환이 있어도 거의 같다 (14~21분)
    public const int ConvertRatio = 3;
    public const int ConvertFromRun = 1;
    // 이번 회차 목표 레벨을 넘은 무한 강화는 넘은 레벨마다 비용 ×3: 채집·정제·용암 코어가 서로를 키워 한 회차 안에서 끝없이 오르던 것을 막는다
    public const double OverGoalCostMul = 3.0;
    public const int GoalLevelsPerRun = 3;             // 회차마다 핵심 강화의 귀환 목표 레벨 +3 (강화가 이어지므로)
    // ---------- 행성별 환경 재해 (Hazard.cs). 순서는 광물 번호: 암석, 얼음, 크리스탈, 용암 ----------
    public static readonly string[] HazardNames = { "유성우", "눈보라", "방전 폭풍", "분출" };
    public static readonly string[] HazardTips =
    {
        "붉은 원을 피해 주황 빛 기둥(운석 매장지)을 캐세요",
        "푸른 빛 기둥(서리 매장지)을 캐세요",
        "푸른 원을 피해 보라 빛 기둥(충전 매장지)을 캐세요",
        "균열을 피해 붉은 빛 기둥(분출 매장지)을 캐세요",
    };
    // 재해 안내 (경고 띠 둘째 줄과 처음 만났을 때의 큰 안내): 무슨 일이 일어나는지
    public static readonly string[] HazardEffects =
    {
        "하늘에서 운석이 떨어집니다. 맞으면 화물 10%를 잃습니다",
        "앞이 하얗게 막히고 이동이 40% 느려집니다. 화물 피해는 없습니다",
        "스캔이 먹통이 되고 광물 빛 기둥이 꺼집니다. 푸른 원에 번개가 떨어지면 화물 5%를 잃습니다",
        "땅의 균열이 달아올랐다가 용암이 솟습니다. 휩쓸리면 화물 20%를 잃고 튕겨 나갑니다",
    };
    // 어떻게 하면 되는지 (정답 행동). 눈보라·방전 폭풍은 '버티기'가 아니라 그동안 할 일을 말한다
    public static readonly string[] HazardAvoid =
    {
        "붉은 원은 원 밖으로 피하세요 · 주황 빛 기둥은 운석 매장지(재해 중 채굴량 2배) · 기지와 탐사선 근처는 안전합니다",
        "안개를 뚫는 푸른 빛 기둥은 서리 매장지(재해 중 채굴량 2배) · 기지 근처에서는 느려지지 않습니다",
        "스캔 대신 보라 빛 기둥의 충전 매장지(재해 중 채굴량 2배)를 캐세요 · 푸른 원이 뜨면 밖으로 피하세요",
        "달아오른 원을 밟지 마세요 · 붉은 빛 기둥은 분출 매장지(재해 중 채굴량 2배) · 기지와 탐사선 근처는 안전합니다",
    };
    // 노바 경고 (해요체, 두 문장 이하, 쉼표로 두 문장을 잇지 않는다). 두 번째 문장은 재해 매장지 (Balance.Hazard.cs HazardBonus*)
    public static readonly string[] HazardWarnLines =
    {
        "유성우가 와요! 붉은 원은 피하고 주황 빛 기둥의 운석 매장지를 노려 봐요.",
        "눈보라가 와요. 걸음은 느려져도 푸른 빛 기둥의 서리 매장지는 두 배로 나와요.",
        "방전 폭풍이에요. 스캐너는 먹통이지만 보라 빛 기둥의 충전 매장지는 보여요.",
        "땅이 끓어요! 균열은 피하고 붉은 빛 기둥의 분출 매장지를 노려 봐요.",
    };
    public static readonly float[] HazardDuration = { 20f, 20f, 20f, 25f };   // 재해가 이어지는 시간 (초)
    public const float HazardMinGap = 60f, HazardMaxGap = 100f;   // 재해 사이 간격 (초). 더 길면 기다리는 시간이 지루하다
    public const float HazardWarnSeconds = 10f;                   // 시작 전 경고 시간
    public const float HazardSafeMargin = 6f;                     // 기지 상호작용 거리 + 이만큼까지 안전 구역
    public const float HazardHitCooldown = 1.5f;                  // 한 번 맞은 뒤 다시 맞지 않는 시간
    public const double MeteorCargoLoss = 0.10;                   // 유성에 맞으면 잃는 화물 비율
    public const float MeteorInterval = 1.2f, MeteorWarnSeconds = 2f, MeteorRadius = 3f;
    public const double EruptCargoLoss = 0.20;                    // 분출에 휩쓸리면 잃는 화물 비율
    public const float EruptInterval = 1.5f, EruptWarnSeconds = 2.5f, EruptRadius = 3.5f, EruptKnockback = 16f;
    public const float BlizzardSpeedMul = 0.6f;                   // 눈보라 속 이동 속도 배율 (안전 구역 밖)
    // 재해의 기회: 모든 재해에 재해 매장지(운석·서리·충전·분출) 2곳이 빛 기둥과 함께 나타난다. 캐면 채굴량 ×2 (이름·색은 Balance.Hazard.cs)
    public const int HazardBonusCount = 2;
    public const double HazardBonusYieldMul = 2.0;
    // 방전 폭풍의 가벼운 위험: 푸른 원이 뜬 뒤 번개가 떨어진다. 맞으면 화물 5%
    public const double BoltCargoLoss = 0.05;
    public const float BoltInterval = 2.4f, BoltWarnSeconds = 1.6f, BoltRadius = 2.5f;
    // 재해 매장지 공통: 재해가 시작될 때 탐사선에서 이 거리 안(기지 안전 구역 밖)의 광물을 고르고, 재해가 끝난 뒤 이만큼 더 보너스를 준다
    public const float HazardBonusMinDist = 10f, HazardBonusMaxDist = 35f, HazardBonusGrace = 5f;
    // 회차별 재해 변주·겹침 상수는 Balance.Hazard.cs (재해 담당 파일)
    // 재해 경고가 뜬 순간부터 끝날 때까지 드론이 뜨지 못한다 (Drone.cs). 경고를 보고 F 한 번으로 피해를 0으로 만들 수 없다
    // 채굴 타이밍 고리와 화물 무게(이동 감속)는 없다: 인크리멘탈에 맞지 않는 손 기술·벌칙이라
    public const float BlizzardFogDensity = 0.05f;                // 눈보라 안개 농도 (평소 0.006)

    public const double StarDataMul = 1.03;            // 항성 데이터 1개(누적)마다 채집·시추·화물 ×1.03 (1.1은 3회차에 ×88로 폭주했다)
    // 강화 필요 개수: 파랑 < 노랑 < 보라 < 빨강
    public static readonly double[] OreCostMul = { 1.0, 1.5, 2.0, 3.0 };
    // 1회차 전용: 금색 이상 광석으로 사는 강화 비용 배율 (1회차가 세 회차 가운데 가장 길게, 숙련 19~26분)
    public const double Run1GoldPlusCostMul = 1.8;
    public const double FixedCostGrowth = 1.3;     // 최대 레벨이 있는 강화(엔진·스캐너·심층 스캐너·광역 채굴·드론·기지 강화)의 레벨당 비용 배율
    public const int FixedGoalLevel = 8;           // 최대 레벨이 있는 강화(엔진·스캐너 등)의 귀환 목표 레벨 (최대는 20까지 올릴 수 있다)
    public const int MilestoneEvery = 10;              // 10레벨마다 효과 ×2 (시추는 보너스라 같은 ×2)

    // 인크리멘탈 성장률: 효과는 레벨마다 곱 (+10레벨마다 ×2), 비용은 효과보다 빠르게 곱으로 커진다
    public const double CargoGrowth = 1.5;                            // 화물칸: 30 × 1.5^Lv
    public const double CollectGrowth = 1.35;                         // 채집 증폭: 매장지 채집량 × 1.35^Lv
    // 정제 장치 × 1.45^Lv. 용암 코어는 없앴다 (사용자: 제출량을 늘리는 강화를 하나로). 빠진 몫만큼 정제 성장을 1.3 → 1.45로 올렸다
    public const double RefineGrowth = 1.45, LavaCoreGrowth = 1.2;
    // Lv8을 넘은 정제·시추는 레벨마다 이만큼만 오른다 (2·3회차 폭주 방지, 위 ExpeditionCostMul 설명)
    public const double RefineGrowthHigh = 1.15, DrillGrowthHigh = 1.2;
    // 없앤 강화: 세이브의 레벨 배열 순서를 지키려고 자리는 남기고 창·구매·효과에서 뺀다
    public static bool IsRemoved(int i) => i == (int)Up.LavaCore;
    public const double DrillBase = 5;      // 시추 1회 기본량. 3 → 5: 시추가 지금 행성 기지 하나만 쌓게 바뀌어(예전엔 기지 네 곳) 줄어든 몫을 일부 채웠다
    public const double DrillGrowth = 1.45;                           // 시추 설비(보너스): DrillBase(5) × 1.45^(Lv-1) × 회차 비용 배율 (Lv8 위로는 DrillGrowthHigh)
    // ---------- 강화 갈림길 (Forks.cs): 이번 회차의 기지/탐사선 강화를 1·2·3번째로 산 직후에만 뜬다 (1번째 나르는·스캔, 2번째 캐는·재해, 3번째 버는. GameState.ForkStep) ----------
    //   0 나르는 방식: 1 큰 화물칸(화물 한도 ×1.5) / 2 궤도 수송(행성을 떠날 때 자동 보관에도 정제 배율)
    //   1 캐는 방식:   1 깊은 채굴(광물 하나의 채굴량 ×1.3) / 2 빠른 채굴(채굴 시간 ×0.7)
    //   2 버는 방식:   1 현장 정제(기지에서 직접 제출 ×1.7) / 2 무인 기지(시추 설비·드론 운반 ×1.45)
    //   드론·광역 채굴은 강화 목록에 있으므로 갈림길에서 키우지 않는다
    public const int ForkCount = 5, ForkHaul = 0, ForkDig = 1, ForkEarn = 2, ForkHazard = 3, ForkScan = 4;
    // 버는 방식: 무인 기지가 시추와 드론 운반에 함께 붙어 늘 이겼다 (×1.8). 1.45로 낮추고 현장 정제를 1.7로 올려 두 선택의 회차 시간 차이를 5% 안으로
    public const double ForkCargoMul = 1.5, ForkDepositMul = 1.3, ForkSubmitMul = 1.7, ForkAutoMul = 1.45;
    public const float ForkFastMineMul = 0.7f;   // 갈림길 '빠른 채굴': 채굴 시간 ×0.7
    // 재해 대응 (강화 2번째 뒤에 고른다)
    //   가 '회피 반응': 낙하 경고 ×1.5 길게, 원 가장자리(반지름 2배 안)에서 피하면 화물 +5%, 눈보라 속 감속 절반
    //   나 '방호막': 맞아서 잃는 화물 절반, 안전 구역(기지·탐사선 주변) 2배
    public const float ForkDodgeWarnMul = 1.5f, ForkDodgeEdgeMul = 2f, ForkDodgeCooldown = 1.5f;
    public const double ForkDodgeGain = 0.05, ForkShieldLossMul = 0.5;
    public const float ForkShieldSafeMul = 2f;
    // 스캔 방식 (강화 1번째 뒤에 고른다)
    //   가 '집중 스캔': 스캔 대기시간 절반, 범위 ×0.8, 크리스탈 행성에서 광물이 2배 오래 보인다
    //   나 '넓은 스캔': 스캔 범위 ×1.5
    public const float ForkFocusCooldownMul = 0.5f, ForkFocusRadiusMul = 0.8f, ForkFocusCrystalMul = 2f, ForkWideRadiusMul = 1.5f;
    // 세 번째 카드 (2회차부터, 무한 모드 포함): 배율이 아니라 다니는 방식을 바꾼다 (Forks.cs)
    //   나르는 방식 3 '자동 전송': 화물칸이 가득 차면 실은 광물의 ForkAutoSendShare를 기지 창고로 보낸다. 정제 효과는 ForkAutoSendRefine만큼만 (GameState.AddCargo)
    //   캐는 방식 3 '재생 채굴': 캔 매장지가 ForkRegrowMul배 시간에 다시 자란다 (Prestige.ScheduleRegrow)
    //   스캔 방식 3 '메아리 스캔': 스캔이 끝나면 범위 밖에서 가장 가까운 매장지 ForkEchoCount곳을 더 드러낸다 (Forks.ForkScanEcho)
    public const int ForkThirdFromRun = 2, ForkEchoCount = 3;
    public const double ForkAutoSendShare = 0.5;
    // 자동 전송분이 받는 정제 효과의 몫 (정제 ×2.0이면 ×1.5). 예전에는 0이라 나르는 방식 셋 중 가장 약했다 (회차 최대 17% 느림).
    //   0.5로 다른 두 카드 평균의 5% 안 (balance_sim.py slots, 7차 5번)
    public const double ForkAutoSendRefine = 0.5;
    public const float ForkRegrowMul = 0.5f;
    //   버는 방식 3 '만선 정제': 화물이 ForkFullShare 이상 찬 채로 직접 제출하면 ×ForkFullSubmitMul, 덜 찼으면 정제만 (GameState.Submit)
    //   재해 대응 3 '폭풍 채굴': 재해가 이어지는 동안 매장지 채굴량 ×ForkStormYieldMul, 대신 재해로 잃는 화물 ×ForkStormLossMul
    //     (GameState.DepositAt·LoseCargo. 재해 중인지는 Hazard.cs가 GameState.HazardActive에 적는다)
    // ForkFullShare 0.9 → 0.75 (balance_sim slots): 90%면 강화를 살 만큼 실었어도 더 채우느라 늦어 '정제 먼저'에서 다른 두 장보다 13% 느렸고 강화 공백이 200초를 넘었다
    public const double ForkFullShare = 0.75, ForkFullSubmitMul = 2.0, ForkStormYieldMul = 1.6, ForkStormLossMul = 1.5;
    // 무한 모드: 갈림길마다 세 장 가운데 두 장만 나오고, 빠지는 카드가 회차마다 돈다 (같은 세트 반복 방지, GameState.ForkOffered)

    // 회차 보상 유물·도전 과제 보상 상수는 Balance.Meta.cs (메타 진행 담당 파일)

    // ---------- 오프라인 보상 (Idle.cs) ----------
    // 게임을 끈 동안에도 시추 설비가 돈 것으로 친다: 최대 2시간, 켜 있을 때 생산량의 절반
    // 지금은 끈다 (2026-12-15 결정: 길게 켜 두고 하는 게임이 아니다). 코드·세이브 필드(lastSeenUtc)는 남겨 두고 이 스위치로만 막는다
    // static readonly: 상수면 꺼진 쪽 코드가 '도달할 수 없는 코드'(CS0162) 경고가 된다. 값은 같다
    public static readonly bool OfflineRewardEnabled = false;
    public const double IdleCapSeconds = 7200, IdleMinSeconds = 60, IdleRate = 0.5;

    // ---------- 행성 규칙 (CrystalRule.cs) ----------
    // 크리스탈 행성(보라 광석)은 2회차부터 스캔한 광물이 15초만 보이고 다시 숨는다
    public const int CrystalOre = 2, CrystalHideFromRun = 2;
    public const float CrystalVisibleSeconds = 15f;

    public const int FinalExpedition = 3;            // 3회차 귀환 준비가 끝나면 미지의 행성으로 떠나 엔딩 (UnknownPlanet.cs)
    // 자유 탐사(엔딩 뒤 5회차부터): 표의 마지막 값에서 회차마다 이만큼씩 더 곱한다.
    //   단계 목표는 직접 캔 양만 센다. 채굴 팔은 회차마다 +4레벨(RunLevelCap)이라 목표 성장은 채굴량 성장(회차당 수 배)에 맞춘다.
    //   비용은 회차 배율이 키운다(Lv21부터는 높은 레벨 가중 HighLevelCostGrowth도 없다): 회차 배율까지 크게 키우면 강화를 못 산다.
    //   예전 11.5 / 11.5는 5회차부터 강화를 하나도 사지 못하고 7회차가 수 시간이 걸렸다.
    //   지금 값(balance_sim free, 구매 순서 4가지): 4~12회차 한 회차 4.7~9.2분, 회차마다 강화 18번 이상, 강화 사이 최장 공백 114초
    public const double FreeRunGoalGrowth = 5.2;
    public const double FreeRunGoalStep = 1.08;      // k번째 무한 회차 목표 성장 = 5.2 × 1.08^(k-1): 항성 데이터가 회차마다 더 쌓여 채굴량 성장도 빨라진다
    public const double FreeRunCostGrowth = 2.5;
    // 무한 모드 단계별 목표 배율 (1~4단계): 1단계가 0.1~0.3분 만에 끝나 회차 시작이 바로 2단계였다
    public static readonly double[] FreeRunStageMul = { 4, 1.3, 1, 1 };

    public const float DepositRegrowSeconds = 120f;  // 캔 매장지가 같은 자리에 다시 자라는 시간 (초)

    // ---------- 프레스티지: 귀환 = 다음 탐사 ----------
    // 지구로 귀환하면 항성 데이터를 받고, 광물·업그레이드·기지를 처음으로 되돌려 새 탐사를 시작한다.
    // 항성 데이터로 사는 영구 연구(Perks)는 초기화되지 않는다.
    public struct PerkDef
    {
        public string name;
        public string desc;     // {0}에 지금 효과를 넣는다
        public double baseCost;
        public double growth;
        public double perLevel; // 레벨당 효과 (+비율). flat이면 레벨마다 더하는 양
        public bool flat;       // true: 효과가 곱이 아니라 덧셈 (긴 정박: +1시간/Lv)
        public string unit;     // 표시 단위 (없으면 %)
        public int maxLevel;    // 0이면 끝없음
    }

    public static readonly PerkDef[] Perks =
    {
        new PerkDef { name = "채굴 효율",   desc = "매장지 채집량 +{0}%",       baseCost = 2, growth = 1.6, perLevel = 0.25 },
        new PerkDef { name = "정제 효율",   desc = "제출·드론 운반량 +{0}%",    baseCost = 2, growth = 1.6, perLevel = 0.25 },
        new PerkDef { name = "시추 효율",   desc = "시추 설비 생산량 +{0}%",    baseCost = 3, growth = 1.7, perLevel = 0.5 },
        new PerkDef { name = "확장 화물칸", desc = "화물 용량 +{0}%",           baseCost = 2, growth = 1.6, perLevel = 0.2 },
        // 생산 배율이 아니라 행성에 내린 뒤 첫 움직임을 바꾼다: 착륙하면 가까운 매장지 2곳/Lv이 바로 드러난다 (최대 Lv5 = 10곳, Prestige.UpdateLandingReveal)
        //   이 칸은 잠깐 '긴 정박'(오프라인 상한)이었다: 옛 세이브의 레벨은 그대로 정밀 착륙 레벨이 되고, 최대를 넘으면 Load가 잘라 낸다
        new PerkDef { name = "정밀 착륙",   desc = "행성에 내리면 가까운 매장지 {0}곳이 바로 드러남", baseCost = 3, growth = 1.8, perLevel = 2, flat = true, unit = "곳", maxLevel = 5 },
    };

    public static double PerkCost(int k, int level) => System.Math.Round(Perks[k].baseCost * System.Math.Pow(Perks[k].growth, level));
    public const int PerkLanding = 4;              // 연구 '정밀 착륙' 번호 (Prestige.UpdateLandingReveal)
    public static bool PerkMaxed(int k, int level) => Perks[k].maxLevel > 0 && level >= Perks[k].maxLevel;
    // 연구 효과 숫자 (설명의 {0}): 곱 연구는 (1 + 레벨당)^레벨 - 1 을 %로, 덧셈 연구는 레벨당 × 레벨
    public static string PerkValue(int k, int level) => Perks[k].flat
        ? (Perks[k].perLevel * level).ToString("0")
        : System.Math.Round((System.Math.Pow(1 + Perks[k].perLevel, level) - 1) * 100).ToString("0");
    public static string PerkUnit(int k) => string.IsNullOrEmpty(Perks[k].unit) ? "%" : Perks[k].unit;
    // "매장지 채집량 +25% → 56%" (최대면 "… (최대)")
    public static string PerkLine(int k, int level) => string.Format(Perks[k].desc, PerkValue(k, level))
        + (PerkMaxed(k, level) ? "  (최대)" : " → " + PerkValue(k, level + 1) + PerkUnit(k));


    // 귀환할 때 받는 항성 데이터: 이번 탐사에서 캔 광물 가치(상위 광물일수록 비싸다)의 로그
    public static double StarDataFor(double[] mined)
    {
        double v = 0;
        for (int k = 0; k < mined.Length; k++) v += mined[k] * (k + 1);
        // 로그 규모: 회차마다 채굴량이 ×10이 되어도 데이터는 +5 정도씩 (데이터 1개 = 채집·시추·화물 ×StarDataMul 이라 폭주하지 않게)
        return System.Math.Max(1, System.Math.Floor(5 * System.Math.Log10(1 + v)));
    }

    // 광물 번호 줄임: 파랑 B, 금빛 G, 보라 V, 용암 L
    const int B = 0, G = 1, V = 2, L = 3;

    // ---------- 강화 비용 광물 규칙 (한 곳: GameState.CostOre·CostAt과 강화 창 표시가 모두 이것을 따른다) ----------
    // lv = 지금 레벨 (다음 레벨 lv+1을 살 때의 광물). 2026-12-15 사용자 피드백: 2회차 첫 기지 강화가 보라 광물이라 진행 방향과 어긋났다.
    //  - 다음 기지/탐사선 강화: 단계 번호로 파랑 → 노랑 → 보라를 돈다. 1·4·7단계 파랑, 2·5·8단계 노랑, 3·6·9단계 보라 (무한 모드 10단계부터도 같은 순환).
    //    행성 해금(강화 Lv p = 행성 p)과 맞물려 1회차에도 못 가는 행성의 광물을 요구하지 않는다. 용암은 쓰지 않는다 (용암은 일반 강화 몫)
    //  - 나머지 강화: 회차 구간마다 파랑 → 노랑 → 보라 → 용암으로 오르는 계단.
    //    Lv1~8(1회차 구간): 강화의 시작 광물(def.ore)부터 용암까지 고르게 (파랑 시작이면 2레벨씩, 노랑 시작이면 3·3·2레벨).
    //    Lv9~16(2회차 구간): 2레벨마다 파랑 → 노랑 → 보라 → 용암. Lv17부터(3회차·무한 모드, 회차마다 +4레벨): 1레벨마다 같은 순서.
    //    그래서 회차가 바뀌면 일반 강화도 다시 파랑부터 시작한다.
    //  - 아직 못 가는 행성의 광물이면 GameState가 열린 가장 높은 광물로 낮추고 변환 비율만큼 더 받는다 (GameState.CostAt)
    public static int CostOreFor(int kind, int lv)
    {
        lv = Mathf.Max(0, lv);
        if (kind == (int)Up.BaseEvolve) return lv % 3;
        if (lv < 8)
        {
            var d = Upgrades[kind];
            int start = Mathf.Clamp(d.ore, 0, L), span = Mathf.Clamp(d.maxLevel, 1, 8);
            return Mathf.Min(L, start + lv * (L + 1 - start) / span);
        }
        if (lv < 16) return (lv - 8) / 2;
        return (lv - 16) % 4;
    }

    public static readonly UpgradeDef[] Upgrades =
    {
        // maxLevel의 뜻: 무한 강화(infinite)는 1회차 귀환 목표 레벨(그 뒤로도 계속 오른다), 나머지는 실제 최대 레벨 (귀환 목표는 FixedGoalLevel까지).
        // 비용 광물은 CostOreFor (Lv1~8 시작 광물 → 용암 계단, Lv9~16 2레벨마다, Lv17부터 1레벨마다 파랑 → 용암 순환. 기지/탐사선 강화는 파랑·노랑·보라 순환).
        // tierCost는 첫 칸만 쓰인다 (1레벨 기준 비용). 레벨별 비용 곡선은 GameState.CostAt
        // 엔진: 최대 Lv8(레벨당 +2m/s) → Lv16(레벨당 +1m/s), 최고 속도 22m/s 그대로 (사용자: 이동 속도 강화 효율이 너무 좋다).
        //   비용 성장 1.3 → 1.14(≈√1.3): 새 Lv2k의 비용이 예전 Lvk와 비슷해 같은 속도까지 드는 광물이 약 2배. 회차 최대는 RunLevelCapFor (1회차 16)
        new UpgradeDef { name = "엔진",        desc = "탐사선 이동 속도",           maxLevel = 16,  ore = B, hasPrereq = false,
                         tierCost = new double[] { 10 }, costGrowth = 1.14 },
        // 스캐너 최대 Lv16: 대기시간이 Lv16에서 최소(0.8초)에 닿아 Lv17~20은 비용만 들고 효과가 없었다 (GameState.ScanCooldown)
        new UpgradeDef { name = "스캐너",      desc = "스캔 재사용 대기시간 단축", maxLevel = 16,  ore = B, hasPrereq = false,
                         tierCost = new double[] { 15, 18, 10, 12, 6, 8, 6, 8 } },
        // 심층 스캐너·신호 수신기: 금빛에서 시작 → 보라 → 용암
        new UpgradeDef { name = "심층 스캐너", desc = "스캔 범위 대폭 증가",          maxLevel = 20,  ore = G, hasPrereq = true, prereq = Up.Scanner, prereqLevel = 4,
                         tierCost = new double[] { 60, 90, 120, 40, 55, 75, 30, 40 } },
        // 광역 채굴: 3회차에 처음 열린다. 회차 배율만 쓰면 Lv0 값이 수입에 비해 싸서 3회차 시작 0.2분에 6레벨을 몰아 샀다 → 비용 ×6
        new UpgradeDef { name = "광역 채굴", desc = "R: 일정 시간 범위 안 광물을 한꺼번에 채굴 (범위·지속 증가)", maxLevel = 20,  ore = G, hasPrereq = true, prereq = Up.Scanner, prereqLevel = 2, minExpedition = 3,
                         tierCost = new double[] { 60, 80, 110, 40, 56, 72, 30, 40 }, runCostMul = new double[] { 1, 1, 9 }, costGrowth = 1.6 },
                         // ×6·성장 1.3 → ×9·1.6: 레벨마다 싸게 오르는 20레벨이 한 번 제출에 3~5개씩 몰려 3회차 1분 안에 강화가 20번 몰렸다 (sim 60초 최다 20 → 14)
        // 채굴 팔: 무한 강화 (목표 Lv24 = 채굴 드릴). 회차별 최대는 1회차 Lv8, 2회차 Lv16, 3회차 Lv20, 4회차 Lv24, 그 뒤 +4.
        // 레벨에 따라 손에 든 도구가 바뀐다 (Balance.MiningTools)
        new UpgradeDef { name = "채굴 팔",     desc = "채굴량 증가 (레벨마다 기본 채굴량만큼 +) · 채굴 속도 증가 (Lv6·12·18·24에서 새 도구)", maxLevel = 24,  ore = B, hasPrereq = false,
                         tierCost = new double[] { 20 }, costGrowth = 1.4, infinite = true,
                         runCostMul = new double[] { 1, 1 } },   // 회차별 최대는 RunLevelCap (8 → 16 → 20 → 24 → +4). 목표 Lv24(드릴)를 넘어 무한 모드에서도 오른다.
                         // 25·1.5 → 20·1.4: 2회차 Lv13~16(용암 몫)에서 몇 분씩 막혀 '채굴 팔 먼저'의 2회차가 1회차보다 길었다 (balance_sim forks)
        // 화물칸: 1회차 목표 Lv12 (무한 강화). 용량은 CargoBase(30) × CargoGrowth(1.5)^Lv
        new UpgradeDef { name = "화물칸",      desc = "화물 용량 증가",  maxLevel = 12, ore = B, hasPrereq = false,
                         tierCost = new double[] { 30, 36, 18, 22, 10, 12, 10, 12, 14, 16, 18, 20 } , infinite = true, costGrowth = 1.5 },
        // 정제 장치: 1회차 목표 Lv8 (무한 강화). 금빛 → 보라 → 용암
        new UpgradeDef { name = "정제 장치",   desc = "[기지] 제출 시 자원 양 증가", maxLevel = 8, ore = G, hasPrereq = false,
                         tierCost = new double[] { 120 }, infinite = true },   // 60 → 90 → 120: '정제 먼저'가 1회차에 모든 강화를 Lv8까지 사고 2회차를 8분에 끝냈다 (balance_sim forks)
        new UpgradeDef { name = "시추 설비", desc = "[기지] 지금 행성에 기지가 있으면 그 행성 광석을 자동으로 창고에 쌓는다 (강화할수록 빠르고 많이, 최대 Lv20)", maxLevel = 20, ore = G, hasPrereq = false,
                         tierCost = new double[] { 80, 100, 45, 55, 25, 30, 35, 40 } , costGrowth = 1.45 },   // 자동화는 보너스: 무한 대신 최대 Lv20. 1.6일 때 Lv5~8이 1회차 귀환 비용의 1/3(용암 1.2만 개)을 차지했다
        // 회차마다 올릴 수 있는 레벨이 다르다 (EvolveCapAt: 3 → 6 → 9, 무한 모드는 회차마다 +3). 강화 1·2·3번째마다 갈림길을 고른다 (Forks.cs).
        new UpgradeDef { name = "다음 기지/탐사선 강화", desc = "[기지·탐사선] 외형 다음 단계 + 다음 행성 해금 + 갈림길 선택", maxLevel = EvolveLevelLimit, ore = B, hasPrereq = false,
                         tierCost = EvolveCosts, runCostMul = new double[] { 1, 1, 2 } },   // 3회차부터 ×2: 3회차 1.6분 안에 9단계·갈림길 세 장이 다 나왔다
        // 용암 코어: 1회차 목표 Lv8 (무한 강화). 용암 결정으로만 산다
        new UpgradeDef { name = "용암 코어",   desc = "[기지] 제출량 레벨마다 +20% (곱으로 쌓임)", maxLevel = 8, ore = L, hasPrereq = false,
                         tierCost = new double[] { 25, 30, 35, 40, 45, 50, 55, 60 } , infinite = true },
        new UpgradeDef { name = "채집 증폭",   desc = "[탐사선] 채집량 레벨마다 +25%", maxLevel = 8, ore = B, hasPrereq = false,
                         tierCost = new double[] { 40, 54, 30, 40, 15, 20, 12, 16 } , infinite = true },
        // 드론: 기지 밖에서 F를 누르면 화물 전부를 기지 창고로 보낸다. Lv1 재사용 30초 → Lv2 10초. 최대 Lv2.
        new UpgradeDef { name = "드론", desc = "[기지] 기지 밖에서 F: 드론이 화물 전부를 기지 창고로 운반 (재사용 대기 Lv1 30초 · Lv2 10초)", maxLevel = 2, ore = V, hasPrereq = false,
                         tierCost = new double[] { 80, 45 } },
    };

    // 화면 숫자는 모두 이 규칙 하나를 쓴다 (키트 HbUI.Num과 같은 함수): 정수로 반올림, 1,000 미만은 그대로(480),
    // 1,000 이상은 단위를 붙여 유효숫자 3자리(1.2K, 12.3K, 456K, 7.89M). 같은 화면에 "1,200"과 "2.43K"가 섞이지 않는다
    public static string Format(double v) => HbUiKit.HbUI.Num(v);

    // 배율·비율(×6.5, ×1.3): 소수 첫째 자리까지. Format은 정수로 반올림하므로 비율에 쓰면 ×6.5가 ×6이 된다
    public static string Ratio(double v)
    {
        if (System.Math.Abs(v) >= 1000) return Format(v);
        return System.Math.Round(v, 1, System.MidpointRounding.AwayFromZero).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
    }
}
