using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// v4: 미확인 행성 탐사 + 탐사기지 강화.
// 기지 근처에서 행성으로 출발(1/2/3), 행성에서 스캔(E)과 채굴(Space)로 화물을 싣고 귀환(R).
// 기지 근처에서 F로 화물을 제출하고, 제출한 자원으로 기지에서만 업그레이드한다.
public partial class GameManager : MonoBehaviour
{
    enum Mode { Base, Planet }

    class Deposit
    {
        public Transform t;
        public int ore;
        public Vector3 pos;
        public bool scanned;
        public int index;        // 행성 전체에서의 매장지 번호 (채굴 기록용)
        public Vector3 baseScale; // 원래 크기 (등장 애니메이션 기준)
        public float revealT = -1f; // 0~1: 솟아오르는 중, -1: 끝남
        public float progress;   // 채굴 진행도 (0~1)
        public Renderer[] renderers;
        public LineRenderer beam;   // 스캔으로 찾은 광물 위의 빛 기둥
        public LineRenderer core;   // 빛 기둥 안쪽의 밝은 심
        public bool glowWanted;     // 광물 빛을 켜고 싶은지 (실제 켜짐은 가까운 3개만: LimitOreLights)
        public Light glow;          // 스캔 후 광물이 내는 빛 (광물의 자식이라 채굴하면 같이 사라진다)
        public float shownAt = -1f;  // 스캔으로 드러난 시각 (크리스탈 행성 규칙: CrystalRule.cs)
        public float beamAge = 99f; // 0부터 커지며 솟아오르는 연출 (큰 값이면 이미 다 솟은 상태)
        public bool beamSettled;    // 다 솟은 뒤: 모양은 그대로 두고 폭 배율(widthMultiplier)만 숨 쉬듯 바꾼다
        public float beamFade = 1f; // 카메라와 가까울수록 0에 가까워진다: 바로 앞의 빛 기둥이 화면을 하얗게 덮지 않게 (UpdateBeams)
        public double remain;       // 화물칸이 차서 다 싣지 못하고 남긴 양 (0이면 온전한 광물). 다음에 캐면 이만큼만 나온다 (Harvest)
    }

    class Module
    {
        public Transform t;
        public Vector3 full;
        public Balance.Up up;
    }

    class Ping
    {
        public GameObject go;
        public Renderer rend;
        public MaterialPropertyBlock mpb;
        public Vector3 center;
        public float radius;
        public float age;
        public bool shrink;
        public float dur = PingDuration;   // 지속 시간 (채굴 타격 고리는 짧게)
    }
    const float MineReach = 2.4f;
    const float EyeHeight = 1.0f;   // 눈높이: 땅에서 약 1.5m (너무 낮으면 화면 절반이 바닥이다)
    const float LookSpeed = 120f;   // 방향키 시점 회전 속도 (도/초)
    // 마우스 감도(MouseSens)는 설정 창에서 바꾼다 (Settings.cs)
    const float PingDuration = 0.9f;
    // 기지 크기: 단계(외형)가 올라갈수록 커진다. 지름 7m → 9.5m → 12m → 14.7m.
    // 단계 모델은 불러올 때 이미 BaseSize[단계] 크기라서, 배율은 목표 지름 / 모델 크기로 맞춘다 (두 번 곱해져 거대해지지 않게).
    // 착륙 지점·세워 둔 탐사선·광물은 가장 큰 기지 바깥에 둔다.
    static readonly float[] BaseTierDiameter = { 7f, 9.5f, 12f, 14.7f, 14.7f, 14.7f, 14.7f, 14.7f, 14.7f, 14.7f };   // 4~9단계는 크기를 비슷하게
    static int ClampTier(int tier) => Mathf.Clamp(tier, 0, BaseTierDiameter.Length - 1);
    static float BaseTierScale(int tier) => BaseTierDiameter[ClampTier(tier)] / BaseSize[ClampTier(tier)];
    const float EvolveShowTime = 4.2f;   // 기지 강화 연출 길이 (옛 기지가 접히고, 비계 안에서 새 기지가 바닥부터 차오른다)
    bool evolveDonePop;                  // 이번 강화 연출의 완공 축포를 터뜨렸는지
    float evolveT = -1f;                 // 강화 연출 진행 시간 (-1이면 연출 없음)
    bool evolveSwapPending;              // 연출 중 기지 모델을 새 단계로 바꿀 차례인지
    const float BuildGrowTime = 3.0f;   // 기지를 처음 세울 때 커지며 나타나는 시간
    float buildGrowT = -1f;              // 건설 연출 진행 시간 (-1이면 연출 없음)
    static float BaseMaxR(int p) => BaseTierDiameter[BaseTierDiameter.Length - 1] * 0.5f;   // 가장 큰 기지의 반경
    float BaseReach => BaseMaxR(planetIndex) + 5f;    // 이 거리 안에서만 제출/출발/업그레이드
    // 기지 몸체 충돌 반경: 지금 보이는 단계 모델 크기 × 지금 배율 (커지면 같이 커진다)
    float BaseCollideR => BaseSize[ClampTier(state.VisualTier(planetIndex))] * 0.45f * baseScaleCur;
    float LandingX => BaseMaxR(planetIndex) + 2.5f;
    const float BaseHalf = 30f;     // 기지 주변 이동 범위

    static readonly string[] SectorNames = { "앞", "앞 오른쪽", "오른쪽", "뒤 오른쪽", "뒤", "뒤 왼쪽", "왼쪽", "앞 왼쪽" };
    static readonly Vector3 BaseOrigin = Vector3.zero;

    GameState state;
    Camera cam;
    Mode mode = Mode.Planet;
    int planetIndex = -1;
    float yaw = 180f;
    float pitch;
    float scanCooldownLeft;
    bool scanActive;              // 스캔 파동이 퍼지는 중
    float scanT;
    Vector3 scanOrigin;
    float scanRadiusMax;
    int scanFound;
    Color bgTint = new Color(0.03f, 0.05f, 0.10f);

    Transform probe;
    Vector3 probeVel;

    Transform baseRoot;
    float baseScaleCur = 1f;
    GameObject baseFallback;      // 절차적 기지 발판 (GLB 기지가 있으면 숨김)
    readonly List<Module> modules = new List<Module>();

    bool worldReady;
    GameObject[] planetTemplates = new GameObject[Balance.Planets.Length]; // 행성 3D 에셋 (땅으로도 쓴다)
    GameObject[] propTemplates = new GameObject[Balance.Planets.Length];    // 행성별 지형 소품 (랜드마크)
    GameObject[] rockTemplates = new GameObject[Balance.Planets.Length];    // 행성별 작은 바위 (흩뿌리는 용)
    GameObject[] heroTemplates = new GameObject[Balance.Planets.Length];    // 행성별 고유 대형 소품 (맵당 1개)
    static readonly float[] HeroAngle = { 150f, 215f, 280f, 330f };       // 행성별 배치 각도 (도). 착륙 지점(+x)과 기지에서 떨어진 쪽
    static readonly string[] RockModel =
    {
        "Models/rock_small_rock.glb", "Models/rock_small_ice.glb", "Models/rock_small_crystal.glb", "Models/rock_small_lava.glb",
    };
    GameObject[] probeTemplates = new GameObject[Balance.ProbeTiers.Length];   // 외형 단계별 탐사선 (0~9)
    GameObject[] baseTemplates = new GameObject[Balance.BaseTiers.Length];     // 외형 단계별 탐사기지 (0~9)
    GameObject baseInstance;      // 현재 행성의 탐사기지 GLB 인스턴스
    GameObject terrain;           // 현재 행성의 걸을 수 있는 땅 (메시)
    Material skyMat;              // 현재 행성의 파노라마 스카이박스
    Vector2 noiseOff;             // 행성마다 다른 지형 노이즈 위치
    float groundR = 100f;         // 땅의 곡률 반지름. 표면 높이는 SurfaceY로 계산한다.
    Sprite glowSprite;
    readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>();
    readonly Dictionary<int, GameObject> oreTemplates = new Dictionary<int, GameObject>();
    readonly GameObject[,] oreRunTemplates = new GameObject[4, 4];   // [광물, 회차-1] VARCO 회차별 광물 모델

    // 곡갱이 (1인칭 카메라에 붙는다)
    GameObject pickaxeInstance;   // 지금 손에 든 채굴 도구
    GameObject[] toolTemplates;
    int toolShown = -1;
    bool toolBought;   // 방금 채굴 팔을 샀다: 도구가 바뀌면 알린다 (세이브를 불러와 바뀐 것은 알리지 않는다)
    readonly Vector3 pickaxeBasePos = new Vector3(0.32f, -0.3f, 0.6f);
    readonly Vector3 drillBasePos = new Vector3(0.28f, -0.3f, 0.72f);   // 채굴 드릴: 화면 오른쪽 아래에서 앞을 향해 든다
    readonly Vector3 pickaxeBaseRot = new Vector3(20f, 80f, 10f);   // 180도 뒤집음 (Y 200 → 20) 후 Y축 시계방향 60도 (Y 20 → 80), 시계방향 30도 (Z -20 → 10)   // 사선으로 살짝 틀어 1인칭에서 내려찍어 보이게
    const float ParkedProbeYaw = 270f;   // 모든 행성에 세워 둔 탐사선의 방향 (용암 행성 기준으로 통일)
    float swingT;
    bool swingHit;

    Transform planetRoot;         // 행성 모드의 자원/바위 묶음 (귀환 시 파괴)
    readonly List<Deposit> deposits = new List<Deposit>();
    readonly List<Ping> pings = new List<Ping>();

    float feedbackTimer;
    float autoSaveTimer = 10f;
    int lastStage = -1;   // 단계 완료 알림용 (-1이면 아직 기록 전)

    Text warehouseText, cargoText, stageText, signalText, feedbackText, hintText;
    Image crosshair;                 // 화면 가운데 조준점 (코드로 그린 십자)
    float crossScale = 1f;
    bool crossTarget;                // 캘 수 있는 광물이 손 닿는 거리에 있다
    static readonly Color CrossNormal = new Color(1f, 1f, 1f, 0.92f);
    static readonly Color CrossTarget = new Color(1f, 0.84f, 0.4f, 1f);
    static readonly Color PillTint = new Color(0.55f, 0.7f, 0.8f, 0.92f);   // 알약 배경(버튼 틀)에 곱하는 색: 테두리는 은은한 청록, 속은 어두운 남색
    Sprite[] oreIcon;
    Text[] oreAmtText;
    Image[] oreIconImg;
    GameObject invRoot;
    Text[] oreWhText;
    float[] oreCellX;
    float oreStepW;
    Image hudBg, feedbackBg;
    Button[] upBtns;
    Text[] upLabels;
    Image[] upCostIcon;     // 업그레이드 칸 오른쪽의 필요 광물 아이콘 (창고 아이콘과 같은 그림)
    Text[] upCostText;      // 아이콘 옆 필요 수량
    GameObject upPanel, upBackdrop;
    int upSel;                           // 키보드로 고른 업그레이드 번호 (기지 근처에서 ↑↓, Enter로 강화)
    static readonly Color UpNormal = new Color(0.2f, 0.25f, 0.45f, 0.95f);
    static readonly Color UpSelected = new Color(0.9f, 0.65f, 0.2f, 0.98f);

    // 화면 흐름: 타이틀 → 플레이 ↔ 일시정지(Esc)
    bool inTitle = true;
    bool paused;
    GameObject hud, titlePanel, pausePanel, controlsPanel;
    CanvasGroup controlsGroup;
    Button startBtn;
    Text startLabel;
    Text loadLabel;
    Image loadFill;
    int loadDone;                                                                 // 읽은 에셋 수
    readonly int loadTotal = Balance.OreModel.Length * 5 + 1 + Balance.Planets.Length * 6 + BootTiers * 2; // 광물 + 곡갱이 + 행성별(기지·소품·고유 소품·탐사선·행성·바위·장식 2종)

    // 단계(행성)마다 탐사선과 기지가 점점 커진다
    static readonly float[] ProbeSize = { 3f, 4f, 5f, 6.5f, 6.5f, 6.5f, 6.5f, 6.5f, 6.5f, 6.5f };
    static readonly float[] BaseSize = { 7f, 9f, 11f, 13f, 13f, 13f, 13f, 13f, 13f, 13f };

    // 시작할 때 불러오는 기지·탐사선 외형 단계 수: 1회차가 쓰는 0~3단계.
    // 4~9단계는 2회차부터 쓰므로 그 세이브를 불러오거나 다음 회차로 떠날 때 불러온다 (EnsureTierModelsAsync).
    // 10단계를 모두 시작할 때 올리면 1회차 내내 쓰지 않는 모델(약 190MB)이 메모리를 차지한다.
    const int BootTiers = 4;
    readonly bool[] tierTried = new bool[Balance.BaseTiers.Length];   // 이미 불러 본 단계 (파일이 없어 null이어도 다시 읽지 않는다)
    bool tierLoading, tierAgain;

    // 지금 세이브의 회차가 쓰는 단계까지 모델을 불러온다. 다 불러오면 기지·탐사선을 새 모델로 바꾼다 (그 전에는 아래 단계 모델로 보인다)
    async Task EnsureTierModelsAsync()
    {
        if (tierLoading) { tierAgain = true; return; }
        tierLoading = true;
        try
        {
            bool added;
            do
            {
                tierAgain = false;
                added = false;
                for (int t = 0; t <= Balance.EvolveTier(state.EvolveCap); t++)   // 강화 Lv → 외형 단계 (Balance.EvolveTier)
                {
                    if (tierTried[t]) continue;
                    tierTried[t] = true;
                    baseTemplates[t] = await LoadGlbTemplate(Balance.BaseTiers[t], BaseSize[t]);
                    probeTemplates[t] = await LoadGlbTemplate(Balance.ProbeTiers[t], ProbeSize[t]);
                    added = true;
                }
                if (added && worldReady && mode == Mode.Planet && planetRoot != null && !traveling && !endingFlight) RefreshEvolveVisuals();
            } while (tierAgain);
        }
        catch (System.Exception e)
        {
            Debug.LogError("단계 모델 로딩 실패: " + e);
        }
        finally
        {
            tierLoading = false;
        }
    }

    // 단계 모델이 아직 없으면 가장 가까운 아래 단계 모델을 쓴다
    static GameObject TierTemplate(GameObject[] arr, int tier)
    {
        for (int t = Mathf.Min(tier, arr.Length - 1); t >= 0; t--) if (arr[t] != null) return arr[t];
        return null;
    }

    // 행성별 조명: 해 색·세기·각도, 하늘/수평/바닥 환경광 (행성마다 공기가 다르게 느껴지도록)
    static readonly Color[] SunColor = { new Color(1f, 0.96f, 0.9f), new Color(0.85f, 0.93f, 1f), new Color(0.95f, 0.85f, 1f), new Color(1f, 0.72f, 0.5f) };
    static readonly float[] SunIntensity = { 1.15f, 1.1f, 0.6f, 0.95f };   // 크리스탈 행성은 어둡게: 결정·광물의 빛과 번개가 돋보이게 (PlanetFx.cs)
    static readonly Vector3[] SunEuler = { new Vector3(38, -40, 0), new Vector3(30, -60, 0), new Vector3(45, 20, 0), new Vector3(26, -20, 0) };
    static readonly Color[] AmbSky = { new Color(0.44f, 0.44f, 0.48f), new Color(0.42f, 0.52f, 0.68f), new Color(0.28f, 0.2f, 0.38f), new Color(0.38f, 0.22f, 0.2f) };
    static readonly Color[] AmbEquator = { new Color(0.32f, 0.31f, 0.32f), new Color(0.32f, 0.4f, 0.5f), new Color(0.2f, 0.15f, 0.27f), new Color(0.34f, 0.18f, 0.12f) };
    static readonly Color[] AmbGround = { new Color(0.17f, 0.16f, 0.15f), new Color(0.18f, 0.22f, 0.28f), new Color(0.1f, 0.07f, 0.13f), new Color(0.36f, 0.13f, 0.05f) };
    // 광석 단단함: 채굴 시간 배율 (청색 1.0 → 금빛 1.6 → 보라 2.2 → 용암 2.8)
    static readonly float[] OreHardness = { 1.3f, 1.5f, 2.1f, 2.8f };   // 파랑 < 노랑 < 보라 < 빨강 (사용자: 더 단단하게)   // 단계가 뒤로 갈수록 단단하지만 2~4단계는 조금 빨라졌다
    static readonly Color[] OreGlow = { new Color(0.3f, 0.75f, 1f), new Color(1f, 0.78f, 0.3f), new Color(0.85f, 0.45f, 1f), new Color(1f, 0.62f, 0.3f) };   // 용암 광석: 녹슨 땅과 구분되게 밝게
    Light sun;
    float shakeT;
    float stepDist;
    Image mineRing;
    float mineRingFill;     // 표시용 진행도 (목표값으로 부드럽게 따라간다)
    float mineRingAlpha;    // 0 = 사라짐, 1 = 보임 (끝날 때 줄어들며 페이드)

    // 가운데가 빈 고리 스프라이트 (inner: 안쪽 반지름 비율)
    static Sprite MakeRingSprite(int size, float inner)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float c = (size - 1) * 0.5f;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                float a = Mathf.Clamp01((1f - d) * c * 0.8f) * Mathf.Clamp01((d - inner) * c * 0.8f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
    bool cargoFullWarned;
    ParticleSystem sparks;
    static Material lineMat;
    static Material LineMat => lineMat != null ? lineMat : (lineMat = new Material(Shader.Find("Sprites/Default")));
    // 파티클 이펙트 재질: Flow로 만든 빛 조각 이미지를 쓴다 (텍스처가 없으면 네모 조각으로 보인다)
    Material sparkMat;
    Material SparkMat()
    {
        if (sparkMat == null)
        {
            sparkMat = new Material(Shader.Find("Sprites/Default"));
            var sp = LoadSpriteCached("Art/VFX/fx_spark.png");
            if (sp != null) sparkMat.mainTexture = sp.texture;
        }
        return sparkMat;
    }
    readonly Dictionary<int, List<Material>> oreMats = new Dictionary<int, List<Material>>();
    GameObject[][] decorTemplates = new GameObject[Balance.Planets.Length][];
    // 조작 안내 (Esc 메뉴 하단). 왼쪽/오른쪽 두 열로 나눠 정렬한다.
    // 왼쪽 = 탐사(이동·채굴), 오른쪽 = 기지·메뉴. 두 열 모두 다섯 줄로 맞춘다 (더 길면 칸 밖으로 잘린다)
    static readonly string[] ControlsLeft =
    {
        "<color=#ffd76a><b>WASD</b></color>  이동",
        "<color=#ffd76a><b>마우스 · ←→</b></color>  시점",
        "<color=#ffd76a><b>Space</b></color>  점프    <color=#ffd76a><b>좌클릭</b></color>  채굴",
        "<color=#ffd76a><b>E</b></color>  스캔",
        "<color=#ffd76a><b>R</b></color>  광역 채굴 (버프)",
    };
    static readonly string[] ControlsRight =
    {
        "<color=#ffd76a><b>F</b></color>  기지에서 제출·강화 창 · 드론 (기지 밖)",
        "<color=#ffd76a><b>↑↓ · 휠</b></color>  강화 고르기   <color=#ffd76a><b>Enter · 클릭</b></color>  강화",
        "<color=#ffd76a><b>B</b></color>  기지 건설 (행성 중앙)    <color=#ffd76a><b>I</b></color>  인벤토리",
        "<color=#ffd76a><b>F</b></color>  탐사선 앞: 행성 이동 (1~5)    <color=#ffd76a><b>Esc</b></color>  메뉴",
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        new GameObject("GameManager").AddComponent<GameManager>();
    }

    void Awake()
    {
        Hb = this;   // 새 UI 다리(HomeboundUiBridge)가 읽는 게임 본체 (HbBridgeAccess.cs)
        state = new GameState();
        state.Load();

        SetupCamera();
        Sfx.Init(cam);
        Cursor.lockState = CursorLockMode.None;     // 타이틀 메뉴는 커서를 쓴다. 시작하면 FPS 시점으로 잠근다.
        Cursor.visible = true;
        SetupLight();
        LoadSettings();   // 음량·감도·그래픽 품질·화면 모드 (Settings.cs)
        glowSprite = MakeGlowSprite(128);

        // 별과 우주 행성은 우주 모드용이다. 지금은 행성마다 파노라마 하늘이 있어 만들지 않는다
        // (만들면 모든 행성 하늘에 같은 행성과 흐린 구체 별이 떠 보였다).
        BuildBase();
        BuildProbe();
        BuildMap();
        BuildUI();
        BuildMenus(uiCanvas.transform);   // 키트가 캔버스를 여러 개 만들므로 검색하지 않고 원본 캔버스를 직접 쓴다
        UiShotsBoot();   // 화면 검수용 캡처 (개발 빌드에서 -uishots 로 켰을 때만, UiShots.cs)
        HbAfterBuildUi();   // 새 UI: 대체되는 옛 HUD 조각을 끄고 다리를 만든다 (HbBridgeAccess.cs)

        _ = SafeLoadAssetsAsync();
    }

    async Task LoadAssetsAsync()
    {
        // 효과음 파일은 모델을 읽는 동안 함께 미리 읽는다 (SfxFile.cs): 처음 나는 순간 파일을 읽느라 멈칫하지 않게
        var sfxPreload = SfxFile.PreloadAllAsync();
        for (int ore = 0; ore < Balance.OreModel.Length; ore++)
        {
            var t = await LoadGlbTemplate(Balance.OreModel[ore], 1.8f);
            if (t != null)
            {
                oreTemplates[ore] = t;
                SetupOreGlow(ore, t);
            }
        }
        // 회차별 광물 (없으면 null → 기본 모델을 크기만 바꿔 쓴다)
        for (int run = 1; run <= 4; run++)
            for (int ore = 0; ore < Balance.OreModel.Length && ore < 4; ore++)
            {
                var t = await LoadGlbTemplate(Balance.OreRunModel(ore, run), Balance.OreSize(ore, run));
                if (t != null)
                {
                    oreRunTemplates[ore, run - 1] = t;
                    SetupOreGlow(ore, t);
                }
            }

        // 채굴 도구: 1인칭 카메라에 붙여 채굴할 때 휘두른다. 채굴 팔 레벨에 따라 곡괭이 → 유압 → 플라즈마 → 항성핵으로 바뀐다
        toolTemplates = new GameObject[Balance.MiningTools.Length];
        for (int k = 0; k < toolTemplates.Length; k++)
            toolTemplates[k] = await LoadGlbTemplate(Balance.MiningTools[k].model, 0.9f);
        if (toolTemplates[0] == null) toolTemplates[0] = await LoadGlbTemplate("Models/pickaxe.glb", 0.9f);   // 낡은 곡괭이 모델이 없으면 기본 곡괭이
        RefreshMiningTool(false);

        droneTemplate = await LoadGlbTemplate("Models/scout_drone.glb", 2.5f);   // 드론 (보라 광석 해금)

        // 기지·탐사선 외형 단계별 모델 (다음 기지/탐사선 강화 레벨로 고른다)
        for (int t = 0; t < BootTiers && t < Balance.BaseTiers.Length; t++)
        {
            tierTried[t] = true;
            baseTemplates[t] = await LoadGlbTemplate(Balance.BaseTiers[t], BaseSize[t]);
            probeTemplates[t] = await LoadGlbTemplate(Balance.ProbeTiers[t], ProbeSize[t]);
        }

        // 행성별 에셋: 지형 소품, 바위, 장식 (단계별 모델)
        for (int p = 0; p < Balance.Planets.Length; p++)
        {
            var def = Balance.Planets[p];
            propTemplates[p] = await LoadGlbTemplate(def.prop, 14f * def.ObjScale);
            rockTemplates[p] = await LoadGlbTemplate(RockModel[p], 2.5f);
            heroTemplates[p] = await LoadGlbTemplate(def.hero, 12f);
            decorTemplates[p] = new GameObject[2];
            for (int k = 0; k < 2; k++)
                decorTemplates[p][k] = def.decor != null && k < def.decor.Length ? await LoadGlbTemplate(def.decor[k], def.decorSize[k] * def.ObjScale) : null;
        }

        await LoadMapFillAssets();

        for (int p = 0; p < Balance.Planets.Length; p++)
        {
            planetTemplates[p] = await LoadGlbTemplate(Balance.Planets[p].model, 40f);
        }

        // 이펙트·아이콘 그림을 로딩 화면에서 미리 읽는다 (VfxTextures.cs). 모델과 동시에 읽어도
        // 로딩 시간이 줄지 않는다: 메인 스레드가 이미 모델 일로 차 있다
        await PreloadVfxTexturesAsync();
        try { await sfxPreload; }   // 대개 이미 끝나 있다. 실패해도 효과음은 처음 날 때 읽으므로 로딩은 계속한다
        catch (System.Exception e) { Debug.LogWarning("효과음 미리 읽기 실패: " + e.Message); }

        // 템플릿이 준비된 뒤 첫 행성에서 시작한다
        worldReady = true;
        StartTitleMusic();
        PreloadShardModels();   // VARCO 광물 파편 모델 (부서지는 연출)
        EnterPlanet(0);
    }

    // 로딩 중 예외가 나도 타이틀이 "불러오는 중..."에 영원히 멈추지 않게 로그를 남기고 진행한다
    async Task SafeLoadAssetsAsync()
    {
        try
        {
            await LoadAssetsAsync();
        }
        catch (System.Exception e)
        {
            Debug.LogError("에셋 로딩 실패: " + e);
            if (!worldReady)
            {
                worldReady = true;
                try { EnterPlanet(0); } catch (System.Exception e2) { Debug.LogError("첫 행성 생성 실패: " + e2); }
            }
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;

        HbSlotGuardTick();   // 칸 선택 창을 연 마우스 누름이 칸 버튼까지 누르지 않게 (SaveSlots.cs)
        bool settingsUp = UpdateSettingsPanel() || HbSettingsUp;   // 설정 창 (타이틀·일시정지에서 연다, Settings.cs). 새 UI에서는 키트 설정 화면 (HbMenus.cs)
        if (inTitle)
        {
            HbTitleSync();   // 새 UI: 키트 타이틀 메뉴를 띄우고, 칸 선택·설정 창이 열린 동안에는 내린다 (HbBridgeAccess.cs)
            if (settingsUp) UpdateLoadingAndTitleArt(); else UpdateTitle();
            return;
        }
        if (settingsUp) { HideNova(); return; }   // 일시정지 중 설정 창: Esc는 설정 창만 닫는다
        if (expeditionOpen)
        {
            UpdateNova(dt);
            // 기록 화면·회차 보상 카드가 떠 있는 동안에는 아래 연구·출발 창이 Enter를 받지 않게 막는다 (RunEnd.cs)
            if (expeditionPanel != null)
            {
                var g = expeditionPanel.GetComponent<CanvasGroup>();
                if (g == null) g = expeditionPanel.AddComponent<CanvasGroup>();
                g.interactable = !KitModalUp;
            }
            if (!KitModalUp) UpdateExpeditionPanel();
            return;
        }
        if (rewardOpen) { UpdateNova(dt); UpdateRewardPanel(); return; }   // 기지/탐사선 강화 보상 고르기 (Reward.cs)
        if (forkOpen || KitModalUp)   // 갈림길·오프라인 보상·회차 결과·도전 과제 화면: 키트 화면이 직접 입력을 받는다 (Forks.cs, Idle.cs, RunEnd.cs)
        {
            UpdateNova(dt);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return;
        }
        // 귀환 연출 중에는 traveling이 잠깐씩 꺼지는 구간(지구 모델 로딩, 마지막 회차 노바 대화)이 있어 endingFlight도 함께 본다
        // (안 그러면 그 사이에 Esc·숫자 키·이동·채굴이 먹혀 비행이 두 번 겹칠 수 있다)
        // 새 UI: 키트 일시정지·설정 화면이 떠 있으면 Esc는 그 화면이 받는다. 그 화면을 닫은 프레임에도 건너뛴다 (닫자마자 다시 열리지 않게)
        if (!traveling && !endingFlight && Input.GetKeyDown(KeyCode.Escape) && !HbEscTaken())
        {
            if (upPanelOpen) OpenUpgradePanel(false);   // 강화 창이 열려 있으면 Esc는 창만 닫는다
            else if (travelPanelOpen) travelPanelOpen = false;
            else TogglePause();
        }
        if (paused)
        {
            HbPauseSync();   // 새 UI: 칸 선택 창에서 '뒤로'로 돌아오면 키트 일시정지 화면을 다시 띄운다
            UpdateControls(dt);
            HideNova();
            return;
        }
        UpdateNova(dt);   // 노바 대화창은 비행·컷신 중에도 움직인다 (Story.cs)
        if (!worldReady) return;
        if (traveling || endingFlight)   // 비행·귀환 연출 중에는 조작하지 않는다 (카메라는 연출이 움직인다)
        {
            if (hazardPhase != HazardPhase.Idle) ResetHazard();   // 눈보라 안개 등이 비행 연출에 남지 않게
            HbOreMarksClear();   // 새 UI: 광물 표식이 이륙·비행 장면에 남지 않게 (HbOreMarks.cs)
            return;
        }
        CheckEnding();
        state.Data.runSeconds += dt;   // 이번 회차 플레이 시간 (일시정지·비행 연출은 빼고 잰다)
        TryOfferFork();                // 강화 갈림길 (Forks.cs)
        CheckStoryTriggers();
        UpdateTutorial();   // 초반 튜토리얼 카드 (Tutorial.cs)
        UpdateFuelGauge(dt);

        Look(dt);
        HandleTeleportInput();
        HandleEndingKey();
        HandleBaseInput();
        HandleUpgradeInput();
        MoveProbe(dt, Balance.Planets[planetIndex].half - 1f);
        UpdateScanner(dt);
        UpdateMining(dt);
        UpdateRegrow(dt);
        UpdateCrystalRule(dt);   // 2회차부터 크리스탈 행성 광물은 스캔 뒤 잠깐만 보인다 (CrystalRule.cs)
        UpdateHazard(dt);   // 행성별 환경 재해 (Hazard.cs)
        UpdatePickaxe(dt);
        UpdateBase(dt);
        UpdateOreGlow();
        LimitOreLights();

        UpdateCamera();
        HbOreMarksUpdate();   // 새 UI 설정 '광물 모양 표시': 드러난 광물 위의 종류별 표식 (HbOreMarks.cs)
        UpdateEnvDetail();   // 대기 파티클 상자가 플레이어를 따라간다 (EnvDetail.cs)
        UpdatePlanetFx();    // 오로라·번개·화산 분출 (PlanetFx.cs)
        UpdateUI();
        UpdateReturnMarker();
        UpdateDrone(Time.deltaTime);
        UpdateDrill(Time.deltaTime);
        UpdateBasePile();   // 기지 위에 쌓인 시추량 (Idle.cs)
        UpdateControls(dt);

        if (feedbackTimer > 0) feedbackTimer -= dt;
        autoSaveTimer -= dt;
        if (autoSaveTimer <= 0)
        {
            autoSaveTimer = 10f;
            state.Save();
        }
    }

    // 드론이 나르던 화물은 세이브에 없다: 끄기 전에 창고로 내린다 (안 그러면 비행 중에 끌 때 사라진다)
    void OnApplicationQuit() { CancelDrone(); state.Save(); GameState.FlushSaves(); }   // 저장은 백그라운드에서 쓰므로 끝날 때까지 기다린 뒤 종료한다

    // 자주 일어나는 일(채굴·시추)은 바로 디스크에 쓰지 않고 2초 안에 한 번으로 모아 저장한다.
    // 광물마다 세이브 파일(약 55KB)을 통째로 쓰면 광역 채굴로 한 프레임에 여러 개를 캘 때 디스크 쓰기가 몰린다.
    void SaveSoon()
    {
        if (autoSaveTimer > 2f) autoSaveTimer = 2f;
    }

    // ---------- 카메라 / 조명 / 우주 배경 ----------

    void SetupCamera()
    {
        cam = Camera.main;
        if (cam == null)
        {
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            cam = camGo.AddComponent<Camera>();
        }
        cam.orthographic = false;
        cam.fieldOfView = 70f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = bgTint;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 900f;
    }

    void SetupLight()
    {
        sun = FindAnyObjectByType<Light>();
        if (sun != null) return;
        var go = new GameObject("Sun");
        var light = go.AddComponent<Light>();
        sun = light;
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        // 그림자: 기지·탐사선·바위가 땅에 붙어 보이게 한다 (없으면 떠 있는 것처럼 보였다)
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.75f;
        light.shadowResolution = UnityEngine.Rendering.LightShadowResolution.High;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = 120f;
        QualitySettings.shadowCascades = 4;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;   // 모든 텍스처의 비스듬한 면 선명도 (기지 흐릿함)
        // 해를 조금 낮춰 그림자가 옆으로 길게 드리우게
        go.transform.rotation = Quaternion.Euler(38, -40, 0);
    }

    // 1인칭 시점: 우클릭 드래그 또는 방향키로 돌린다. 좌우는 360도, 상하는 ±80도.
    void Look(float dt)
    {
        if (HbLookTick(dt)) return;   // 새 UI: 기지를 지은 직후 1초쯤 카메라가 기지를 돌아본다. 그동안은 시점 입력을 받지 않는다 (HbStaging.cs)
        // FPS 방식: 버튼 없이 마우스를 움직이면 시점이 돈다. 일시정지 중에는 Update가 여기까지 오지 않는다.
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            float sens = HbLookSens;   // 예전 UI: MouseSens 그대로. 새 UI: 기본 감도 × 키트 설정의 배수 (HbMenus.cs)
            yaw += Input.GetAxis("Mouse X") * sens;
            pitch -= Input.GetAxis("Mouse Y") * sens;
        }
        if (Input.GetKey(KeyCode.LeftArrow)) yaw -= LookSpeed * dt;
        if (Input.GetKey(KeyCode.RightArrow)) yaw += LookSpeed * dt;
        // 기지 근처에서는 위/아래 방향키를 업그레이드 선택에 쓴다 (좌/우 방향키 시점은 그대로)
        // 강화 창을 U로 끈 상태라면 기지 근처에서도 위/아래 시점이 돈다 (예전에는 창이 꺼져 있어도 막혀 있었다)
        bool upUi = UpgradePanelVisible();
        if (!upUi && Input.GetKey(KeyCode.UpArrow)) pitch -= LookSpeed * dt;
        if (!upUi && Input.GetKey(KeyCode.DownArrow)) pitch += LookSpeed * dt;
        pitch = Mathf.Clamp(pitch, -80f, 80f);
        yaw = Mathf.Repeat(yaw, 360f);
    }

    void UpdateCamera()
    {
        cam.transform.position = probe.position + Vector3.up * EyeHeight;
        float shake = 0f;
        if (shakeT > 0f)
        {
            shakeT -= Time.deltaTime;
            shake = Mathf.Max(0f, shakeT) / 0.16f;   // 곡갱이 타격 순간 0.16초 동안 흔들린다 (진폭도 두 배)
            if (HbShakeOff) shake = 0f;   // 새 UI 설정의 '화면 흔들림'을 껐다
        }
        // 채굴 타격 반동: 맞은 순간 시선이 아래로 약 2도 튀고 시야가 살짝 좁아졌다가 0.15초쯤에 돌아온다
        camPunch = Mathf.MoveTowards(camPunch, 0f, Time.deltaTime * 6.5f);
        float punch = camPunch * camPunch;
        cam.fieldOfView = 70f - 2.2f * punch;
        cam.transform.rotation = Quaternion.Euler(pitch + 2.2f * punch + Random.Range(-1f, 1f) * 1.2f * shake, yaw + Random.Range(-1f, 1f) * 0.8f * shake, 0);
        cam.backgroundColor = Color.Lerp(cam.backgroundColor, bgTint, 0.05f);
    }

    // ---------- 기지 ----------

    void BuildBase()
    {
        baseRoot = new GameObject("Base").transform;
        baseRoot.position = BaseGroundPivot();

        baseFallback = MakePrim(PrimitiveType.Cube, baseRoot, Vector3.zero, new Vector3(2f, 0.6f, 2f), new Color(0.45f, 0.48f, 0.55f), Quaternion.identity);

        // 기지 업그레이드마다 모듈 하나. 레벨 1이 되면 자라난다.
        AddModule(Balance.Up.Refine, PrimitiveType.Cube, new Vector3(1.4f, 0.6f, 0.4f), new Vector3(0.8f, 0.8f, 0.8f), new Color(0.9f, 0.6f, 0.3f));
        AddModule(Balance.Up.Drill, PrimitiveType.Cylinder, new Vector3(-1.5f, 0.9f, 1.3f), new Vector3(0.25f, 0.6f, 0.25f), new Color(0.9f, 0.4f, 0.4f));
        // 탐사선 업그레이드도 기지에 시각적으로 표시
        AddModule(Balance.Up.Engine, PrimitiveType.Cylinder, new Vector3(0, 1.3f, 0), new Vector3(0.15f, 0.7f, 0.15f), new Color(0.4f, 0.9f, 1f));
        AddModule(Balance.Up.Scanner, PrimitiveType.Cylinder, new Vector3(-1.2f, 1.0f, -0.8f), new Vector3(0.9f, 0.1f, 0.9f), new Color(0.6f, 1f, 0.8f));
        AddModule(Balance.Up.DeepScanner, PrimitiveType.Sphere, new Vector3(0f, 1.9f, 0f), new Vector3(0.5f, 0.5f, 0.5f), new Color(0.5f, 0.8f, 1f));
        AddModule(Balance.Up.Signal, PrimitiveType.Cylinder, new Vector3(0.9f, 1.4f, 1.4f), new Vector3(0.12f, 0.5f, 0.12f), new Color(0.9f, 0.5f, 1f));
        AddModule(Balance.Up.Mining, PrimitiveType.Cube, new Vector3(-1.7f, 0.5f, 0.6f), new Vector3(0.9f, 0.9f, 0.9f), new Color(1f, 0.75f, 0.2f), Quaternion.Euler(45, 45, 0));
        AddModule(Balance.Up.Cargo, PrimitiveType.Cube, new Vector3(1.6f, 0.7f, -0.9f), new Vector3(0.6f, 0.35f, 0.6f), new Color(0.4f, 1f, 0.6f));
    }

    void AddModule(Balance.Up up, PrimitiveType type, Vector3 pos, Vector3 scale, Color color, Quaternion? rot = null)
    {
        var go = MakePrim(type, baseRoot, pos, scale, color, rot ?? Quaternion.identity);
        go.transform.localScale = Vector3.zero;
        modules.Add(new Module { t = go.transform, full = scale, up = up });
    }

    void UpdateBase(float dt)
    {
        float targetScale = BaseTierScale(state.VisualTier(planetIndex));
        if (evolveT >= 0f)
        {
            // 기지 강화 연출 (BaseConstruction.cs): 옛 기지가 투명해지며 사라짐 → 비계가 서고 새 기지가 투명에서 불투명으로 나타남 → 완공 축포
            // 페이드 셰이더가 없으면 옛 기지가 땅속으로 접히고 새 기지가 땅에서 솟아난다
            evolveT += dt;
            float t = evolveT / EvolveShowTime;
            if (t < 0.16f)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.16f);
                if (!baseFading) BaseFadeBegin();
                if (baseFading) { BaseFadeSet(1f - k); baseKY = 1f; }
                else baseKY = Mathf.Lerp(1f, 0.02f, k);
            }
            else
            {
                if (evolveSwapPending)
                {
                    evolveSwapPending = false;
                    RefreshEvolveVisuals();
                    targetScale = BaseTierScale(state.VisualTier(planetIndex));
                    baseScaleCur = targetScale;
                    baseRoot.localScale = Vector3.one * targetScale;   // 새 모델을 다 자란 크기로 두고 재질을 바꾼다 (투명 0에서 시작)
                    BaseFadeBegin();
                    ConstructBegin();
                    Sfx.Play("build");
                    SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 1.4f);
                    baseScaleCur = targetScale;   // 새 모델 크기로 재서 밀어낸다 (이 구간은 어차피 매 프레임 targetScale로 맞춘다)
                    PushProbeClearOfBase();       // 새 모델이 탐사선 코앞까지 커졌으면 벽에서 떨어진 자리로 물러난다
                    HbEvolveSwapped();   // 새 UI: 모델이 바뀌는 순간의 고리·축포·약한 흔들림, 새 항로 알림 (HbStaging.cs)
                    evolveDonePop = false;
                }
                float b = Mathf.Clamp01((t - 0.22f) / 0.62f);
                float sb = b * b * (3f - 2f * b);
                if (baseFading) { BaseFadeSet(sb); baseKY = 1f; }   // 크기는 그대로, 투명도만 0 → 1
                else baseKY = Mathf.Lerp(0.02f, 1f, sb);
                float cage = Mathf.Clamp01((t - 0.16f) / 0.06f) * (1f - Mathf.Clamp01((t - 0.86f) / 0.12f));
                float weld = (t > 0.22f && t < 0.86f) ? 1f : 0f;
                ConstructUpdate(Mathf.Lerp(0.02f, 1f, sb), cage, weld);   // 홀로그램 판·용접 높이는 아래에서 위로
                if (!evolveDonePop && t >= 0.86f)
                {
                    // 완공: 큰 축포 + 섬광 + 퍼지는 고리
                    evolveDonePop = true;
                    BaseFadeEnd();   // 다 나타났다: 섬광과 함께 원래 재질로 돌린다 (반투명 재질은 그림자를 받지 못해, 바꾸는 순간 자기 그림자가 돌아오는 것을 섬광으로 가린다)
                    EvolveBurst(170);
                    EvolveFlash();
                    SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 2.6f);
                    VfxPop(VfxPillarTex, BaseOrigin, new Vector2(4f, 9f), 1.4f, Color.white, false, 2f);
                }
            }
            if (t >= 1f) { evolveT = -1f; ConstructEnd(); }
            baseScaleCur = targetScale;
        }
        else if (buildGrowT >= 0f)
        {
            // 기지를 처음 세울 때도 같은 건설 연출: 비계 안에서 투명(0)에서 불투명(1)으로 나타난다 (페이드 셰이더가 없으면 바닥부터 차오른다)
            buildGrowT += dt;
            float t = Mathf.Clamp01(buildGrowT / BuildGrowTime);
            float b = Mathf.Clamp01((t - 0.08f) / 0.8f);
            float sb = b * b * (3f - 2f * b);
            if (!baseFading) BaseFadeBegin();   // TryBuildBase에서 시작한 페이드를 강화 연출이 끝내 버렸으면 다시 (셰이더가 없으면 바로 false)
            if (baseFading) { BaseFadeSet(sb); baseKY = 1f; }
            else baseKY = Mathf.Lerp(0.02f, 1f, sb);
            ConstructUpdate(Mathf.Lerp(0.02f, 1f, sb), Mathf.Clamp01(t / 0.08f) * (1f - Mathf.Clamp01((t - 0.88f) / 0.12f)), t > 0.08f && t < 0.88f ? 1f : 0f);
            baseScaleCur = targetScale;
            if (t >= 1f) { buildGrowT = -1f; ConstructEnd(); EvolveBurst(90); EvolveFlash(); }
        }
        else
        {
            baseScaleCur = Mathf.Lerp(baseScaleCur, targetScale, dt * 3f);
            baseKY = 1f;
        }
        baseRoot.localScale = new Vector3(baseScaleCur, baseScaleCur * baseKY, baseScaleCur);
        UpdateEvolveFlash(dt);

        // 기지가 커지면서 탐사선을 삼키지 않게: 충돌 반경 안에 있으면 바깥으로 밀어낸다
        if (probe != null && mode == Mode.Planet && state.IsBaseBuilt(planetIndex))
        {
            // 강화로 모델이 바뀌어 발자국 안에 서게 돼도 밀어낸다 (BaseFootprint.cs). 평소 걸음은 Blocked()가 막아 여기 걸리지 않는다
            Vector2 flat = new Vector2(probe.position.x - BaseOrigin.x, probe.position.z - BaseOrigin.z);
            float d = flat.magnitude;
            float minR = Mathf.Max(d, BaseCollideR + 0.6f);
            Vector2 dir = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector2.right;
            if (BaseFootBlocks(probe.position.x, probe.position.z)) minR = Mathf.Max(minR, BaseExitDist(dir, d) + 0.3f);
            if (minR > d + 0.001f)
            {
                Vector2 outP = dir * minR;
                probe.position = new Vector3(outP.x, Mathf.Max(probe.position.y, SurfaceY(outP.x, outP.y) + 0.5f), outP.y);
            }
        }

        foreach (var m in modules)
        {
            // 단계별 기지 모델이 있으면 절차적 모듈은 숨긴다
            m.t.gameObject.SetActive(baseInstance == null);
            bool on = state.Level(m.up) >= 1;
            Vector3 target = on ? m.full : Vector3.zero;
            m.t.localScale = Vector3.MoveTowards(m.t.localScale, target, dt * 3f);
        }
    }

    bool AtBase() => state.IsBaseBuilt(planetIndex) && Dist(probe.position, BaseOrigin) <= BaseReach;

    // F: 기지 근처에서 제출, B: 중앙(착륙 지점) 근처에서 탐사기지 건설
    void HandleBaseInput()
    {
        if (KeyDown(KeyInteract, KeyCode.F))   // 새 UI에서는 설정에서 바꾼 '상호작용' 키 (HbInput.cs)
        {
            // 탐사선 앞: 행성 목록 (기지를 조준하고 있으면 기지가 우선)
            if (AimingAtParked()) ToggleTravelPanel();   // 실제로 탐사선 면을 조준했을 때만 (기지보다 가까운 쪽이 이긴다)
            // 기지가 없으면 무엇을 해야 하는지 알려 준다 (B 키를 모르면 2단계에서 막혔다)
            else if (!state.IsBaseBuilt(planetIndex))
                ShowFeedback("이 행성엔 아직 기지가 없습니다. 착륙 지점에서 " + KeyWith(KeyBuild, "B", "로", "로") + " 탐사기지를 세우세요 (" + Balance.OreName[Balance.Planets[planetIndex].ore] + " " + Balance.BaseBuildCost + "개)");
            else if (!AtBase()) TrySendDrone();   // 기지 밖: 드론으로 화물을 창고에 보낸다 (드론이 없으면 안내만)
            else if (upPanelOpen) OpenUpgradePanel(false);   // 강화 창이 열려 있으면 F는 창을 닫는다
            else if (AimingAtBase()) { if (state.CargoTotal > 0) SubmitCargo(); OpenUpgradePanel(true); }   // 기지에 커서를 맞췄을 때만: 화물을 넣고 강화 창을 연다
            else ShowFeedback("탐사기지에 커서를 맞추고 " + KeyWith(KeyInteract, "F", "를", "를") + " 누르세요");
        }
        if (KeyDown(KeyBuild, KeyCode.B)) TryBuildBase();
    }

    void TryBuildBase()
    {
        if (state.IsBaseBuilt(planetIndex))
        {
            ShowFeedback("이 행성에는 이미 탐사기지가 있습니다");
            return;
        }
        if (Dist(probe.position, BaseOrigin) > BaseReach)
        {
            ShowFeedback("중앙(착륙 지점) 근처에서 기지를 세울 수 있습니다");
            return;
        }
        int ore = Balance.Planets[planetIndex].ore;
        if (!state.TryBuildBase(planetIndex))
        {
            ShowFeedback("기지 건설에는 화물에 " + Balance.OreName[ore] + " " + Balance.BaseBuildCost + "개가 필요합니다");
            Sfx.Play("fail");
            return;
        }
        Sfx.Play("build");
        if (state.BaseCount >= Balance.Planets.Length) HbUiKit.HbAchievements.Unlock(AchBases);
        RefreshBase();
        // 비계 안에서 투명(0)에서 불투명(1)으로 나타난다 (BaseConstruction.cs).
        // 페이드 셰이더를 못 쓰면 바닥부터 차오른다
        baseScaleCur = BaseTierScale(state.VisualTier(planetIndex));
        baseKY = 1f;
        baseRoot.localScale = Vector3.one * baseScaleCur;
        if (!BaseFadeBegin())
        {
            baseKY = 0.02f;
            baseRoot.localScale = new Vector3(baseScaleCur, baseScaleCur * baseKY, baseScaleCur);
        }
        ConstructBegin();
        buildGrowT = 0f;
        SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 1.6f);
        PushProbeClearOfBase();   // 기지가 세워질 자리나 바로 옆에 서 있었다면 벽에서 떨어진 자리(제출 거리 안)로 물러난다
        HbBaseBuilt();   // 새 UI: 카메라가 기지 쪽을 잠깐 돌아본다 (등 뒤에서 지어져 보이지 않던 문제, HbStaging.cs)
        state.Save();
        ShowFeedback(UseNewUi ? "기지 건설 완료!  기지에서 " + KeyWith(KeyInteract, "F", "로", "로") + " 제출·강화 · 강화는 ↑↓로 고르고 Enter"
                              : "기지 건설 완료!  기지에서 F로 제출·강화 · 강화는 Enter 또는 클릭");
    }

    // 기지를 세우거나 강화로 모델이 바뀐 순간에 부른다. 탐사선이 기지 발자국 안이거나 너무 가까우면 바깥으로 밀어낸다:
    // 발자국 바깥 + 2m, 다가가는 거리(BaseApproachR: 발자국 가장 바깥 + 여유), 가장 큰 기지 반경 + 2.5m 가운데 먼 쪽.
    // 곧바로 제출·강화할 수 있게 제출 거리(BaseReach) 안에 둔다.
    // 발자국 안에 있을 때만 밀면, 큰 기지(3단계부터)를 9m쯤에서 지을 때 벽에서 1m 남짓 떨어진 채로 남아
    // 완공 순간 화면이 기둥·통로로 꽉 찬다. 그래서 정문에서 몇 m 떨어진 자리에 세운다.
    // 큰 기지는 그래도 화면을 많이 채운다: 다 보이려면 15m 넘게 떨어져야 하는데, 그러면 제출 거리 밖이라 F를 누르기 전에 다시 걸어와야 한다
    void PushProbeClearOfBase()
    {
        if (probe == null || !state.IsBaseBuilt(planetIndex)) return;
        Vector2 flat = new Vector2(probe.position.x - BaseOrigin.x, probe.position.z - BaseOrigin.z);
        Vector2 dir = flat.sqrMagnitude > 0.01f ? flat.normalized : Vector2.right;
        float r = flat.magnitude;
        float exit = BaseExitDist(dir, r);
        float want = Mathf.Max(BaseApproachR, BaseMaxR(planetIndex) + 2.5f);
        if (r >= want - 0.01f && exit <= r + 0.01f) return;   // 이미 충분히 떨어져 있다
        float d = Mathf.Min(Mathf.Max(exit + 2f, want), BaseReach - 0.3f);
        d = BaseExitDist(dir, d);   // 그 자리에 기지 날개가 또 있으면 더 바깥으로
        Vector2 outP = new Vector2(BaseOrigin.x, BaseOrigin.z) + dir * d;
        probe.position = new Vector3(outP.x, SurfaceY(outP.x, outP.y) + 0.5f, outP.y);
    }

    // 1/2/3: 열린 행성으로 어디서든 텔레포트 (기지 또는 다른 행성)
    void HandleTeleportInput()
    {
        if (!travelPanelOpen) return;   // 행성 이동은 탐사선 앞에서 F로 연 목록에서만 (TravelPanel.cs)
        for (int p = 0; p < Balance.Planets.Length; p++)
        {
            if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + p)) || Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + p))) TeleportTo(p);
        }
    }

    void SubmitCargo()
    {
        if (state.CargoTotal <= 0)
        {
            ShowFeedback("제출할 화물이 없습니다");
            Sfx.Play("fail");
            return;
        }
        Sfx.Play("submit");
        EvolveBurst(10);   // 제출하면 기지 위에서 짧게 반짝인다
        SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 0.8f);
        VfxPop(VfxOrbTex, BaseOrigin + Vector3.up * 1.2f, new Vector2(2.2f, 2.2f), 0.9f, Color.white, false, 2.5f);   // 제출: 에너지 구체가 떠오른다
        HbSubmitBegin();   // 새 UI: 광물별 제출량을 알 수 있게 창고 값을 적어 둔다 (Submit은 합계만 돌려준다)
        double got = state.Submit();
        state.Save();
        HbSubmitEnd(true);   // 새 UI: 창고에 들어간 광물이 보유량 숫자로 날아간다 (수치를 올린 뒤, HbStaging.cs)
        ShowFeedback("기지 제출 +" + Balance.Format(got) + " (창고에 보관)");
    }

    void TeleportTo(int p)
    {
        if (mode == Mode.Planet && planetIndex == p) return;
        if (!state.IsPlanetUnlocked(p))
        {
            ShowFeedback("다음 행성은 '다음 기지/탐사선 강화' Lv " + p + " 이상이면 열립니다 (기지에서 강화)");
            Sfx.Play("fail");
            return;
        }
        if (!traveling) StartCoroutine(TravelTo(p));   // 우주선 비행 연출 뒤 착륙
    }

    // ---------- 모드 전환 ----------

    void EnterPlanet(int p)
    {
        var def = Balance.Planets[p];
        GameLog.Write("행성 진입: " + def.name + " (세이브 칸 " + GameState.Slot + ")");
        mode = Mode.Planet;
        planetIndex = p;
        HbLookCancel();   // 새 UI: 기지 돌아보기 도중 행성이 바뀌면 그만둔다 (이동·불러오기·새 게임)
        ClearPlanet();
        if (endingFlight) Sfx.StopAmbience(); else Sfx.PlayAmbience(p);   // 귀환 비행 중에는 행성 소리를 깔지 않는다

        // 땅을 먼저 만든다: 바위·지형 소품·매장지 높이가 이 땅을 기준으로 정해진다
        ApplyPlanetGround(p);

        planetRoot = new GameObject("Planet_" + p).transform;
        // 행성 맵은 시드로 고정: 매번 같은 자리에 바위와 매장지가 있다
        var rng = new System.Random(7000 + p * 7919);
        var rockPos = new List<Vector3>();
        obstacles.Clear();
        SpawnPlanetRocks(def, p, rng, rockPos);
        SpawnLandmarks(def, p, rng, rockPos);
        SpawnDecor(def, p, rng, rockPos);
        SpawnHeroProp(def, p, rockPos);
        SpawnMapFill(def, p);   // 지평선 실루엣 + 탐험 랜드마크 (MapFill.cs)
        // 이 행성의 탐사선(단계별)을 착륙 지점 앞에 세운다 (광물보다 먼저: 광물이 탐사선 자리를 피한다)
        SpawnParkedProbe(p);
        SpawnPlanetDeposits(def, p, rng, rockPos);
        // 이 행성의 탐사기지: 세운 적이 있으면 단계별 모델로 보인다
        RefreshBase();
        bgTint = def.tint;

        probe.position = new Vector3(LandingX, SurfaceY(LandingX, 0f) + 0.5f, 0f);   // 다 큰 기지 바깥에 착륙
        probeVel = Vector3.zero;
        scanCooldownLeft = 0f;
        scanActive = false;   // 이전 행성의 스캔 파동이 새 행성에 이어지지 않게
        ResetAreaBuff();
        ShowFeedback("착륙: " + def.name + " - " + def.desc);
        SpawnEnvDetail(def, p);   // 잔돌 + 대기 파티클 (EnvDetail.cs): 광물·기지·탐사선 자리와 착륙 위치가 정해진 뒤
        // 조준용 메시 충돌체(기지·세워 둔 탐사선, 2~3만 면)를 여기서 굽는다: 착륙 뒤 첫 프레임(조준 판정)에서 구우면 30ms 넘게 멈춘다.
        // 이동 비행·새 게임은 이 함수가 검은 화면 뒤에서 불린다
        EnsureAimColliders(baseRoot);
        if (parkedProbe != null) EnsureAimColliders(parkedProbe.transform);
    }

    void ClearPlanet()
    {
        foreach (var p in pings) RetirePing(p);   // 고리는 지우지 않고 풀에 되돌린다
        pings.Clear();
        ResetHazard();   // 진행 중이던 재해를 끝낸다 (새 행성의 안개를 깔기 전에 되돌려야 한다)

        if (planetRoot != null) Destroy(planetRoot.gameObject);
        planetRoot = null;
        deposits.Clear();
        HbOreMarksClear();   // 새 UI: 이전 행성의 광물 표식을 지운다 (HbOreMarks.cs)
        FreeScatterMeshes();   // 합친 잔돌 메시는 오브젝트와 함께 지워지지 않으므로 따로 해제한다 (EnvDetail.cs)
        ambientRoot = null;
        ambientFx.Clear();
    }

    // 행성 땅: 걸을 수 있는 원형 지형 메시 + 행성별 파노라마 스카이박스.
    // 높이는 SurfaceY(곡면 + 완만한 기복)로 정해서 캐릭터 높이와 항상 맞는다.
    void ApplyPlanetGround(int p)
    {
        var def = Balance.Planets[p];
        groundR = def.half * 3.5f;               // 곡률 반지름: 가장자리가 완만하게 휜다
        noiseOff = new Vector2(p * 37.1f + 11f, p * 19.3f + 5f);

        // 이전 행성의 지형 메시·재질을 함께 해제한다 (GameObject만 지우면 메모리가 계속 샌다)
        if (terrain != null)
        {
            var oldMf = terrain.GetComponent<MeshFilter>();
            var oldMr = terrain.GetComponent<MeshRenderer>();
            if (oldMf != null && oldMf.sharedMesh != null) Destroy(oldMf.sharedMesh);
            if (oldMr != null && oldMr.sharedMaterial != null) Destroy(oldMr.sharedMaterial);
            Destroy(terrain);
        }
        terrain = BuildTerrain(def);
        ApplySky(def);
        ApplyAtmosphere(def);
    }

    // 대기감: 먼 땅이 행성색 안개에 옅게 묻혀 깊이감이 생긴다
    void ApplyAtmosphere(Balance.PlanetDef def)
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        // 안개색을 하늘의 지평선 색에 맞춘다: 먼 땅이 하늘 색으로 녹아들어 땅과 하늘의 경계가 자연스러워진다
        RenderSettings.fogColor = def.sky != null && skyHorizon.TryGetValue(def.sky, out var horizon)
            ? horizon
            : Color.Lerp(def.tint, new Color(0.45f, 0.55f, 0.75f), 0.35f);
        // 땅 가장자리를 안개가 덮어 스카이박스와의 경계가 덜 보이게. 얼음 행성(광석 1)은 흰 땅이 뿌옇게 묻혀서 안개를 약하게 한다
        RenderSettings.fogDensity = def.ore == 1 ? 0.006f : 0.009f;

        int p = System.Array.IndexOf(Balance.Planets, def);
        if (p < 0) p = planetIndex;
        p = Mathf.Clamp(p, 0, SunColor.Length - 1);
        if (sun == null) sun = FindAnyObjectByType<Light>();
        if (sun != null)
        {
            sun.color = SunColor[p];
            sun.intensity = SunIntensity[p];
            sun.transform.rotation = Quaternion.Euler(SunEuler[p]);
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = AmbSky[p];
        RenderSettings.ambientEquatorColor = AmbEquator[p];
        RenderSettings.ambientGroundColor = AmbGround[p];
    }

    GameObject BuildTerrain(Balance.PlanetDef def)
    {
        // 땅을 맵 밖 120m까지 넓히고 가장자리를 언덕처럼 들어 올려, 지평선에서 땅이 뚝 끊기지 않게 한다
        float maxR = def.half + 120f;
        float rimStart = def.half + 15f;
        const int rings = 64;
        const int segs = 128;
        int n = 1 + rings * segs;
        var verts = new Vector3[n];
        var uvs = new Vector2[n];
        verts[0] = new Vector3(0f, SurfaceY(0f, 0f), 0f);
        uvs[0] = Vector2.zero;   // 중심 (0,0)의 UV도 x/24, z/24 규칙을 따른다 (0.5였을 때 기지 주변에 소용돌이 무늬가 생겼다)
        for (int i = 1; i <= rings; i++)
        {
            float r = maxR * i / rings;
            for (int j = 0; j < segs; j++)
            {
                float a = j * Mathf.PI * 2f / segs;
                float x = Mathf.Cos(a) * r;
                float z = Mathf.Sin(a) * r;
                int idx = 1 + (i - 1) * segs + j;
                float rim = r > rimStart ? Mathf.SmoothStep(0f, 1f, (r - rimStart) / (maxR - rimStart)) : 0f;
                float bump = 0.6f + 0.4f * Mathf.Sin(a * 5f + r * 0.03f) * Mathf.Sin(a * 3f + 1.7f);
                verts[idx] = new Vector3(x, SurfaceY(x, z) + rim * 34f * bump, z);
                // 지표 텍스처를 24m마다 반복해 붙인다. 가까운 곳의 잔무늬는 디테일 텍스처가 채운다.
                uvs[idx] = new Vector2(x / 24f, z / 24f);
            }
        }

        // 위를 향하는 면만 넣는다 (Unity는 시계 방향 면이 앞면). 뒤집힌 면을 함께 넣으면 음영이 깨진다.
        var tris = new List<int>();
        for (int j = 0; j < segs; j++)
        {
            int a = 1 + j, b = 1 + (j + 1) % segs;
            tris.Add(0); tris.Add(b); tris.Add(a);
        }
        for (int i = 1; i < rings; i++)
        {
            for (int j = 0; j < segs; j++)
            {
                int a = 1 + (i - 1) * segs + j;
                int b = 1 + (i - 1) * segs + (j + 1) % segs;
                int c = 1 + i * segs + j;
                int d = 1 + i * segs + (j + 1) % segs;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
        }

        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris.ToArray();
        // 넓은 얼룩 (EnvDetail.cs): 정점 색으로 수십 m 크기의 밝고 어두운 땅을 섞는다 (지면 셰이더가 곱한다)
        int pIdx = System.Array.IndexOf(Balance.Planets, def);
        if (pIdx < 0) pIdx = planetIndex;
        var cols = new Color[n];
        for (int i = 0; i < n; i++) cols[i] = MacroTint(pIdx, verts[i].x, verts[i].z);
        mesh.colors = cols;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();   // 요철(노멀) 지도용 (GroundSurface.cs)

        var go = new GameObject("Terrain_" + def.name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var sprite = LoadSpriteCached(def.mapFile);
        var mat = MakeGroundMaterial(pIdx);   // 지면 셰이더: 잔자갈 무늬 + 넓은 얼룩 (EnvDetail.cs). 셰이더가 없으면 Standard
        mat.SetFloat("_Glossiness", 0.08f);
        if (sprite != null)
        {
            var (main, detail) = GroundTextures(def.mapFile, sprite.texture);
            mat.mainTexture = main;
            mat.color = Color.white;
            // 발밑이 뭉개져 보이지 않도록 같은 무늬의 회색 디테일을 5배 촘촘히 겹친다
            mat.SetTexture("_DetailAlbedoMap", detail);
            // 용암 행성(광석 3)은 균열 무늬가 강해서 디테일을 크게 펴 번잡함을 줄인다
            float detailTile = def.ore == 3 ? 2f : 5f;
            mat.SetTextureScale("_DetailAlbedoMap", new Vector2(detailTile, detailTile));
            mat.EnableKeyword("_DETAIL_MULX2");
        }
        else mat.color = def.tint;
        // 요철·반복 깨기·행성별 매끈함 (GroundSurface.cs). 지면 셰이더가 없으면 아무것도 하지 않는다
        ApplyGroundSurface(mat, pIdx, def.mapFile, sprite != null ? sprite.texture : null);
        mr.sharedMaterial = mat;
        return go;
    }

    readonly Dictionary<string, (Texture2D, Texture2D)> groundTex = new Dictionary<string, (Texture2D, Texture2D)>();

    // 지면 텍스처: 밉맵 + 비등방 필터로 멀리서 반짝이지 않고 비스듬히 봐도 선명하게.
    // 디테일 텍스처는 밝기만 남겨 평균을 회색(0.5)으로 맞춘다 (MULX2라서 평균 밝기가 그대로 유지된다).
    (Texture2D, Texture2D) GroundTextures(string path, Texture2D src)
    {
        if (groundTex.TryGetValue(path, out var cached)) return cached;
        var px = src.GetPixels32();
        // 크리스탈 행성: 땅이 광물과 같은 보라라서 광물이 묻혔다. 땅 채도를 35% 낮추고 조금 어둡게 해 광물이 튀어 보이게 한다.
        if (path.Contains("crystal"))
        {
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float l = (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f);
                px[i] = new Color32((byte)(Mathf.Lerp(c.r, l, 0.7f) * 0.6f), (byte)(Mathf.Lerp(c.g, l, 0.7f) * 0.6f), (byte)(Mathf.Lerp(c.b, l, 0.7f) * 0.6f), c.a);
            }
        }

        var main = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true);
        main.SetPixels32(px);
        main.Apply(true, true);   // 읽기 전용으로 올려 CPU 사본을 버린다 (메모리 절약)
        main.wrapMode = TextureWrapMode.Repeat;
        main.filterMode = FilterMode.Trilinear;
        main.anisoLevel = 16;

        double sum = 0;
        var lum = new float[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            lum[i] = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f;
            sum += lum[i];
        }
        float mean = Mathf.Max(0.05f, (float)(sum / px.Length));
        var dpx = new Color32[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            // 대비를 조금 줄여(0.6) 반복 무늬가 튀지 않게
            byte v = (byte)Mathf.Clamp(Mathf.RoundToInt((0.5f + (lum[i] / mean - 1f) * 0.5f * 0.6f) * 255f), 0, 255);
            dpx[i] = new Color32(v, v, v, 255);
        }
        var detail = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true);
        detail.SetPixels32(dpx);
        detail.Apply(true, true);
        detail.wrapMode = TextureWrapMode.Repeat;
        detail.filterMode = FilterMode.Trilinear;
        detail.anisoLevel = 16;

        groundTex[path] = (main, detail);
        return (main, detail);
    }

    void ApplySky(Balance.PlanetDef def, bool space = false)
    {
        if (skyMat != null) Destroy(skyMat);
        skyMat = null;
        if (ApplyProceduralSky(def, space)) return;   // 절차적 하늘 (SkyProcedural.cs). 실패할 때만 아래 파노라마 그림

        var sprite = LoadSpriteCached(def.sky);
        var shader = Shader.Find("Skybox/Panoramic");
        if (sprite == null || shader == null)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            return;
        }
        skyMat = new Material(shader);
        skyMat.SetTexture("_MainTex", SeamlessSky(def.sky, sprite.texture));
        RenderSettings.skybox = skyMat;
        cam.clearFlags = CameraClearFlags.Skybox;
    }

    readonly Dictionary<string, Texture2D> seamlessSky = new Dictionary<string, Texture2D>();
    readonly Dictionary<string, Color> skyHorizon = new Dictionary<string, Color>();

    // 파노라마 하늘은 한 바퀴 돌면 오른쪽 끝과 왼쪽 끝이 맞닿는데, 그림이 이어지지 않아 세로 경계선이 보였다.
    // 오른쪽 끝 1/8을 왼쪽 시작 부분에 서서히 겹쳐 섞어 이음매를 없앤다. 지평선 줄의 평균색도 함께 구해 안개색으로 쓴다.
    Texture2D SeamlessSky(string path, Texture2D src)
    {
        if (seamlessSky.TryGetValue(path, out var cached)) return cached;

        int w = src.width, h = src.height;
        int blend = w / 8;
        int nw = w - blend;
        var s = src.GetPixels32();
        var d = new Color32[nw * h];
        for (int y = 0; y < h; y++)
        {
            int row = y * w, nrow = y * nw;
            for (int x = 0; x < nw; x++)
            {
                if (x < blend) d[nrow + x] = Color32.Lerp(s[row + nw + x], s[row + x], (float)x / blend);
                else d[nrow + x] = s[row + x];
            }
        }

        var tex = SharpenSky(d, nw, h, path);
        tex.wrapModeU = TextureWrapMode.Repeat;   // 좌우가 이어지게
        tex.wrapModeV = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        seamlessSky[path] = tex;

        // 지평선(그림 세로 가운데) 띠의 평균색
        long r = 0, g = 0, b = 0, n = 0;
        int y0 = (int)(h * 0.47f), y1 = (int)(h * 0.53f);
        for (int y = y0; y <= y1; y++)
            for (int x = 0; x < nw; x += 4)
            {
                var c = d[y * nw + x];
                r += c.r; g += c.g; b += c.b; n++;
            }
        if (n > 0) skyHorizon[path] = new Color(r / (255f * n), g / (255f * n), b / (255f * n));
        return tex;
    }

    // 하늘 원본(약 1.5K)은 화면에서 4배 이상 늘어나 별이 뿌연 덩어리로 보인다.
    // 4K로 부드럽게 키운 뒤, 지평선 위쪽에 1~2픽셀짜리 선명한 별을 새로 찍어 넣는다.
    static Texture2D SharpenSky(Color32[] src, int w, int h, string seedKey)
    {
        int nw = 4096;
        int nh = Mathf.RoundToInt(h * (float)nw / w);
        var dst = new Color32[nw * nh];
        float sx = (float)w / nw, sy = (float)h / nh;
        for (int y = 0; y < nh; y++)
        {
            float fy = Mathf.Clamp((y + 0.5f) * sy - 0.5f, 0, h - 1);
            int y0 = (int)fy, y1 = Mathf.Min(y0 + 1, h - 1);
            float ty = fy - y0;
            for (int x = 0; x < nw; x++)
            {
                float fx = (x + 0.5f) * sx - 0.5f;
                if (fx < 0) fx += w;
                int x0 = (int)fx % w, x1 = (x0 + 1) % w;
                float tx = fx - (int)fx;
                var a = Color32.Lerp(src[y0 * w + x0], src[y0 * w + x1], tx);
                var b = Color32.Lerp(src[y1 * w + x0], src[y1 * w + x1], tx);
                var c = Color32.Lerp(a, b, ty);
                // 원본의 뿌연 별 덩어리를 살짝 눌러 새 별이 돋보이게
                dst[y * nw + x] = new Color32((byte)(c.r * 0.9f), (byte)(c.g * 0.9f), (byte)(c.b * 0.9f), 255);
            }
        }

        var rng = new System.Random(seedKey.GetHashCode());
        int stars = 3500;
        for (int i = 0; i < stars; i++)
        {
            int x = rng.Next(nw);
            // 위쪽(텍스처 v가 큰 쪽)일수록 많이: 지평선 근처는 대기에 가려 적다
            float v = 0.52f + 0.48f * Mathf.Sqrt((float)rng.NextDouble());
            int y = Mathf.Clamp((int)(v * nh), 0, nh - 1);
            float bright = 0.45f + 0.55f * (float)rng.NextDouble() * (float)rng.NextDouble();
            float tint = (float)rng.NextDouble();
            Color sc = tint < 0.2f ? new Color(0.75f, 0.85f, 1f) : tint < 0.3f ? new Color(1f, 0.9f, 0.75f) : Color.white;
            sc *= bright;
            AddStar(dst, nw, nh, x, y, sc, 1f);
            if (bright > 0.8f)   // 밝은 별은 십자로 살짝 번진다
            {
                AddStar(dst, nw, nh, x + 1, y, sc, 0.4f);
                AddStar(dst, nw, nh, x - 1, y, sc, 0.4f);
                AddStar(dst, nw, nh, x, y + 1, sc, 0.4f);
                AddStar(dst, nw, nh, x, y - 1, sc, 0.4f);
            }
        }

        var tex = new Texture2D(nw, nh, TextureFormat.RGBA32, false);
        tex.SetPixels32(dst);
        tex.Apply();
        return tex;
    }

    static void AddStar(Color32[] px, int w, int h, int x, int y, Color c, float k)
    {
        x = (x % w + w) % w;
        if (y < 0 || y >= h) return;
        int i = y * w + x;
        var o = px[i];
        px[i] = new Color32(
            (byte)Mathf.Min(255, o.r + c.r * k * 255f),
            (byte)Mathf.Min(255, o.g + c.g * k * 255f),
            (byte)Mathf.Min(255, o.b + c.b * k * 255f), 255);
    }

    // 주어진 (x,z) 위치의 땅 높이: 평평한 바닥 + 가끔 솟는 기복. 곡면(구형)은 쓰지 않는다.
    float SurfaceY(float x, float z)
    {
        return Bumps(x, z);
    }

    float Bumps(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float flat = Mathf.Clamp01((r - 10f) / 25f);
        // 대부분 평평하고, 노이즈가 높은 곳에만 작은 언덕이 솟는다 (최대 약 1.5)
        float n = Mathf.PerlinNoise(x * 0.03f + noiseOff.x, z * 0.03f + noiseOff.y);
        float hill = Mathf.Max(0f, n - 0.62f) / 0.38f;
        // 넓은 능선: 완만한 긴 언덕이 맵 바깥쪽에 흐른다 (기지 주변은 flat 때문에 평평하게 유지)
        float ridge = Mathf.Max(0f, Mathf.PerlinNoise(x * 0.011f + noiseOff.y, z * 0.011f + noiseOff.x) - 0.45f) * 2.2f;
        return hill * hill * 1.5f * flat + ridge * ridge * 4f * flat;
    }

    // 기지 상태에 맞춰 이 행성의 탐사기지 모델을 보인다 (세우지 않았으면 숨김)
    void RefreshBase()
    {
        bool built = state.IsBaseBuilt(planetIndex);
        baseRoot.gameObject.SetActive(built);
        baseRoot.position = BaseGroundPivot();
        Sfx.AttachBaseHum(baseRoot);   // 기지 기계음 (처음 한 번만 단다. 기지가 꺼져 있으면 소리도 꺼진다)

        if (baseInstance != null)
        {
            // Destroy는 프레임 끝에 지운다. 지금 꺼 두어야 같은 프레임의 투명도 페이드(BaseFadeBegin)가 옛 모델의 렌더러·그림자 판을 줍지 않는다
            baseInstance.SetActive(false);
            Destroy(baseInstance);
        }
        baseInstance = null;
        baseFootCur = null;
        var t = TierTemplate(baseTemplates, state.VisualTier(planetIndex));
        if (built && t != null)
        {
            baseInstance = Instantiate(t);
            SharpenModelTextures(baseInstance);   // 흐릿함 해결 (BaseSharpness.cs)
            baseInstance.SetActive(true);
            baseInstance.transform.SetParent(baseRoot, false);
            // 바닥 높이는 스케일 1 기준으로 잰다 (지금 스케일이 0.05나 0.12여도 묻히지 않게). 끝나면 원래 스케일로 되돌린다.
            var keepScale = baseRoot.localScale;
            baseRoot.localScale = Vector3.one;
            PlaceBottomOnGround(baseInstance, 0f, 0f, BaseLift);
            // 모델 맨 아래의 가는 다리·지지대 끝만 땅에 닿고 몸체가 떠 보이던 문제: 몸체 바닥(정점 하위 3% 높이)까지 땅에 묻는다
            int bt = ClampTier(state.VisualTier(planetIndex));
            var rs = baseInstance.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                Bounds bb = rs[0].bounds;
                foreach (var r in rs) bb.Encapsulate(r.bounds);
                baseInstance.transform.position += Vector3.down * (bb.size.y * BaseSinkFrac[Mathf.Min(bt, BaseSinkFrac.Length - 1)]);
            }
            BaseFootUse(bt, baseInstance);   // 충돌용 발자국: 단계마다 처음 한 번만 잰다 (BaseFootprint.cs)
            // 접지 그림자는 다 자란 크기(목표 배율)에서 잰다: 강화 연출 중(0.12배)에 재면 기지가 다시 커질 때 그림자가 약 8배로 부풀었다
            baseRoot.localScale = Vector3.one * BaseTierScale(state.VisualTier(planetIndex));
            AddBlobShadow(baseInstance.transform, BaseMaxR(planetIndex) * 1.1f);   // (MapFill.cs)
            baseRoot.localScale = keepScale;
        }
        if (baseFallback != null) baseFallback.SetActive(baseInstance == null);
        // 건설 연출 중(투명도 페이드)에 모델을 새로 만들었으면 새 모델도 지금 투명도로 이어 간다 (불투명하게 튀지 않게)
        if (baseFading)
        {
            float a = baseFadeA;
            if (BaseFadeBegin()) BaseFadeSet(a);
        }
    }

    GameObject parkedProbe;      // 착륙 지점에 세워 둔 탐사선
    int parkedObstacle = -1;     // 그 탐사선의 장애물 번호 (강화로 모습이 바뀔 때 지우고 다시 넣는다)

    // 다음 기지/탐사선 강화: 이 행성의 기지와 세워 둔 탐사선을 새 단계 모습으로 바꾼다
    void RefreshEvolveVisuals()
    {
        RefreshBase();
        if (parkedProbe != null)
        {
            if (parkedObstacle >= 0 && parkedObstacle < obstacles.Count) obstacles.RemoveAt(parkedObstacle);
            Destroy(parkedProbe);
        }
        SpawnParkedProbe(planetIndex);
    }

    // 지형 소품(랜드마크): 바위 근처에 흩어 놓는다. 매장지는 이 근처에 생긴다.
    // 기지 시야 목표: 기지 너머 약 50m에 고정 2개 (기지에서 보이는 "저기로 가 보자" 목표). 나머지 12개는 무작위.
    static readonly Vector2[] LandmarkFixedSpots = { new Vector2(-50f, 0f), new Vector2(-45f, 26f) };

    void SpawnLandmarks(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        var t = propTemplates[p];
        if (t == null) return;
        int landmarkCount = Mathf.RoundToInt(14 * def.ObjCount);   // 행성별 개수 배율 (얼음 행성은 적게)
        for (int i = 0; i < landmarkCount; i++)
        {
            Vector3 pos = i < LandmarkFixedSpots.Length ? FixedLandmarkPoint(LandmarkFixedSpots[i]) : SeededGroundPoint(rng, def.half - 10f, 22f);
            // 무작위 랜드마크는 다른 장애물과 겹치면 자리를 다시 고른다 (관통 방지)
            if (i >= LandmarkFixedSpots.Length)
                for (int tr = 0; tr < 12 && !ClearOfObstacles(pos); tr++) pos = SeededGroundPoint(rng, def.half - 10f, 22f);
            float rot = (float)(rng.NextDouble() * 360.0);
            var go = Instantiate(t);
            go.SetActive(true);
            go.transform.SetParent(planetRoot, false);
            go.transform.rotation = Quaternion.Euler(0, rot, 0);
            if (def.objSizeMax > 0f) go.transform.localScale = t.transform.localScale * ObjRandomSize(def, rng);   // 행성별 크기 편차 (얼음 행성)
            PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
            AddObstacle(go);
            rockPos.Add(pos);
        }
    }

    // 랜드마크·장식 하나의 무작위 크기 배율. 범위의 로그 공간에서 고르게 뽑아 작은 것과 큰 것이 비슷한 비율로 나온다.
    static float ObjRandomSize(Balance.PlanetDef def, System.Random rng)
    {
        float lo = Mathf.Max(0.05f, def.objSizeMin), hi = Mathf.Max(lo, def.objSizeMax);
        return Mathf.Exp(Mathf.Lerp(Mathf.Log(lo), Mathf.Log(hi), (float)rng.NextDouble()));
    }

    // 고정 랜드마크 자리: 바위에 막히면 바깥으로 4%씩 밀어 빈 자리를 찾는다 (최대 8번)
    Vector3 FixedLandmarkPoint(Vector2 s)
    {
        Vector3 pos = Vector3.zero;
        for (int k = 0; k < 8; k++)
        {
            float f = 1f + 0.04f * k;
            float x = s.x * f, z = s.y * f;
            pos = new Vector3(x, SurfaceY(x, z), z);
            if (ClearOfObstacles(pos)) break;
        }
        return pos;
    }

    // 콘셉트 장식 2종 (예: 암석 = 버려진 굴착기·바위 무더기, 얼음 = 얼음 첨탑·얼음 간헐천).
    // 착륙 지점 주변(16m)은 비우고 바깥쪽을 빽빽하게 채운다. 통과할 수 없고, 광물은 그 옆에 생긴다.
    void SpawnDecor(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        var ts = decorTemplates[p];
        if (ts == null) return;
        int[] counts = { 14, 22 };   // 큰 장식은 조금, 작은 장식은 많이. 바위와 같은 군집에 뭉친다
        for (int k = 0; k < ts.Length; k++)
        {
            var t = ts[k];
            if (t == null) continue;
            int n = Mathf.RoundToInt(counts[k] * def.ObjCount);   // 행성별 개수 배율
            for (int i = 0; i < n; i++)
            {
                Vector3 pos = ClusterPoint(rng, 14f, def.half - 4f, 24f);   // 기지 주변 시야는 비워 둔다
                if (!ClearOfObstacles(pos)) continue;   // 다른 장식과 겹치지 않게
                float rot = (float)(rng.NextDouble() * 360.0);
                float s = def.objSizeMax > 0f ? ObjRandomSize(def, rng) : (float)(0.7 + rng.NextDouble() * 0.7);   // 행성별 크기 편차가 있으면 그 범위로
                var go = Instantiate(t);
                go.SetActive(true);
                go.transform.SetParent(planetRoot, false);
                go.transform.localScale = t.transform.localScale * s;
                go.transform.rotation = Quaternion.Euler(0, rot, 0);
                PlaceBottomOnGround(go, pos.x, pos.z, -0.3f);
                AddObstacle(go);
                rockPos.Add(pos);
                decorSpawned.Add((k, go.transform));   // 행성 특수효과가 쓴다: 결정 발광, 용암 분출구 (PlanetFx.cs)
            }
        }
    }

    // 행성 고유 대형 소품 1개: 기지(최대 반경)와 착륙 지점, 튜토리얼 광물 링에서 떨어진 바깥쪽에 놓는다.
    // 막히면 바깥으로 밀어 빈 자리를 찾는다. 광물은 이 소품 주변을 피해 생긴다.
    void SpawnHeroProp(Balance.PlanetDef def, int p, List<Vector3> rockPos)
    {
        var t = heroTemplates[p];
        if (t == null) return;
        float a = HeroAngle[p] * Mathf.Deg2Rad;
        Vector3 pos = Vector3.zero;
        for (int k = 0; k < 8; k++)
        {
            float r = def.half * 0.3f + k * 3f;   // 맵 중심에서 약 0.3 반경 바깥쪽부터 시작
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            pos = new Vector3(x, SurfaceY(x, z), z);
            if (ClearOfObstacles(pos) && Mathf.Sqrt(x * x + z * z) > BaseMaxR(p) + 12f) break;
        }
        var go = Instantiate(t);
        go.SetActive(true);
        go.transform.SetParent(planetRoot, false);
        PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
        AddObstacle(go);
        rockPos.Add(pos);
    }

    // 착륙 지점 앞에 세워 둔 탐사선: 행성마다 단계에 맞는 모습이다
    void SpawnParkedProbe(int p)
    {
        parkedProbe = null;
        parkedObstacle = -1;
        var t = TierTemplate(probeTemplates, state.ProbeTier);
        if (t == null) return;
        var go = Instantiate(t);
        go.SetActive(true);
        go.transform.SetParent(planetRoot, false);
        int pt = Mathf.Min(state.ProbeTier, ProbeYawFix.Length - 1);
        // 4단계 이후 모델은 기수 방향이 제각각이라, 용암 행성(3단계 모델) 기준 방향에 맞춰 단계별 보정을 더한다
        float yawAdj = pt > 3 ? ProbeYawFix[pt] - ProbeYawFix[3] : 0f;
        go.transform.rotation = Quaternion.Euler(0, ParkedProbeYaw + yawAdj, 0);
        // 자리는 실제 모델 크기로 잡는다: 모델은 강화 단계(ProbeTier)에 따라 커진다. 행성 번호의 크기(ProbeSize[p])로 잡으면
        // 강화한 탐사선이 기지 쪽으로 파고들고 카메라가 모델 안에 들어가 화면 아래가 회색으로 막힌다
        PlaceBottomOnGround(go, 0f, 0f, ProbeLift);
        float halfZ = ParkedHalfDepth(go);
        PlaceBottomOnGround(go, 0f, -(BaseMaxR(p) + halfZ + 2f), ProbeLift);   // 다 큰 기지와 2m 띄운다
        parkedProbe = go;
        parkedBounds = RendererBounds(go);
        int before = obstacles.Count;
        AddObstacle(go);   // 세워 둔 탐사선도 통과할 수 없고, 광물이 그 자리에 생기지 않는다
        parkedObstacle = obstacles.Count > before ? before : -1;
        // 접지 그림자: 실제 모델 크기로 (강화한 큰 탐사선 밑에도 맞는 크기로) (MapFill.cs)
        AddBlobShadow(go.transform, Mathf.Max(parkedBounds.extents.x, parkedBounds.extents.z) * 1.2f);
    }

    Bounds parkedBounds;   // 세워 둔 탐사선의 실제 크기 (Blocked에서 줄이지 않고 그대로 막는다)

    static Bounds RendererBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static float ParkedHalfDepth(GameObject go) => RendererBounds(go).extents.z;

    // 모델의 가장 낮은 점을 땅 높이에 맞춘다. 피벗(중심)이 가운데에 있어도 땅에 박히지 않는다.
    // lift: 땅 위로 띄울 높이 (음수면 땅에 묻는다). 기지·탐사선·광물은 기본값, 바위·소품은 SinkDepth.
    void PlaceBottomOnGround(GameObject go, float x, float z, float lift = GroundLift)
    {
        float y = SurfaceY(x, z);
        go.transform.position = new Vector3(x, y, z);
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        // 발밑 주변에서 가장 높은 땅에 맞춰 올린다. 언덕이 솟은 쪽에 묻히지 않도록 여러 지점을 본다.
        // 경사면에서 가장 높은 점에 맞추면 아래쪽이 공중에 뜬다. 발밑 격자의 평균 높이에 맞추고 살짝 묻어 준다.
        float sum = 0f;
        int cnt = 0;
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
            {
                sum += SurfaceY(x + i * b.extents.x * 0.5f, z + j * b.extents.z * 0.5f);
                cnt++;
            }
        float ground = sum / cnt;
        go.transform.position += new Vector3(x - b.center.x, ground + lift - b.min.y, z - b.center.z);
    }

    // 광물 모델별 '몸체 바닥' 높이 (모델 높이 대비, 정점 하위 3%). [광물, 모델 묶음] 묶음: 0 = 새 1단계(1회차), 1 = 원래 광물(2회차), 2 = 새 2단계(3·4회차)
    static readonly float[,] OreSinkFrac = {
        { 0.001f, 0.033f, 0.030f },   // 파랑
        { 0.037f, 0.049f, 0.001f },   // 노랑
        { 0.001f, 0.049f, 0.017f },   // 보라
        { 0.018f, 0.004f, 0.019f },   // 빨강
    };
    const float SinkDepth = -0.8f;   // 바위·소품은 땅 아래로 0.8 내려 놓는다

    const float GroundLift = -0.55f;  // 기지·광물: 땅에서 띄우는 높이 (이전 0.15에서 0.7 내림)
    const float ProbeLift = -0.2f;    // 탐사선: 땅 속으로 들어가서 올림 (-0.55 → -0.2)
    // 단계별 기지 모델의 '몸체 바닥' 높이 (모델 높이 대비, 정점 하위 3%). 모델 GLB 정점을 직접 재서 정했다
    static readonly float[] BaseSinkFrac = { 0.004f, 0.036f, 0.011f, 0.005f, 0.031f, 0.012f, 0.022f, 0.017f, 0.03f, 0.05f };
    const float BaseLift = 0f;   // 0.05 → 0 (떠 보이지 않게)

    // 기지 스케일의 기준점(피벗)을 기지 자리의 땅 높이에 둔다. 원점(y=0)에 두면 행성마다 땅 높이가 달라 커질 때 묻힌다.
    Vector3 BaseGroundPivot() => new Vector3(BaseOrigin.x, SurfaceY(BaseOrigin.x, BaseOrigin.z), BaseOrigin.z);

    void BuildMap()
    {
        // 땅은 EnterBase / EnterPlanet에서 SetGround로 만든다.
    }

    void BuildProbe()
    {
        probe = new GameObject("Probe").transform;
        probe.position = new Vector3(6f, 0.5f, 0f);
        probe.rotation = Quaternion.Euler(0, yaw, 0);
    }

    Vector3 Forward => Quaternion.Euler(0, yaw, 0) * Vector3.forward;
    Vector3 Right => Quaternion.Euler(0, yaw, 0) * Vector3.right;

    // 점프: 스페이스바. 땅 위에서만 뛰고, 중력으로 내려온다 (probeJumpY는 땅에서 띄운 높이)
    float probeJumpY, probeJumpVel;
    const float ProbeJumpSpeed = 6f, ProbeGravity = 13f;

    void MoveProbe(float dt, float half)
    {
        Vector2 input = MoveKeys();   // 예전 UI: WASD. 새 UI: 설정에서 바꾼 이동 키 (HbInput.cs)
        if (HbLookBusy) input = Vector2.zero;   // 새 UI: 카메라가 기지를 돌아보는 동안(약 1초)은 이동 입력도 쉰다 (시점이 도는 중에 방향이 틀어지지 않게)
        if (input.sqrMagnitude > 1f) input.Normalize();

        Vector3 targetVel = (Right * input.x + Forward * input.y) * (state.MoveSpeed * HazardSpeedMul);   // 눈보라 속에서는 느려진다
        probeVel = Vector3.Lerp(probeVel, targetVel, dt * 6f);

        Vector3 cur = probe.position;
        Vector3 p = cur + probeVel * dt;
        // 원형 땅의 가장자리 안에서만 움직인다
        Vector2 flat = new Vector2(p.x, p.z);
        if (flat.magnitude > half) flat = flat.normalized * half;
        p.x = flat.x;
        p.z = flat.y;

        // 바위·소품·기지 안으로 들어갈 수 없다. 막히면 벽을 따라 미끄러진다.
        // 이미 막힌 곳에 서 있으면(텔레포트 직후 기지 안 등) 빠져나올 수 있게 막지 않는다
        if (Blocked(p.x, p.z) && !Blocked(cur.x, cur.z))
        {
            bool canX = !Blocked(p.x, cur.z);
            bool canZ = !Blocked(cur.x, p.z);
            if (canX) p = new Vector3(p.x, cur.y, cur.z);
            else if (canZ) p = new Vector3(cur.x, cur.y, p.z);
            else p = cur;
        }
        if (KeyDown(KeyJump, KeyCode.Space) && probeJumpY <= 0f && !upPanelOpen) probeJumpVel = ProbeJumpSpeed;
        probeJumpVel -= ProbeGravity * dt;
        probeJumpY += probeJumpVel * dt;
        if (probeJumpY <= 0f) { probeJumpY = 0f; probeJumpVel = 0f; }
        p.y = SurfaceY(p.x, p.z) + 0.5f + probeJumpY;
        // 발걸음 소리: 1.6m마다 한 번
        stepDist += new Vector2(p.x - cur.x, p.z - cur.z).magnitude;
        if (stepDist >= 1.6f)
        {
            stepDist = 0f;
            Sfx.Step(planetIndex);
        }
        probe.position = p;
        probe.rotation = Quaternion.Euler(0, yaw, 0);
    }

    // ---------- 스캔 / 채굴 (행성 모드) ----------

    bool MineHeld => !upPanelOpen && (HbMineKeyHeld() || uiShotForceMine);   // 채굴은 좌클릭 (스페이스바는 점프). 새 UI에서는 설정에서 바꾼 키 (HbInput.cs)

    bool IsMining()
    {
        return MineHeld && TargetDeposit() != null;
    }

    // 탐사선 가까이의 채굴 가능한 매장지 (스캔되고, 고갈되지 않은 것)
    Deposit TargetDeposit()
    {
        Deposit best = null;
        float bestD = MineReach * Mathf.Max(1f, Balance.OreSize(3, state.Data.expedition) / 1.8f);
        foreach (var d in deposits)
        {
            if (!d.scanned) continue;
            float dd = Dist(probe.position, d.pos);
            if (dd < bestD)
            {
                bestD = dd;
                best = d;
            }
        }
        return best;
    }

    // E: 스캔 파동. 주변 스캔 범위 안의 자원만 드러난다. 드러난 자원은 계속 보인다.
    void UpdateScanner(float dt)
    {
        if (scanCooldownLeft > 0) scanCooldownLeft -= dt;

        if (KeyDown(KeyScan, KeyCode.E))
        {
            if (DischargeActive)
            {
                ShowFeedback("방전 폭풍: 스캐너가 먹통입니다");
                Sfx.Play("scan_cooldown");
            }
            else if (scanCooldownLeft > 0)
            {
                ShowFeedback("스캔 준비 중...");
                Sfx.Play("scan_cooldown");
            }
            else
            {
                scanCooldownLeft = state.ScanCooldown;
                // 스캔 파동을 시작한다. 파동이 닿는 자원부터 아래에서 솟아오른다.
                float r = state.ScanRadius;
                scanActive = true;
                scanT = 0f;
                scanOrigin = probe.position;
                scanRadiusMax = r;
                scanFound = 0;
                SpawnPing(probe.position, r);
                Sfx.Play("scan_fire");
                // 새 UI는 화면 가장자리 연출과 끝난 뒤의 '스캔 완료' 카드가 있어 '스캔 중...' 카드를 띄우지 않는다:
                // 띄우면 스캔할 때마다 카드가 두 장씩 쌓여 오른쪽 위가 알림으로 뒤덮인다
                if (UseNewUi) HbUiKit.HomeboundUiBridge.OnScanFired();   // 새 UI: 화면 가장자리가 잠깐 어두워졌다 돌아온다
                else ShowFeedback("스캔 중...");
            }
        }
        // R: 광역 채굴 버프
        if (KeyDown(KeyArea, KeyCode.R)) TryAreaBuff();
        UpdateAreaBuff(dt);

        // 파동이 퍼지는 동안 닿은 자원을 드러낸다
        if (scanActive)
        {
            scanT += dt;
            float rr = scanRadiusMax * Mathf.Clamp01(scanT / PingDuration);
            int foundBefore = scanFound;
            Vector3 foundPos = scanOrigin;
            foreach (var d in deposits)
            {
                if (d.scanned) continue;
                if (Dist(scanOrigin, d.pos) <= rr)
                {
                    foundPos = d.pos;
                    d.scanned = true;
                    d.revealT = 0f;
                    d.shownAt = Time.time;
                    state.MarkScanned(d.index);
                    d.beamAge = 0f;           // 빛 기둥이 하늘로 솟구치는 연출부터 시작
                    d.beamSettled = false;
                    ShowDeposit(d, true);
                    SpawnPing(d.pos, 1.6f);   // 발견 순간의 반짝임
                    VfxPop(VfxPingTex, d.pos + Vector3.up * 1.2f, new Vector2(3f, 3f), 1f, new Color(0.7f, 1f, 0.8f, 1f));   // 스캔 조준 핑
                    SpawnSparks(d);
                    scanFound++;
                }
            }
            if (scanFound > foundBefore)   // 한 프레임에 여러 개를 찾아도 한 번만
            {
                // 새 UI: 같은 발견음을 찾을수록 반음씩 올려 낸다 (원본 소리 대신, 한 프레임에 한 번인 것은 같다)
                if (UseNewUi) HbUiKit.HomeboundUiBridge.OnScanFound(foundPos + Vector3.up * 0.5f, scanFound);
                else Sfx.Play("scan_find", 1f);
            }
            if (scanT >= PingDuration)
            {
                scanActive = false;
                // 새 UI: 새로 찾은 수와 이미 보이던 수를 나눠 알린다 (광물이 보이는데 "근처에 자원이 없습니다"가 뜨던 문제)
                if (UseNewUi) HbUiKit.HomeboundUiBridge.OnScanSummary(scanFound, HbScanAlreadyVisible());
                else ShowFeedback(scanFound > 0 ? "스캔 완료: 자원 " + scanFound + "개 발견" : "스캔 완료: 근처에 자원이 없습니다");
                HbUiKit.HbAchievements.Report(AchOneScan, scanFound);   // 도전 과제 '눈 감고도' (최고 기록)
                TryFindHarmonyLog(scanFound);   // 2·3회차: 행성마다 하모니 호 기록 조각 하나 (HarmonyLogs.cs)
            }
        }

        AnimateReveals(dt);
        PulseDepositGlow();
        UpdateBeams(dt);
        UpdatePings(dt);
    }

    // 발견된 자원이 바닥에서 위로 자라난다 (바닥 높이는 그대로)
    void AnimateReveals(float dt)
    {
        foreach (var d in deposits)
        {
            if (d.revealT < 0f || d.t == null) continue;
            d.revealT = Mathf.Min(1f, d.revealT + dt / 0.6f);
            float e = 1f - Mathf.Pow(1f - d.revealT, 3f);
            d.t.localScale = d.baseScale * Mathf.Max(0.001f, e);
            d.t.position = d.pos + Vector3.up * (d.baseScale.y * 0.5f * (e - 1f));
            if (d.revealT >= 1f)
            {
                d.revealT = -1f;
                d.t.localScale = d.baseScale;
                d.t.position = d.pos;
            }
        }
    }

    // 파동 이펙트: 땅에 눕힌 평면 원형 판(UpdatePings에서 X 90도 회전). 위에서 보면 정원이다.
    // shrink(채굴 원): 0 → 최대 → 0 으로 커졌다 줄어들어 사라진다. 스캔: 0 → 최대로 퍼지며 흐려진다.
    static Mesh quadMesh;
    static Mesh QuadMesh()
    {
        if (quadMesh != null) return quadMesh;
        quadMesh = new Mesh { name = "PingQuad" };
        quadMesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        quadMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        quadMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        quadMesh.RecalculateBounds();
        return quadMesh;
    }

    readonly Dictionary<string, Material> pingMats = new Dictionary<string, Material>();
    // 파동 재질: Flow로 만든 고리 이미지를 빛처럼 더해 그린다 (검은 바탕이 섞이지 않아 잘 보인다)
    Material PingMat(string path)
    {
        if (pingMats.TryGetValue(path, out var m) && m != null) return m;
        var shader = Shader.Find("Legacy Shaders/Particles/Additive");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        m = new Material(shader);
        var sp = LoadSpriteCached(path);
        if (sp != null) m.mainTexture = sp.texture;
        pingMats[path] = m;
        return m;
    }

    // 다 쓴 파동 고리는 지우지 않고 꺼서 보관했다가 다시 쓴다 (GameObject·MeshRenderer·MaterialPropertyBlock 생성 비용 방지)
    readonly Stack<Ping> pingPool = new Stack<Ping>();
    const int PingPoolMax = 16;   // 보관해 둘 최대 개수 (동시에 떠 있던 고리 수 이상은 지운다)

    void RetirePing(Ping p)
    {
        if (p.go == null) return;
        if (pingPool.Count >= PingPoolMax) { Destroy(p.go); return; }
        p.go.SetActive(false);
        pingPool.Push(p);
    }

    void SpawnPing(Vector3 center, float radius, bool shrink = false, float dur = PingDuration)
    {
        string ringPath = shrink ? "Art/VFX/fx_mine_ring_v2.png" : "Art/VFX/fx_scan_ring_v2.png";
        if (pingPool.Count > 0)
        {
            var reuse = pingPool.Pop();
            reuse.go.transform.position = center + Vector3.up * 0.05f;
            reuse.rend.sharedMaterial = PingMat(ringPath);
            reuse.center = reuse.go.transform.position;
            reuse.radius = radius;
            reuse.age = 0f;
            reuse.shrink = shrink;
            reuse.dur = dur;
            reuse.go.SetActive(true);   // 색·크기는 UpdatePings가 매 프레임 다시 쓰므로 이전 값을 지울 필요가 없다
            pings.Add(reuse);
            return;
        }
        var go = new GameObject("Ping");
        go.transform.position = center + Vector3.up * 0.05f;
        go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = PingMat(ringPath);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        pings.Add(new Ping { go = go, rend = mr, mpb = new MaterialPropertyBlock(),
                             center = go.transform.position, radius = radius, shrink = shrink, dur = dur });
    }

    void UpdatePings(float dt)
    {
        UpdateHitFlashes(dt);
        for (int i = pings.Count - 1; i >= 0; i--)
        {
            var p = pings[i];
            p.age += dt;
            float t = Mathf.Clamp01(p.age / p.dur);
            // 감속 곡선(ease-out cubic): 처음에 빠르게 퍼지고 끝에서 천천히 멈춘다
            float e = 1f - (1f - t) * (1f - t) * (1f - t);
            float r = p.shrink ? p.radius * Mathf.Sin(t * Mathf.PI) : p.radius * e;
            // 페이드는 smoothstep으로 끝에서 기울기가 0이 되게 해서 툭 끊기지 않게 한다
            float alpha = p.shrink ? 1f - Mathf.SmoothStep(0.35f, 1f, t) : 1f - Mathf.SmoothStep(0f, 1f, t);
            // 선두가 퍼지는 초반에 더 밝게 (1.5 → 1.9) 빛나고 식으면서 어두워진다
            float bright = 1.5f + 0.4f * (1f - t);
            Color tint = new Color(bright, bright, bright, alpha);
            p.go.transform.localScale = new Vector3(2f * r, 2f * r, 1f);
            p.go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // 땅에 눕혀 평면 고리로 보이게
            p.mpb.SetColor("_TintColor", tint);
            p.mpb.SetColor("_Color", tint);
            p.rend.SetPropertyBlock(p.mpb);

            if (t >= 1f)
            {
                RetirePing(p);
                pings.RemoveAt(i);
            }
        }
    }

    // 곡갱이가 광물을 칠 때 짧게 번쩍이는 빛 (0.15초 뒤 사라진다)
    class HitFlash { public GameObject go; public Light light; public float age; public Transform flash; public MeshRenderer flashRend; public MaterialPropertyBlock flashMpb; }
    readonly List<HitFlash> hitFlashes = new List<HitFlash>();
    const float HitFlashTime = 0.15f;

    // 채굴 빛은 매번 만들지 않고 쓰고 난 것을 되돌려 쓴다 (오브젝트·Light 생성 비용 방지)
    readonly Stack<HitFlash> hitPool = new Stack<HitFlash>();

    void SpawnHitLight(Vector3 pos)
    {
        if (hitPool.Count > 0)
        {
            var pooled = hitPool.Pop();
            pooled.go.transform.position = pos;
            pooled.go.SetActive(true);
            pooled.light.intensity = 3f;
            pooled.age = 0f;
            UpdateHitFlashQuad(pooled, 0f);
            hitFlashes.Add(pooled);
            return;
        }
        var go = new GameObject("HitLight");
        go.transform.position = pos;
        var lt = go.AddComponent<Light>();
        lt.type = LightType.Point;
        lt.color = new Color(1f, 0.85f, 0.5f);
        lt.range = 4f;
        lt.intensity = 3f;
        lt.shadows = UnityEngine.LightShadows.None;
        var hf = new HitFlash { go = go, light = lt };
        // 타격 섬광: Flow로 만든 별빛 섬광 이미지를 카메라를 향한 사각형에 붙여 0.15초 동안 번쩍인다 (텍스처가 없으면 빛만)
        var fm = HitFlashMat;
        if (fm != null)
        {
            var fg = new GameObject("HitFlashQuad");
            fg.transform.SetParent(go.transform, false);
            fg.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            hf.flashRend = fg.AddComponent<MeshRenderer>();
            hf.flashRend.sharedMaterial = fm;
            hf.flashRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hf.flashRend.receiveShadows = false;
            hf.flashMpb = new MaterialPropertyBlock();
            hf.flash = fg.transform;
        }
        hitFlashes.Add(hf);
    }

    // 섬광 사각형: 처음 0.05초에 커지며 가장 밝고, 이후 줄어들며 사라진다. 광물 안에 묻히지 않게 카메라 쪽으로 0.45m 당긴다.
    void UpdateHitFlashQuad(HitFlash f, float t)
    {
        if (f.flash == null || cam == null) return;
        var ct = cam.transform;
        f.flash.position = f.go.transform.position + (ct.position - f.go.transform.position).normalized * 0.45f;
        f.flash.rotation = ct.rotation;
        float grow = t < 0.33f ? Mathf.Lerp(0.5f, 1.3f, t / 0.33f) : Mathf.Lerp(1.3f, 0.9f, (t - 0.33f) / 0.67f);
        f.flash.localScale = new Vector3(grow, grow, 1f);
        float a = 1f - t * t;
        f.flashMpb.SetColor("_TintColor", new Color(0.6f, 0.5f, 0.36f, 0.5f * a));
        f.flashRend.SetPropertyBlock(f.flashMpb);
    }

    void UpdateHitFlashes(float dt)
    {
        for (int i = hitFlashes.Count - 1; i >= 0; i--)
        {
            var f = hitFlashes[i];
            f.age += dt;
            float t = f.age / HitFlashTime;
            if (t >= 1f || f.light == null)
            {
                if (f.go != null && f.light != null) { f.go.SetActive(false); hitPool.Push(f); }   // 다시 쓰도록 되돌린다
                else if (f.go != null) Destroy(f.go);
                hitFlashes.RemoveAt(i);
                continue;
            }
            f.light.intensity = 3f * (1f - t);
            UpdateHitFlashQuad(f, t);
        }
    }
    // 곡갱이 휘두르기: 채굴 중에는 곡갱이가 보이고 0.5초마다 내리친다. 내리칠 때 불꽃이 튄다.
    // 채굴 팔 레벨에 맞는 도구로 바꾼다 (모델이 없으면 그 아래 단계 도구를 쓴다). announce: 강화로 바뀐 순간 알린다
    void RefreshMiningTool(bool announce)
    {
        if (toolTemplates == null || cam == null) return;
        int want = Balance.MiningToolAt(state.Level(Balance.Up.Mining));
        int t = want;
        while (t > 0 && toolTemplates[t] == null) t--;
        if (t == toolShown || toolTemplates[t] == null) return;
        bool wasActive = pickaxeInstance != null && pickaxeInstance.activeSelf;
        if (pickaxeInstance != null) Destroy(pickaxeInstance);
        pickaxeInstance = Instantiate(toolTemplates[t], cam.transform);
        pickaxeInstance.transform.localPosition = pickaxeBasePos;
        pickaxeInstance.transform.localRotation = Quaternion.Euler(pickaxeBaseRot);
        pickaxeInstance.SetActive(wasActive);
        if (Balance.MiningTools[t].drill)
        {
            pickaxeInstance.transform.localPosition = drillBasePos;
            pickaxeInstance.transform.localRotation = Quaternion.Euler(Balance.MiningTools[t].fixRot);
            pickaxeInstance.transform.localScale *= 0.8f;   // 드릴은 몸통이 커서 오른쪽 아래 조작 안내를 가렸다
        }
        bool upgraded = toolShown >= 0 && t > toolShown;
        toolShown = t;
        if (announce && upgraded)
        {
            string nm = Balance.MiningTools[t].name;
            ShowBigNotice("<size=30><color=#9fb4c8>새 채굴 도구</color></size>\n<size=46><color=#ffd76a><b>" + nm + "</b></color></size>", 3.5f);
            NovaEnqueue(t == Balance.MiningTools.Length - 1
                ? "채굴 드릴이에요. 녹슨 곡괭이로 시작했는데 여기까지 왔네요. 채굴 팔은 이걸로 끝까지 올렸어요."
                : nm + "로 바꿨어요. 채굴이 한결 빨라질 거예요.");
            Sfx.Play("fanfare");
        }
    }

    // 휘두르기 곡선 (p: 0~1, 0.5초 한 주기). 코사인처럼 부드럽게 오가면 타격이 밋밋하다.
    //  뒤로 살짝 젖혀 힘을 모으고 → 빠르게 가속해 내리찍고 → 맞은 자리에 잠깐 박혀 튕기고 → 다시 든다
    static float SwingCurve(float p)
    {
        if (p < 0.5f) return -0.12f * Mathf.SmoothStep(0f, 1f, p / 0.5f);           // 힘 모으기
        if (p < 0.66f) { float u = (p - 0.5f) / 0.16f; return -0.12f + 1.12f * u * u; } // 내리찍기 (가속)
        if (p < 0.78f) { float u = (p - 0.66f) / 0.12f; return 1f - 0.06f * Mathf.Sin(u * Mathf.PI); }   // 박힘 + 튕김
        return 1f - Mathf.SmoothStep(0f, 1f, (p - 0.78f) / 0.22f);                  // 다시 들기
    }

    // 좋은 도구일수록 타격이 세다 (0 = 낡은 곡괭이 … 4 = 드릴)
    float ToolPower => 1f + 0.22f * Mathf.Max(0, toolShown);
    float camPunch;   // 타격 순간 카메라가 아래로 튀었다 돌아오는 양 (0~1)

    void UpdatePickaxe(float dt)
    {
        RefreshMiningTool(toolBought);
        toolBought = false;
        if (pickaxeInstance == null) return;

        bool mining = IsMining() && state.CargoTotal < state.CargoCap;
        pickaxeInstance.SetActive(mining);
        if (!mining)
        {
            swingT = 0f;
            swingHit = false;
            return;
        }

        swingT += dt;
        float k = SwingCurve(Mathf.Repeat(swingT, 0.5f) / 0.5f);   // 0 = 들어 올림, 1 = 내리침 (0.5초에 한 번)

        var tr = pickaxeInstance.transform;
        var toolDef = Balance.MiningTools[Mathf.Max(0, toolShown)];
        Vector3 fix = toolDef.fixRot;
        if (toolDef.drill)
        {
            // 드릴: 휘두르지 않는다. 0.5초마다 앞으로 밀어 넣고(타격), 늘 잘게 떤다
            float jit = 0.006f;
            tr.localRotation = Quaternion.Euler(fix) * Quaternion.Euler(Random.Range(-1f, 1f) * 0.8f, 0f, Random.Range(-1f, 1f) * 0.8f);
            tr.localPosition = drillBasePos + new Vector3(Random.Range(-jit, jit), Random.Range(-jit, jit), 0.1f * k);
        }
        else
        {
        // 곡갱이의 얇은 면(Z)을 축으로 돌려, 날 끝이 아래로 호를 그리며 내려찍게 한다
        tr.localRotation = Quaternion.Euler(pickaxeBaseRot) * Quaternion.Euler(0f, 0f, Mathf.Lerp(-70f, 75f, k)) * Quaternion.Euler(fix);   // 145도 호, 날 끝이 아래로 오도록 방향을 뒤집음
        tr.localPosition = pickaxeBasePos + new Vector3(0f, 0f, 0.12f * k);
        }

        if (k > 0.95f && !swingHit)
        {
            swingHit = true;
            var target = TargetDeposit();
            if (target != null)
            {
                SpawnPing(target.pos + Vector3.up * 0.5f, 0.6f, true, 0.25f);   // 제미나이 검수: 노란 고리가 넓게 퍼져 시선을 흩뜨렸다 (1.2m·0.9초 → 0.6m·0.25초)
                SpawnHitLight(target.pos + Vector3.up * 0.5f);
                SpawnSparks(target);
                if (ToolPower > 1.4f) SpawnSparks(target);   // 좋은 도구는 불꽃도 한 번 더
                // 플라즈마·항성핵 곡괭이는 타격 순간 빛의 칼날을 긋는다 (드릴은 파고드는 손맛이라 제외)
                if (toolShown >= 2 && !toolDef.drill) VfxPop(VfxPlasmaTex, target.pos + Vector3.up * 0.5f, new Vector2(2.4f, 1.2f), 0.22f, new Color(0.8f, 0.9f, 1f, 1f));
                // 손맛: 카메라가 아래로 툭 튀고, 묵직한 바위 소리를 타격음 아래에 깐다 (드릴은 파고드는 소리)
                if (!HbShakeOff) camPunch = Mathf.Min(1f, 0.55f + 0.12f * Mathf.Max(0, toolShown));
                if (toolDef.drill) Sfx.Play("drill_hit", 1f, 0.06f);
                else Sfx.Play(Random.value < 0.5f ? "rock_impact" : "rock_impact_b", Mathf.Min(1f, 0.75f + 0.08f * toolShown), 0.07f);
                if (UseNewUi) HbMineHit(target);   // 새 UI: 광물 찌그러짐 + 약한 흔들림 + 칠수록 올라가는 타격음 (HbStaging.cs). 아래 두 줄을 대신한다
                else
                {
                    shakeT = 0.16f;
                    // 묵직하게 부서지는 소리와 짧게 깨지는 소리를 번갈아 써서 같은 소리 반복을 줄인다 (피치 흔들림도 크게)
                    Sfx.Play(Random.value < 0.5f ? "pick_hit" : "pick_hit_b", 1f, 0.08f);
                }
            }
            else Sfx.Play("pick_miss", 0.7f);
        }
        else if (k < 0.5f)
        {
            swingHit = false;
        }
    }

    // 가만히 서서 길게 누르면 채굴된다. 화물칸이 차면 멈춘다.
    void UpdateMining(float dt)
    {
        // 걸어 다니면서도 채굴된다. 자원 옆을 벗어나면 진행도가 천천히 줄어든다.
        var target = TargetDeposit();
        if (target == null || !MineHeld)
        {
            if (target != null) target.progress = Mathf.Max(0, target.progress - dt * 0.5f);
            return;
        }

        if (state.CargoTotal >= state.CargoCap)
        {
            if (!cargoFullWarned) { Sfx.Play("cargo_full"); HbUiKit.HbAchievements.Add(AchFullCargo); }   // 가득 찬 순간 한 번만
            cargoFullWarned = true;
            HbCargoBlocked();   // 새 UI: 화물 패널이 튕긴다 (HbStaging.cs)
            ShowFeedback(HbCargoFullMsg(state.IsBaseBuilt(planetIndex)));   // "화물칸이 가득 찼습니다. 기지로 돌아가 F로 제출하세요" (키 이름은 HbInput.cs)
            return;
        }
        cargoFullWarned = false;

        // 단계가 뒤로 갈수록 광석이 단단해서 같은 채굴 속도라도 오래 걸린다
        hbDirectTarget = target;   // 새 UI: 직접 캐던 광물이 깨지는 순간만 '마지막 타격'으로 친다 (광역 채굴로 함께 캐진 것은 조용히)
        MineStep(target, dt);
        hbDirectTarget = null;
        // 광역 채굴 버프: 범위 안의 다른 광물도 함께 캐진다
        if (AreaBuffActive)
        {
            areaTargets.Clear();
            foreach (var d in deposits)
                if (d != target && d.scanned && d.t != null && Dist(probe.position, d.pos) <= state.AreaRadius) areaTargets.Add(d);   // 스캔하지 않은(보이지 않는) 광물은 캐지 않는다
            foreach (var d in areaTargets)
            {
                if (state.CargoTotal >= state.CargoCap) break;
                MineStep(d, dt);
            }
        }
    }

    void MineStep(Deposit target, float dt)
    {
        target.progress += dt / (state.MineTime * OreHardness[Mathf.Clamp(target.ore, 0, OreHardness.Length - 1)]
                                 * Balance.RunHardnessAt(state.Data.expedition));
        // 캘수록 광물이 조금씩 줄어든다 (진행이 눈에 보이게)
        if (target.revealT < 0f && target.t != null && !HbSquashing(target))   // 새 UI: 타격으로 찌그러지는 0.12초 동안은 건드리지 않는다
            target.t.localScale = target.baseScale * (1f - 0.35f * Mathf.Clamp01(target.progress));
        if (target.progress >= 1f) Harvest(target);
    }

    void Harvest(Deposit d)
    {
        // 채굴량: 회차 기본 양 × (1 + 채굴 팔) × 채집 증폭 %. 화물칸이 차서 남겨 둔 광물이면 남은 양만
        double amount = d.remain > 0 ? d.remain : state.DepositAmount;
        // 화물칸에 다 들어가지 않으면 들어가는 만큼만 싣고 나머지는 광물에 남긴다.
        // 화물칸 용량이 실제 상한이라 HUD에 용량을 넘긴 숫자가 보이지 않는다.
        // (화물·용량·채굴량은 모두 정수라 빈자리가 있으면 1 이상이다)
        double room = System.Math.Floor(state.CargoCap - state.CargoTotal);
        if (room >= 1 && room < amount) { HarvestPart(d, room, amount); return; }
        state.AddCargo(d.ore, amount);
        state.AddMined(d.ore, amount);

        // 채굴한 매장지는 사라졌다가 Balance.DepositRegrowSeconds초 뒤 같은 자리에 다시 자란다 (인크리멘탈)
        state.MarkHarvested(d.index);
        ScheduleRegrow(d.index);
        deposits.Remove(d);
        // 광물이 채굴자 쪽으로 빨려 드는 빛줄기 (0.35초)
        if (probe != null)
        {
            var sg = new GameObject("Suck");
            var slr = sg.AddComponent<LineRenderer>();
            slr.useWorldSpace = true;
            slr.positionCount = 2;
            slr.sharedMaterial = BeamMat;   // Flow 빛줄기 텍스처 (없으면 LineMat)
            slr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            slr.SetPosition(0, d.pos + Vector3.up * 0.5f);
            slr.SetPosition(1, probe.position + Vector3.up * 0.6f);
            slr.startWidth = 0.14f;
            slr.endWidth = 0.02f;
            Color sc = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
            slr.startColor = new Color(sc.r, sc.g, sc.b, 0.9f);
            slr.endColor = new Color(sc.r, sc.g, sc.b, 0f);
            Destroy(sg, 0.35f);
        }
        SpawnOreShatter(d);   // 매장지가 부서지는 연출 (모델을 지우기 전에 재질과 크기를 읽는다)
        if (d.t != null) Destroy(d.t.gameObject);
        SaveSoon();
        Sfx.Harvest(d.ore);
        // 새 UI: 광물 위의 "+N"과 화물칸으로 날아가는 아이콘이 알림 카드를 대신한다 (수치를 올린 뒤에 부른다, HbStaging.cs)
        if (!HbHarvested(d, amount)) ShowFeedback("+" + Balance.Format(amount) + " " + Balance.OreName[d.ore] + " (화물)");
    }

    // 화물칸에 들어가는 만큼만 캔다 (Harvest). 광물은 남은 양만큼 작아져 그 자리에 남고, 다음에 캐면 남은 양만 나온다.
    // 채굴 기록(사라졌다 다시 자람)에는 남기지 않는다: 다 캐야 사라진다
    void HarvestPart(Deposit d, double take, double whole)
    {
        state.AddCargo(d.ore, take);
        state.AddMined(d.ore, take);
        d.remain = whole - take;
        d.progress = 0f;
        // MineStep이 baseScale을 기준으로 크기를 줄이므로 기준 크기를 줄여 둔다 (남은 양이 적을수록 작게)
        float left = Mathf.Clamp01((float)(d.remain / System.Math.Max(1.0, whole)));
        d.baseScale *= Mathf.Lerp(0.6f, 1f, left);
        if (d.t != null && d.revealT < 0f) d.t.localScale = d.baseScale;
        SaveSoon();
        Sfx.Harvest(d.ore);
        string note = "화물칸이 가득 차 " + Balance.OreName[d.ore] + " " + Balance.Format(d.remain) + "개는 광물에 남겨 두었습니다";
        if (!HbHarvested(d, take)) note = "+" + Balance.Format(take) + " " + Balance.OreName[d.ore] + " (화물)  ·  " + note;
        ShowFeedback(note);
        GameLog.Write("화물칸 가득: " + Balance.OreName[d.ore] + " " + take + " 싣고 " + d.remain + " 남김");
    }

    // 스캔된 광물의 빛: 광물 색으로 은은하게 빛난다. 스캔 때 켜고, 채굴하면 광물과 함께 사라진다.
    void EnsureDepositGlow(Deposit d, bool on)
    {
        if (!on)
        {
            d.glowWanted = false;
            if (d.glow != null) d.glow.enabled = false;
            return;
        }
        if (d.glow == null && d.t != null)
        {
            var go = new GameObject("DepositGlow");
            go.transform.SetParent(d.t, false);
            // 자식은 광물의 크기 배율을 받으므로 높이를 역으로 보정해 광물 위쪽 약 0.6m에 둔다
            go.transform.localPosition = Vector3.up * (0.6f / Mathf.Max(0.01f, d.baseScale.y));
            d.glow = go.AddComponent<Light>();
            d.glow.type = LightType.Point;
            d.glow.color = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
            d.glow.range = 5.5f;
            d.glow.intensity = 1.7f * OreGlowScale[Mathf.Clamp(d.ore, 0, OreGlowScale.Length - 1)];
            d.glow.shadows = LightShadows.None;
        }
        d.glowWanted = true;
        if (d.glow != null) d.glow.enabled = true;   // LimitOreLights가 가까운 3개만 남긴다
    }

    // 실시간 조명은 비싸다: 플레이어에게 가장 가까운 광물 3개만 켜고 나머지는 발광 재질로만 빛난다
    // 가까운 순으로 정렬한 뒤 그 앞의 3개를 켠다 (생성 순서대로 켜면 멀리 있는 광물이 켜진다).
    // 매 프레임 리스트·람다를 새로 만들지 않고 가장 가까운 3개만 골라 켠다.
    readonly Deposit[] oreLightPick = new Deposit[3];

    void LimitOreLights()
    {
        if (probe == null) return;
        Vector3 pp = probe.position;
        float d0 = float.MaxValue, d1 = float.MaxValue, d2 = float.MaxValue;
        oreLightPick[0] = oreLightPick[1] = oreLightPick[2] = null;
        foreach (var d in deposits)
        {
            if (d.glow == null || !d.glowWanted) continue;
            float s = (d.pos - pp).sqrMagnitude;
            if (s < d0) { d2 = d1; oreLightPick[2] = oreLightPick[1]; d1 = d0; oreLightPick[1] = oreLightPick[0]; d0 = s; oreLightPick[0] = d; }
            else if (s < d1) { d2 = d1; oreLightPick[2] = oreLightPick[1]; d1 = s; oreLightPick[1] = d; }
            else if (s < d2) { d2 = s; oreLightPick[2] = d; }
        }
        foreach (var d in deposits)
        {
            if (d.glow == null) continue;
            bool on = d == oreLightPick[0] || d == oreLightPick[1] || d == oreLightPick[2];
            if (d.glow.enabled != on) d.glow.enabled = on;
        }
    }

    // 광석별 발광 세기 (파랑, 금빛, 보라, 용암). 밝은 색(금빛·용암)은 같은 세기에서 훨씬 눈부셔 보여 낮춘다
    static readonly float[] OreGlowScale = { 1f, 0.55f, 0.85f, 0.6f };

    // 빛이 천천히 숨 쉬듯 밝기가 바뀐다 (광물마다 박자가 조금씩 다르다)
    void PulseDepositGlow()
    {
        bool hasCam = cam != null;
        Vector3 cp = hasCam ? cam.transform.position : Vector3.zero;
        foreach (var d in deposits)
        {
            if (d.glow == null || !d.glow.enabled) continue;
            float s = OreGlowScale[Mathf.Clamp(d.ore, 0, OreGlowScale.Length - 1)];
            // 바로 곁(채굴 거리)에서는 빛을 절반 가까이로 줄인다: 광물이 화면을 채울 때 0.6m 위의 빛이 광물을 하얗게 태웠다
            // (크리스탈 행성은 빛을 1.6배로 키워서 더 심하다)
            float near = hasCam ? Mathf.Lerp(0.45f, 1f, NearFade(d.pos, cp, 1.5f, 6f)) : 1f;
            d.glow.intensity = (1.7f + 0.35f * Mathf.Sin(Time.time * 2.5f + d.index)) * s * (planetIndex == 2 ? CrystalOreGlowBoost : 1f) * near;
        }
    }

    void ShowDeposit(Deposit d, bool on)
    {
        EnsureDepositGlow(d, on);
        if (d.renderers == null) return;
        foreach (var r in d.renderers)
        {
            if (r != null) r.enabled = on;
        }
        // 스캔으로 찾은 광물 위에 빛 기둥: 멀리서도, 같은 색 땅 위에서도 위치가 보인다
        if (on && d.t != null && d.beam == null)
        {
            d.beam = MakeBeamLine(d.t, "Beam");
            d.core = MakeBeamLine(d.t, "BeamCore");
            UpdateBeam(d);
        }
    }

    LineRenderer MakeBeamLine(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.sharedMaterial = BeamMat;   // Flow 빛 기둥 텍스처를 빛처럼 더해 그린다 (없으면 LineMat 단색)
        lr.textureMode = LineTextureMode.Stretch;   // 텍스처 아래→위가 기둥 밑동→꼭대기
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    // 빛 기둥 연출: 발견 순간 0.35초 동안 하늘로 높이 솟구쳤다가(굵고 밝게), 1.5초에 걸쳐 은은한 기둥으로 가라앉는다
    const float BeamRise = 0.35f, BeamSettle = 1.5f;
    // 카메라와 이 거리(m, 수평) 안이면 빛 기둥과 광물 빛이 줄어든다: BeamFadeNear 안쪽은 기둥이 다 걷힌다 (채굴 거리 2.4m)
    const float BeamFadeNear = 3f, BeamFadeFar = 8f;

    // 0 (카메라 바로 곁) ~ 1 (BeamFadeFar 밖)
    static float NearFade(Vector3 a, Vector3 b, float near, float far)
    {
        float dx = a.x - b.x, dz = a.z - b.z, s = dx * dx + dz * dz;
        if (s >= far * far) return 1f;
        float k = Mathf.Clamp01((Mathf.Sqrt(s) - near) / (far - near));
        return k * k * (3f - 2f * k);
    }

    float BeamNearFade(Deposit d, Vector3 camPos) => NearFade(d.pos, camPos, BeamFadeNear, BeamFadeFar);
    void UpdateBeam(Deposit d, float pulseOverride = -1f)
    {
        if (d.beam == null) return;
        float a = d.beamAge;
        float h, w, alpha;
        if (a < BeamRise)
        {
            float k = a / BeamRise;
            h = Mathf.Lerp(0.5f, 14f, 1f - (1f - k) * (1f - k));
            w = 0.6f;
            alpha = 1f;
        }
        else
        {
            float k = Mathf.Clamp01((a - BeamRise) / BeamSettle);
            float e = k * k * (3f - 2f * k);
            float pulse = pulseOverride >= 0f ? pulseOverride : 1f + 0.08f * Mathf.Sin(Time.time * 2.2f + d.index);
            h = Mathf.Lerp(14f, 7f, e);   // 얇은 실선으로 보이지 않게 높이를 줄인다
            w = Mathf.Lerp(0.6f, 0.35f, e) * pulse;   // 폭은 조금 키운다
            alpha = Mathf.Lerp(1f, 0.7f, e);
        }
        alpha *= d.beamFade;   // 바로 옆에서는 기둥이 걷힌다 (UpdateBeams)
        Color c = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
        Vector3 b0 = d.pos + Vector3.up * 0.2f, b1 = d.pos + Vector3.up * h;
        // Flow 기둥 텍스처는 빛이 가운데 1/3에 모이고 양옆이 번짐이므로, 단색일 때와 같은 굵기로 보이게 2.2배 넓힌다
        if (d.beam.sharedMaterial != LineMat) w *= 2.2f;
        d.beam.SetPosition(0, b0);
        d.beam.SetPosition(1, b1);
        d.beam.startWidth = w;
        d.beam.endWidth = w * 0.3f;
        d.beam.startColor = new Color(c.r, c.g, c.b, alpha * 0.75f);
        d.beam.endColor = new Color(c.r, c.g, c.b, 0f);
        if (d.core != null)
        {
            Color white = Color.Lerp(c, Color.white, 0.75f);
            d.core.SetPosition(0, b0);
            d.core.SetPosition(1, d.pos + Vector3.up * (h * 0.8f));
            d.core.startWidth = w * 0.35f;
            d.core.endWidth = w * 0.08f;
            d.core.startColor = new Color(white.r, white.g, white.b, alpha);
            d.core.endColor = new Color(white.r, white.g, white.b, 0f);
        }
    }

    // 스캔한 광물이 수백 개가 되면 매 프레임 빛기둥마다 위치·폭·색 12번씩 다시 쓰던 것이 컸다.
    // 다 솟은 기둥(1.85초 뒤)은 모양이 그대로이고 폭만 숨 쉬듯 바뀌므로, 한 번 그린 뒤로는 폭 배율만 바꾼다 (보이는 모습은 같다)
    void UpdateBeams(float dt)
    {
        float now = Time.time;
        bool hasCam = cam != null;
        Vector3 cp = hasCam ? cam.transform.position : Vector3.zero;
        foreach (var d in deposits)
        {
            if (d.beam == null) continue;
            // 카메라 곁의 기둥은 걷는다: 캐는 동안 굵은 빛 띠가 화면 가운데를 가리고 하얗게 날리지 않게.
            // 모양을 다시 쓰는 것은 걷히는 정도가 바뀐 기둥뿐이다 (멀리 있는 기둥은 그대로 1)
            float fade = hasCam ? BeamNearFade(d, cp) : 1f;
            bool fadeChanged = Mathf.Abs(fade - d.beamFade) > 0.02f || (fade != d.beamFade && (fade <= 0f || fade >= 1f));
            if (fadeChanged) d.beamFade = fade;
            if (!d.beamSettled)
            {
                d.beamAge += dt;
                if (d.beamAge < BeamRise + BeamSettle)
                {
                    d.beam.widthMultiplier = 1f;
                    if (d.core != null) d.core.widthMultiplier = 1f;
                    UpdateBeam(d);
                    continue;
                }
                d.beamSettled = true;
                UpdateBeam(d, 1f);
            }
            else if (fadeChanged) UpdateBeam(d, 1f);
            float pulse = 1f + 0.08f * Mathf.Sin(now * 2.2f + d.index);
            d.beam.widthMultiplier = pulse;
            if (d.core != null) d.core.widthMultiplier = pulse;
        }
    }

    // 광물 재질에 자체 발광을 켠다 (템플릿 재질을 모든 매장지가 같이 쓰므로 한 번만)
    void SetupOreGlow(int ore, GameObject template)
    {
        var list = new List<Material>();
        foreach (var r in template.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var m in r.sharedMaterials)
            {
                // Standard는 _EmissionColor, glTFast 셰이더는 emissiveFactor를 쓴다
                if (m == null || list.Contains(m) || !(m.HasProperty("_EmissionColor") || m.HasProperty("emissiveFactor"))) continue;
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                list.Add(m);
            }
        }
        oreMats[ore] = list;
    }

    // 광물이 천천히 숨 쉬듯 빛난다
    void UpdateOreGlow()
    {
        // 0.9±0.35였을 때 금빛·용암 광석은 원래 밝은 색이라 모델 전체가 하얗게 타 보였다: 전체를 낮추고 광석별로 더 맞춘다
        float k = 0.62f + 0.2f * Mathf.Sin(Time.time * 2.2f);
        foreach (var kv in oreMats)
        {
            int o = Mathf.Clamp(kv.Key, 0, OreGlow.Length - 1);
            Color c = OreGlow[o] * (k * OreGlowScale[o] * (planetIndex == 2 ? CrystalOreGlowBoost : 1f));
            foreach (var m in kv.Value)
            {
                if (m == null) continue;
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", c);
                if (m.HasProperty("emissiveFactor")) m.SetColor("emissiveFactor", c);
            }
        }
    }

    // 기지 강화 축포: 기지 지붕에서 여러 색 불꽃이 하늘로 터져 오르고 천천히 떨어진다 (파티클 하나를 재사용)
    ParticleSystem evolveBurst;
    Light evolveLight;

    void EvolveBurst(int count)
    {
        if (evolveBurst == null)
        {
            var go = new GameObject("EvolveBurst");
            evolveBurst = go.AddComponent<ParticleSystem>();
            evolveBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = evolveBurst.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 17f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.gravityModifier = 0.6f;
            main.maxParticles = 800;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.85f, 0.3f), 0f), new GradientColorKey(new Color(0.4f, 0.9f, 1f), 0.33f),
                              new GradientColorKey(new Color(1f, 0.45f, 0.75f), 0.66f), new GradientColorKey(new Color(0.75f, 0.5f, 1f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            var sc = new ParticleSystem.MinMaxGradient(g);
            sc.mode = ParticleSystemGradientMode.RandomColor;
            main.startColor = sc;
            var emission = evolveBurst.emission;
            emission.enabled = false;
            var shape = evolveBurst.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 38f;
            shape.radius = 1.5f;
            var col = evolveBurst.colorOverLifetime;
            col.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = fade;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = SparkMat();
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        float roof = BaseTierDiameter[ClampTier(state.VisualTier(planetIndex))] * 0.55f;
        evolveBurst.transform.position = BaseOrigin + Vector3.up * roof;
        evolveBurst.transform.rotation = Quaternion.LookRotation(Vector3.up);   // 원뿔이 하늘을 향한다
        evolveBurst.Emit(count);
    }

    // 새 모습이 나타나는 순간의 섬광: 기지 위에 밝은 빛이 번쩍이고 금방 사그라든다
    void EvolveFlash()
    {
        if (evolveLight == null)
        {
            var go = new GameObject("EvolveFlash");
            evolveLight = go.AddComponent<Light>();
            evolveLight.type = LightType.Point;
            evolveLight.color = new Color(1f, 0.88f, 0.55f);
            evolveLight.range = 35f;
            evolveLight.shadows = LightShadows.None;
        }
        evolveLight.transform.position = BaseOrigin + Vector3.up * 6f;
        evolveLight.intensity = 7f;
        evolveLight.enabled = true;
    }

    void UpdateEvolveFlash(float dt)
    {
        if (evolveLight == null || !evolveLight.enabled) return;
        evolveLight.intensity = Mathf.MoveTowards(evolveLight.intensity, 0f, dt * 7f);
        if (evolveLight.intensity <= 0f) evolveLight.enabled = false;
    }

    // 곡갱이 타격 불꽃: 파티클 하나를 재사용해 맞은 자리에서 터뜨린다
    void SpawnSparks(Deposit d)
    {
        if (sparks == null)
        {
            var go = new GameObject("Sparks");
            sparks = go.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparks.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.gravityModifier = 1.2f;
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = sparks.emission;
            emission.enabled = false;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.15f;
            var col = sparks.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            // 색은 광물 색(시작 색)을 그대로 두고 흐려지기만 한다. 흰색으로 바꾸면 어느 광물이든 하얗게 번쩍인다
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0.45f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = SparkMat();
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Vector3 toCam = (cam.transform.position - d.pos);
        toCam.y = 0f;
        sparks.transform.position = d.pos + Vector3.up * 0.6f + toCam.normalized * (UseNewUi ? HbSparkTowardCam : 0.4f);
        sparks.transform.rotation = Quaternion.LookRotation(Vector3.up);
        var mainM = sparks.main;
        Color oc = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
        // 캐는 광물 색의 반투명 불꽃 (흰색이 섞이면 너무 밝았다)
        mainM.startColor = new ParticleSystem.MinMaxGradient(new Color(oc.r, oc.g, oc.b, 0.85f), Color.Lerp(oc, Color.white, 0.15f) * new Color(1f, 1f, 1f, 0.7f));
        // 새 UI: 가까이서 캘 때 불꽃이 카메라를 덮지 않게 카메라 반대쪽 위로 튀게 하고 수를 줄인다 (HbStaging.cs)
        sparks.Emit(HbDebrisAim(sparks, d.pos, 18));
    }

    // 신호 수신기: 신호 범위 안의 가장 가까운 미발견 자원의 방향과 거리
    string SignalText()
    {
        return AreaBuffText();
    }

    // ---------- 행성 생성 ----------

    // 매장지: 바위 근처에 놓는다. 이미 채굴한 매장지는 만들지 않는다 (위치 순서는 그대로 유지).
    // 첫 행성은 착륙 지점 가까이에 튜토리얼 광물 6개를 고정 배치한다 (첫 스캔이 헛방이 되지 않게)
    // 착륙 지점(x = LandingX)에서 첫 스캔 반경(8m) 안에 닿도록 기지 가까이(9~11m)에 둔다. extra는 막힐 때 바깥으로 미는 거리.
    Vector3 TutorialPoint(int i, float extra = 0f)
    {
        // 착륙 지점 둘레(약 3.5~5.5m)에 부채꼴로 놓는다: 첫 스캔 반경 안에 확실히 들고, 기지(반경 ~6.5m)와도 겹치지 않는다
        float lx = BaseMaxR(0) + 2.5f;   // 첫 행성의 착륙 지점 x (LandingX와 같은 값)
        float[] degs = { -60f, -20f, 20f, 60f, -100f, 100f };
        float a = degs[i % degs.Length] * Mathf.Deg2Rad;
        float r = 3.5f + (i / degs.Length) * 2f + extra;
        float x = lx + Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
        return new Vector3(x, SurfaceY(x, z), z);
    }

    void SpawnPlanetDeposits(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        int offset = Balance.DepositOffset(p);
        depositHome.Clear();
        for (int i = 0; i < def.deposits; i++)
        {
            // 행성 0은 튜토리얼 6개, 행성 1~3은 착륙 지점 근처 4개를 고정 배치한다 (기지 건설용 광석을 첫 탐색 없이 얻게)
            int tutorialCount = p == 0 ? 6 : 4;
            Vector3 pos = i < tutorialCount ? TutorialPoint(i) : NearRockPoint(rng, def, rockPos);
            // 튜토리얼 광물은 막히면 링 안에서 바깥으로 밀어 둔다 (무작위로 멀리 보내지 않는다)
            if (i < tutorialCount)
                for (int k = 1; k <= 6 && !ClearOfObstacles(pos); k++) pos = TutorialPoint(i, k * 0.8f);
            // 바위·소품 안에 묻히지 않도록 다른 위치를 다시 뽑는다
            for (int retry = 0; retry < 30 && !ClearOfObstacles(pos); retry++)
                pos = NearRockPoint(rng, def, rockPos);
            float rot = (float)(rng.NextDouble() * 360.0);
            int index = offset + i;
            // 막힌 자리는 버리지 않고 가까운 빈자리로 옮긴다 (버리면 행성 0에서 220개 중 47개가 사라져 자원이 모자랐다)
            if (!ClearOfObstacles(pos)) pos = FindFreeDepositSpot(pos, def.half - 5f);
            if (!ClearOfObstacles(pos)) continue;   // 그래도 없으면 이 매장지만 놓지 않는다 (오브젝트 안에 생기지 않게)
            depositHome[index] = (pos, rot);        // 캔 뒤 다시 자랄 자리 (Prestige.cs)
            if (state.IsHarvested(index)) continue;
            SpawnDepositObject(def, index, pos, rot);
        }
        // 진단용: 이 행성에 실제로 놓인 매장지 수 (정의 수보다 적으면 장애물 때문에 빠진 것이다)
        int placed = 0;
        foreach (var dep in deposits) if (dep.ore == def.ore) placed++;
        GameLog.Write("매장지 배치: " + def.name + " 정의 " + def.deposits + "개 → 실제 " + placed + "개");
    }

    // 매장지 하나를 만든다 (행성 생성 때와, 캔 매장지가 다시 자랄 때 쓴다)
    void SpawnDepositObject(Balance.PlanetDef def, int index, Vector3 pos, float rot)
    {
        {
            GameObject go;
            int run = Mathf.Clamp(state.Data.expedition, 1, 4);
            var runTpl = def.ore >= 0 && def.ore < 4 ? oreRunTemplates[def.ore, run - 1] : null;
            if (runTpl != null)
            {
                go = Instantiate(runTpl);
                go.SetActive(true);
                go.transform.position = pos;
                go.transform.rotation = Quaternion.Euler(0, rot, 0);
            }
            else if (oreTemplates.TryGetValue(def.ore, out var template) && template != null)
            {
                go = Instantiate(template);
                go.SetActive(true);
                go.transform.position = pos;
                go.transform.rotation = Quaternion.Euler(0, rot, 0);
                go.transform.localScale *= Balance.OreSize(def.ore, run) / 1.8f;   // 회차별 모델이 없으면 크기만 맞춘다
            }
            else
            {
                Color c = def.ore == 0 ? new Color(0.3f, 0.7f, 1f) : def.ore == 1 ? new Color(1f, 0.8f, 0.3f) : new Color(0.8f, 0.4f, 1f);
                go = MakePrim(PrimitiveType.Cube, null, pos, Vector3.one * 0.9f, c, Quaternion.Euler(rot * 0.5f, rot, 0));
            }
            go.transform.SetParent(planetRoot, true);
            // 자원의 가장 낮은 점을 땅에 맞춘 뒤, 모델 높이에 비례해 살짝만 묻는다
            //   (높이와 상관없이 깊게 묻으면 낮고 작은 1회차 광물은 절반 넘게 땅에 박힌다)
            PlaceBottomOnGround(go, pos.x, pos.z, 0f);
            {
                int set = runTpl != null ? (run <= 1 ? 0 : run == 2 ? 1 : 2) : 1;
                float frac = OreSinkFrac[Mathf.Clamp(def.ore, 0, 3), set] + 0.08f;
                var rsOre = go.GetComponentsInChildren<Renderer>();
                if (rsOre.Length > 0)
                {
                    Bounds ob = rsOre[0].bounds;
                    foreach (var r in rsOre) ob.Encapsulate(r.bounds);
                    go.transform.position += Vector3.down * (ob.size.y * frac);
                }
            }

            var d = new Deposit { ore = def.ore, pos = go.transform.position, index = index, t = go.transform, baseScale = go.transform.localScale, renderers = go.GetComponentsInChildren<Renderer>() };
            // 이미 스캔해서 드러난 자원은 계속 보인다. 아니면 스캔 전까지 숨김.
            d.scanned = state.IsScanned(index);
            ShowDeposit(d, d.scanned);
            deposits.Add(d);
        }
    }

    // 바위·소품이 차지하는 영역 (지면 기준 XZ 판정에 쓴다)
    readonly List<Bounds> obstacles = new List<Bounds>();

    void AddObstacle(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        obstacles.Add(b);
    }

    const float BlockProbeR = 0.4f;    // 탐사선 반경 여유
    const float BlockShrink = 0.7f;    // 바위 모양은 상자보다 작으니 상자 범위를 70%로 줄여 판정한다

    // 탐사선이 들어갈 수 없는 곳인지 (탐사선 반경 1.2m 여유). 세운 기지 중심도 막는다.
    bool Blocked(float x, float z)
    {
        if (BlockedByBaseOrParked(x, z)) return true;
        foreach (var b in obstacles)
            if (ObstacleBlocks(b, x, z)) return true;
        return false;
    }

    // 장애물 목록 밖의 두 가지: 기지 몸체와 세워 둔 탐사선
    bool BlockedByBaseOrParked(float x, float z)
    {
        if (BaseBodyBlocks(x, z, BlockProbeR)) return true;   // 기지 몸체: 원(업그레이드로 커지면 같이 커진다) + 모델 발자국 (BaseFootprint.cs)
        // 세워 둔 탐사선은 상자를 줄이지 않는다: 70%로 줄이면 날개·안테나 안으로 걸어 들어가 카메라가 모델 속에 묻혔다
        return parkedProbe != null && Mathf.Abs(x - parkedBounds.center.x) < parkedBounds.extents.x * 0.9f + BlockProbeR
            && Mathf.Abs(z - parkedBounds.center.z) < parkedBounds.extents.z * 0.9f + BlockProbeR;
    }

    // 바위·소품 하나(상자)가 이 자리를 막는지
    static bool ObstacleBlocks(Bounds b, float x, float z) =>
        Mathf.Abs(x - b.center.x) < b.extents.x * BlockShrink + BlockProbeR && Mathf.Abs(z - b.center.z) < b.extents.z * BlockShrink + BlockProbeR;

    // 매장지가 어떤 바위·소품과도 겹치지 않는지 (여유 1.5m)
    bool ClearOfObstacles(Vector3 p)
    {
        foreach (var b in obstacles)
        {
            if (Mathf.Abs(p.x - b.center.x) < b.extents.x + 1.5f && Mathf.Abs(p.z - b.center.z) < b.extents.z + 1.5f)
                return false;
        }
        return true;
    }

    // 막힌 매장지 자리에서 바깥으로 나선형으로 찾아 장애물이 없는 땅 지점을 고른다 (기지 안과 행성 가장자리는 제외)
    Vector3 FindFreeDepositSpot(Vector3 from, float maxR)
    {
        for (float r = 1.5f; r <= 30f; r += 1.5f)
        {
            for (int a = 0; a < 16; a++)
            {
                float ang = a * Mathf.PI / 8f + r;   // 반지름마다 조금씩 다른 각도에서 시작
                float x = from.x + Mathf.Cos(ang) * r, z = from.z + Mathf.Sin(ang) * r;
                if (Mathf.Sqrt(x * x + z * z) < DepositMinR || Mathf.Sqrt(x * x + z * z) > maxR) continue;
                var c = new Vector3(x, SurfaceY(x, z), z);
                if (ClearOfObstacles(c)) return c;
            }
        }
        return from;   // 못 찾으면 원래 자리 (호출한 쪽이 다시 검사한다)
    }

    // 다 큰 기지 안에 광물이 생기지 않게. 큰 기지는 네모나서 대각선 쪽 모서리가 반경의 약 1.3배(9.5m)까지 나온다 (BaseFootprint.cs)
    float DepositMinR => BaseMaxR(planetIndex) * 1.32f + 0.6f;

    // 바위 주변 2.5~8.5 거리의 땅 지점. 기지 근처는 피한다.
    Vector3 NearRockPoint(System.Random rng, Balance.PlanetDef def, List<Vector3> rockPos)
    {
        float maxR = def.half - 3f;
        if (rockPos.Count == 0) return SeededGroundPoint(rng, maxR, DepositMinR);

        for (int attempt = 0; attempt < 40; attempt++)
        {
            Vector3 anchor = rockPos[rng.Next(rockPos.Count)];
            // 바깥쪽일수록 많이 뽑는다: 중심 근처 앵커는 35%만 채택, 가장자리 앵커는 항상 채택
            float anchorR = Mathf.Sqrt(anchor.x * anchor.x + anchor.z * anchor.z) / maxR;
            if (rng.NextDouble() > 0.35 + 0.65 * Mathf.Clamp01(anchorR)) continue;
            float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float dist = (float)(2.5 + rng.NextDouble() * 6.0);
            float x = anchor.x + Mathf.Cos(ang) * dist;
            float z = anchor.z + Mathf.Sin(ang) * dist;
            float r = Mathf.Sqrt(x * x + z * z);
            if (r > maxR)
            {
                x *= maxR / r;
                z *= maxR / r;
            }
            if (Mathf.Sqrt(x * x + z * z) < DepositMinR) continue;
            return new Vector3(x, SurfaceY(x, z), z);
        }
        return SeededGroundPoint(rng, maxR, DepositMinR);
    }

    // 바위: 고정 시드로 배치한다. 위치를 rockPos에 모아 매장지가 근처에 놓이게 한다.
    // 작은 바위: 행성별로 만든 작은 바위 3D 모델을 흩뿌린다. 모델이 없으면 아무것도 놓지 않는다.
    void SpawnPlanetRocks(Balance.PlanetDef def, int p, System.Random rng, List<Vector3> rockPos)
    {
        MakeClusterCenters(def, rng);   // 바위 템플릿이 없어도 장식이 쓸 군집 중심은 항상 새로 만든다
        var t = rockTemplates[p];
        if (t == null) return;
        int count = def.rocks;   // 개수는 줄이고 군집(3~6곳)으로 모아 뭉친 덩어리 사이에 빈 땅을 남긴다
        for (int i = 0; i < count; i++)
        {
            Vector3 pos = ClusterPoint(rng, 16f, def.half - 1f, 12f);   // 착륙 지점(기지·탐사선) 주변은 비운다
            float rot = (float)(rng.NextDouble() * 360.0);
            float s = (float)(0.6 + rng.NextDouble() * 0.8);   // 기본 크기의 60~140%
            var go = Instantiate(t);
            go.SetActive(true);
            go.transform.SetParent(planetRoot, false);
            go.transform.localScale = t.transform.localScale * s;
            go.transform.rotation = Quaternion.Euler(0, rot, 0);
            PlaceBottomOnGround(go, pos.x, pos.z, SinkDepth);
            AddObstacle(go);
            rockPos.Add(pos);
        }
    }

    // 군집 중심: 기지에서 32m 밖에 3~6곳. 중심끼리 28m 이상 띄워 군집 사이에 빈 땅이 남게 한다.
    readonly List<Vector2> clusterCenters = new List<Vector2>();

    void MakeClusterCenters(Balance.PlanetDef def, System.Random rng)
    {
        clusterCenters.Clear();
        int want = 3 + rng.Next(4);
        for (int i = 0; i < want; i++)
        {
            Vector2 best = Vector2.zero;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                Vector3 c = SeededGroundPoint(rng, def.half - 25f, 32f);
                best = new Vector2(c.x, c.z);
                bool far = true;
                foreach (var o in clusterCenters)
                    if (Vector2.Distance(o, best) < 28f) { far = false; break; }
                if (far) break;
            }
            clusterCenters.Add(best);
        }
    }

    // 군집 중심 주변의 땅 지점 (원 안 균등). 맵 반경·최소 반경 밖이면 다시 뽑는다.
    Vector3 ClusterPoint(System.Random rng, float spread, float maxR, float minR)
    {
        if (clusterCenters.Count == 0) return SeededGroundPoint(rng, maxR, minR);
        Vector2 c = clusterCenters[rng.Next(clusterCenters.Count)];
        for (int attempt = 0; attempt < 30; attempt++)
        {
            float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float d = spread * Mathf.Sqrt((float)rng.NextDouble());
            float x = c.x + Mathf.Cos(a) * d, z = c.y + Mathf.Sin(a) * d;
            float r = Mathf.Sqrt(x * x + z * z);
            if (r > maxR || r < minR) continue;
            return new Vector3(x, SurfaceY(x, z), z);
        }
        return SeededGroundPoint(rng, maxR, minR);
    }

    // 땅 위의 지점 (원형 땅 안, minR 바깥). 높이는 표면에 맞춘다. rng로 뽑아 고정 시드를 쓴다.
    Vector3 SeededGroundPoint(System.Random rng, float maxR, float minR)
    {
        float angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
        float r = Mathf.Sqrt(Mathf.Lerp(minR * minR, maxR * maxR, (float)rng.NextDouble()));
        float x = Mathf.Cos(angle) * r;
        float z = Mathf.Sin(angle) * r;
        return new Vector3(x, SurfaceY(x, z), z);
    }

    // ---------- 리소스 로드 ----------

    // 에셋 하나를 읽을 때마다 로딩 진행도를 올린다 (타이틀 화면의 로딩 바)
    async Task<GameObject> LoadGlbTemplate(string relative, float targetSize)
    {
        var t = await LoadGlbTemplateRaw(relative, targetSize);
        loadDone++;
        return t;
    }

    readonly Dictionary<string, GltfImport> oreGltfCache = new Dictionary<string, GltfImport>();

    async Task<GameObject> LoadGlbTemplateRaw(string relative, float targetSize)
    {
        try
        {
            string path = Path.Combine(Application.streamingAssetsPath, relative);
            if (!File.Exists(path)) return null;

            // 광물 모델은 같은 파일을 회차별로 다시 쓴다 (2회차 = 기본 광물, 3·4회차 = 같은 r2 파일).
            // 쓸 때마다 새로 불러오면 같은 텍스처가 그래픽 메모리에 두 벌씩 올라간다 (약 140MB): 불러온 것을 다시 쓴다
            bool share = relative.StartsWith("Models/ore_");
            GltfImport gltf = null;
            bool reused = share && oreGltfCache.TryGetValue(relative, out gltf);
            if (!reused)
            {
                gltf = new GltfImport();
                if (!await gltf.Load(new System.Uri(path).AbsoluteUri)) return null;
                if (share) oreGltfCache[relative] = gltf;
            }

            var root = new GameObject("Template:" + Path.GetFileNameWithoutExtension(path));
            root.transform.position = new Vector3(0, -500, 0); // 화면 밖에서 준비
            if (!await gltf.InstantiateMainSceneAsync(root.transform))
            {
                Destroy(root);
                return null;
            }

            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) { Destroy(root); return null; }
            // 다시 쓴 모델: 텍스처·메시는 함께 쓰고 재질만 따로 만든다 (회차별 광물 발광을 따로 다루던 지금 모습 그대로)
            if (reused)
                foreach (var r in renderers)
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) if (mats[i] != null) mats[i] = new Material(mats[i]);
                    r.sharedMaterials = mats;
                }
            FitToSize(root.transform, renderers, targetSize, Vector3.zero);
            root.SetActive(false);
            return root;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("GLB 로드 실패 (" + relative + "): " + e.Message);
            return null;
        }
    }

    static void FitToSize(Transform model, Renderer[] renderers, float size, Vector3 center)
    {
        Bounds b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        float max = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        if (max > 0) model.localScale = Vector3.one * (size / max);

        b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        model.position += center - b.center;
    }

    Sprite LoadSpriteCached(string relativePath)
    {
        if (spriteCache.TryGetValue(relativePath, out var cached)) return cached;
        var s = LoadSprite(relativePath);
        spriteCache[relativePath] = s;
        return s;
    }

    static Sprite LoadSprite(string relativePath)
    {
        string path = Path.Combine(Application.streamingAssetsPath, relativePath);
        if (!File.Exists(path)) return null;

        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path))) return null;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    // Flow로 만든 UI 틀: 모서리를 border 픽셀만큼 남기고 늘리는 9-슬라이스 스프라이트 (없으면 null → 기존 색 패널)
    static readonly Dictionary<string, Sprite> uiSpriteCache = new Dictionary<string, Sprite>();
    static Sprite LoadUiSprite(string relativePath, int border)
    {
        if (uiSpriteCache.TryGetValue(relativePath, out var cached)) return cached;
        Sprite s = null;
        string path = Path.Combine(Application.streamingAssetsPath, relativePath);
        if (File.Exists(path))
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (ImageConversion.LoadImage(tex, File.ReadAllBytes(path), true))   // UI 틀은 읽지 않으므로 메인 메모리 사본은 버린다
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f,
                                  0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
            }
        }
        uiSpriteCache[relativePath] = s;
        if (s == null && (Application.isEditor || Debug.isDebugBuild))
            Debug.LogWarning("[UI] 틀 로드 실패: " + relativePath);
        return s;
    }

    // 틀 이미지가 있으면 9-슬라이스 틀로 바꾸고 색은 흰색(이미지 그대로)으로 둔다. 없으면 기존 색을 그대로 쓴다.
    static void ApplyUiFrame(Image img, string rel, int border)
    {
        var sp = LoadUiSprite(rel, border);
        if (sp == null) return;
        img.sprite = sp;
        img.type = Image.Type.Sliced;
        img.color = Color.white;
    }

    // ---------- UI ----------

    void BuildUI()
    {
        var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGo.GetComponent<Canvas>();
        uiCanvas = canvas;   // 원본 UI는 모두 이 캔버스에 붙는다 (HbBridgeAccess.cs)
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
        {
            new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.EventSystems.StandaloneInputModule));
        }

        // HUD는 한 묶음으로 켜고 끈다 (타이틀·일시정지 중에는 숨긴다)
        hud = new GameObject("HUD", typeof(RectTransform));
        hud.transform.SetParent(canvasGo.transform, false);
        Stretch(hud.GetComponent<RectTransform>());
        var H = hud.transform;

        // 좌상단 HUD: 목표(가장 크게) → 화물 → 창고(흐리게) → 행성 이동
        // 얇은 테두리 틀(16px). 글자는 틀 안쪽 여백 HudPad 안에만 놓는다.
        const float HudX = 16f, HudW = 580f, HudH = 168f, HudPad = 20f;   // 내용에 맞춰 바닥 여백을 줄였다
        const float TX = HudX + HudPad, TW = HudW - HudPad * 2f;
        hudBg = MakePanel(H, new Vector2(HudX, -16), new Vector2(HudW, HudH), new Vector2(0, 1));
        hudBg.raycastTarget = false;
        if (hudBg.sprite == null) hudBg.color = new Color(0.02f, 0.04f, 0.08f, 0.65f);

        // 목표는 최대 3줄. 길면 글자를 줄여서 틀 밖으로 나가지 않게 한다.
        stageText = MakeText(H, 22, TextAnchor.UpperLeft);
        Place(stageText.rectTransform, new Vector2(TX, -30), new Vector2(TW, 74), new Vector2(0, 1));
        stageText.lineSpacing = 1.05f;
        FitText(stageText, 14);

        // 인벤토리는 처음부터 보이고, I 키로 숨기고 다시 켠다. 아래 요소는 모두 invRoot 밑에 둔다
        invRoot = new GameObject("Inventory", typeof(RectTransform));
        invRoot.transform.SetParent(H, false);
        var invRt = invRoot.GetComponent<RectTransform>();
        invRt.anchorMin = Vector2.zero;
        invRt.anchorMax = Vector2.one;
        invRt.offsetMin = invRt.offsetMax = Vector2.zero;
        var invH = invRoot.transform;
        // 왼쪽 아래 인벤토리: 화물 게이지 + 창고 광물. 지금 가진(창고에 1개 이상) 광물은 크게, 나머지는 작게 보인다
        const float InvX = 16f, InvW = 580f, InvH = 230f;
        var invBg = MakePanel(invH, new Vector2(InvX, 16f), new Vector2(InvW, InvH), new Vector2(0, 0));
        invBg.raycastTarget = false;
        if (invBg.sprite == null) invBg.color = new Color(0.02f, 0.04f, 0.08f, 0.65f);
        const float InvTop = 16f + InvH;   // 아래쪽 기준 좌표 (앵커 0)
        var invTitle = MakeText(invH, 16, TextAnchor.MiddleLeft);
        invTitle.text = "인벤토리  <size=13><color=#9fb4c8>탐사선이 가진 광물</color></size>";
        invTitle.supportRichText = true;
        invTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        invTitle.color = HudLabelColor;
        Place(invTitle.rectTransform, new Vector2(TX, InvTop - 34f), new Vector2(200f, 26f), new Vector2(0, 0));

        BuildCargoBar(invH, TX, TW, InvTop - 70f, 0f);   // 화물 게이지 (PlayUI.cs)
        cargoText = MakeText(invH, 18, TextAnchor.MiddleLeft);
        Place(cargoText.rectTransform, new Vector2(TX, InvTop - 70f), new Vector2(TW, 30), new Vector2(0, 0));
        FitText(cargoText, 13);

        warehouseText = MakeText(invH, 18, TextAnchor.UpperLeft);
        warehouseText.gameObject.SetActive(false);   // 창고는 아래 인벤토리 칸으로 보여 준다

        const float OreIconSmall = 34f;
        float oreStep = TW / Balance.OreName.Length;
        float oreRowY = InvTop - 150f;
        oreStepW = oreStep;
        oreIcon = new Sprite[Balance.OreName.Length];
        oreIconImg = new Image[Balance.OreName.Length];
        oreCellX = new float[Balance.OreName.Length];
        oreAmtText = new Text[Balance.OreName.Length];
        oreWhText = new Text[Balance.OreName.Length];
        for (int k = 0; k < Balance.OreName.Length; k++)
        {
            float x = TX + k * oreStep;
            oreCellX[k] = x;
            oreIcon[k] = LoadSpriteCached("Art/UI/ore_icon_" + k + ".png");
            if (oreIcon[k] != null)
            {
                var ic = new GameObject("OreIcon" + k, typeof(RectTransform), typeof(Image));
                ic.transform.SetParent(invH, false);
                var im = ic.GetComponent<Image>();
                im.sprite = oreIcon[k];
                im.preserveAspect = true;
                im.raycastTarget = false;
                oreIconImg[k] = im;
                Place(ic.GetComponent<RectTransform>(), new Vector2(x, oreRowY), new Vector2(OreIconSmall, OreIconSmall), new Vector2(0, 0));
            }
            oreAmtText[k] = MakeText(invH, 18, TextAnchor.MiddleLeft);
            oreAmtText[k].color = new Color(0.5f, 0.56f, 0.64f);
            Place(oreAmtText[k].rectTransform, new Vector2(x + OreIconSmall + 8f, oreRowY), new Vector2(oreStep - OreIconSmall - 12f, 60f), new Vector2(0, 0));
            // 그 아래 작은 줄: 기지 창고에 쌓인 양 (강화 재료)
            oreWhText[k] = MakeText(invH, 15, TextAnchor.MiddleLeft);
            oreWhText[k].color = new Color(0.55f, 0.62f, 0.7f);
            Place(oreWhText[k].rectTransform, new Vector2(x, oreRowY - 44f), new Vector2(oreStep - 6f, 22f), new Vector2(0, 0));
        }

        invRoot.SetActive(true);   // 처음부터 왼쪽 아래에 보인다 (I 키로 숨기고 다시 켠다)

        // 행성 이동 목록: 열린 행성은 밝게, 현재 행성은 강조, 잠긴 행성은 흐리게
        travelText = MakeText(H, 18, TextAnchor.UpperLeft);
        travelText.gameObject.SetActive(false);   // 이동 목록은 행성 칩으로 보여 준다 (PlayUI.cs)

        BuildFuelGauge(H, TX, -110f, TW);
        BuildFuelRowText(H, TX, -110f, TW);   // 연료 글자 (PlayUI.cs)   // 스토리: 지구로 돌아갈 연료 (Story.cs)

        // 상단 중앙: 피드백 메시지 (잠깐만 뜬다). 배경 폭은 글자 길이에 맞춘다. 배경이 있으므로 글자 외곽선은 쓰지 않는다
        feedbackBg = MakePanel(H, new Vector2(0, -16), new Vector2(400, 40), new Vector2(0.5f, 1));
        feedbackText = MakeText(H, 19, TextAnchor.MiddleCenter);
        Place(feedbackText.rectTransform, new Vector2(0, -16), new Vector2(900, 40), new Vector2(0.5f, 1));
        AddSoftShadow(feedbackText);

        // 조준점: 코드로 그린 십자(가운데 점 + 짧은 네 갈래, 검은 테두리). 밝은 눈밭에서도 보인다.
        // 캘 수 있는 광물이 손 닿는 거리에 있으면 금색으로 바뀌며 살짝 커진다 (UpdateCrosshair)
        var chGo = new GameObject("Crosshair", typeof(RectTransform), typeof(Image));
        chGo.transform.SetParent(H, false);
        crosshair = chGo.GetComponent<Image>();
        crosshair.sprite = MakeCrosshairSprite(64);
        crosshair.raycastTarget = false;
        crosshair.color = CrossNormal;
        Place(crosshair.rectTransform, Vector2.zero, new Vector2(34, 34), new Vector2(0.5f, 0.5f));

        // 채굴 진행 링: 채굴하는 동안에만 조준점 둘레에 작게 차오른다 (평소에는 안 보임)
        var ringGo = new GameObject("MineRing", typeof(RectTransform), typeof(Image));
        ringGo.transform.SetParent(H, false);
        mineRing = ringGo.GetComponent<Image>();
        // 채굴 고리: Flow로 만든 황금빛 고리 이미지 (없으면 코드로 만든 고리)
        var ringSp = LoadSpriteCached("Art/VFX/fx_mine_ring_v2.png");
        mineRing.sprite = ringSp != null ? ringSp : MakeRingSprite(64, 0.78f);
        mineRing.preserveAspect = true;   // 고리가 찌그러지지 않게 원래 비율 유지
        mineRing.type = Image.Type.Filled;
        mineRing.fillMethod = Image.FillMethod.Radial360;
        mineRing.fillOrigin = (int)Image.Origin360.Top;
        mineRing.fillClockwise = true;
        mineRing.raycastTarget = false;
        mineRing.color = ringSp != null ? new Color(1f, 1f, 1f, 0.95f) : new Color(1f, 0.85f, 0.45f, 0.9f);
        Place(mineRing.rectTransform, Vector2.zero, new Vector2(46, 46), new Vector2(0.5f, 0.5f));
        mineRing.gameObject.SetActive(false);

        // 하단 신호 텍스트: 알약 배경 (내용이 없으면 숨김). 위쪽 알림과 같은 모양
        signalBg = MakePanel(H, new Vector2(0, 86), new Vector2(360, 36), new Vector2(0.5f, 0));
        signalBg.color = PillTint;
        signalBg.raycastTarget = false;
        signalText = MakeText(H, 18, TextAnchor.MiddleCenter);
        Place(signalText.rectTransform, new Vector2(0, 86), new Vector2(700, 36), new Vector2(0.5f, 0));
        AddSoftShadow(signalText);

        // 업그레이드 패널 (기지 근처에서만): 탐사선 / 기지 두 묶음, 높이는 내용에 맞춘다
        // 강화 창: 화면 전체를 어둡게 덮고, 가운데에 탐사선·탐사기지 두 묶음을 나란히 보여 준다
        var backImg = MakePanel(H, Vector2.zero, new Vector2(10, 10), new Vector2(0.5f, 0.5f));
        backImg.rectTransform.anchorMin = Vector2.zero;
        backImg.rectTransform.anchorMax = Vector2.one;
        backImg.rectTransform.offsetMin = Vector2.zero;
        backImg.rectTransform.offsetMax = Vector2.zero;
        backImg.color = new Color(0f, 0.01f, 0.03f, 0.62f);
        backImg.raycastTarget = false;
        backImg.gameObject.SetActive(false);
        upBackdrop = backImg.gameObject;

        upPanel = new GameObject("UpgradePanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        upPanel.transform.SetParent(H, false);
        upPanel.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.08f, 0.9f);
        ApplyUiFrame(upPanel.GetComponent<Image>(), "Art/UI/ui_panel_tall_fit.png", UiFrameBorder);
        Place(upPanel.GetComponent<RectTransform>(), new Vector2(0, 0), new Vector2(UpPanelW, 600), new Vector2(0.5f, 0.5f));
        upPanel.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Exchange.cs(광물 교환)는 남아 있지만 부르지 않는다
        BuildHazardBanner(H);    // 환경 재해 경고 띠 (Hazard.cs)
        BuildBaseHint(H);        // 기지가 없을 때 화면 가운데 건설 안내
        BuildTutorial(H);        // 초반 튜토리얼 카드 (위쪽)

        var vlg = upPanel.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(12, 12, 8, 12);
        vlg.spacing = 4;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        BuildUpgradeHeader(upPanel.transform);   // "강화" 제목 + ↑↓ / Enter 안내 (PlayUI.cs)

        // 두 묶음: 왼쪽 탐사선, 오른쪽 탐사기지
        var cols = new GameObject("UpgradeColumns", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        cols.transform.SetParent(upPanel.transform, false);
        var hlg = cols.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = UpColGap;
        hlg.childControlWidth = true; hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = false;
        Transform[] colT = new Transform[2];
        for (int c = 0; c < 2; c++)
        {
            var col = new GameObject(c == 0 ? "ColProbe" : "ColBase", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            col.transform.SetParent(cols.transform, false);
            var cv = col.GetComponent<VerticalLayoutGroup>();
            cv.spacing = 4; cv.childControlWidth = true; cv.childControlHeight = true;
            cv.childForceExpandWidth = true; cv.childForceExpandHeight = false;
            col.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            colT[c] = col.transform;
        }

        upBtns = new Button[Balance.Upgrades.Length];
        upLabels = new Text[Balance.Upgrades.Length];
        upCostIcon = new Image[Balance.Upgrades.Length];
        upCostText = new Text[Balance.Upgrades.Length];
        for (int i = 0; i < Balance.Upgrades.Length; i++)
        {
            Transform colHere = i < Balance.ProbeUpgradeCount ? colT[0] : colT[1];
            if (i == 0 || i == Balance.ProbeUpgradeCount) BuildUpgradeSectionHead(colHere, i == 0);
            // 칸 모양(선택 표시)은 UpdateUI가 직접 그린다: 버튼 자체의 그림 전환·선택 연출은 끈다
            upBtns[i] = MakeButton(colHere, out upLabels[i], UpRowH, 17, TextAnchor.MiddleLeft, false);
            upBtns[i].transition = Selectable.Transition.None;
            // 강화는 Enter 한 경로로만 한다. 버튼 클릭과 Enter가 둘 다 구매하면 한 번에 2레벨이 올랐다.
            // 방향키로 버튼이 선택되는 것도 막는다 (선택된 버튼에 Enter가 한 번 더 먹혔다).
            upBtns[i].navigation = new Navigation { mode = Navigation.Mode.None };
            upBtns[i].onClick.RemoveAllListeners();
            upLabels[i].supportRichText = true;
            BuildUpgradeRow(i);   // 아이콘·이름·비용·레벨 칸·펼친 설명 (PlayUI.cs)
            int rowIdx = i;
            upBtns[i].onClick.AddListener(() =>   // 칸을 한 번 누르면 고르고, 고른 칸을 다시 누르면 강화 (한 클릭에 한 번만 산다)
            {
                bool again = upSel == rowIdx;
                upSel = rowIdx;
                if (again) BuyUpgrade(rowIdx);
                else Sfx.Play("ui_move", 0.6f);
                ClearUiSelection();
            });
        }
    }

    // ---------- 타이틀 / 일시정지 메뉴 ----------

    void BuildMenus(Transform canvas)
    {
        hud.SetActive(false);

        // 타이틀 화면: 시작 전에는 게임이 돌지 않는다. 배치는 TitleScreen.cs (왼쪽 로고·세로 메뉴, 오른쪽 장면, 로딩 화면)
        var menu = BuildTitleLayout(canvas);
        loadFill = null;
        startBtn = MakeMenuButton(menu, "처음부터", () => OpenSlotPicker(SlotMode.NewGame), out startLabel);
        continueBtn = MakeMenuButton(menu, "이어하기", () => OpenSlotPicker(SlotMode.Continue), out _);
        MakeMenuButton(menu, "설정", OpenSettingsPanel, out _);
        MakeMenuButton(menu, "종료", QuitGame, out _);
        loadLabel = startLabel;

        // 일시정지 메뉴 (Esc)
        pausePanel = MakeScreen(canvas, new Color(0f, 0f, 0f, 0.55f));
        var pauseBox = MakeBox(pausePanel.transform, new Vector2(460, 480));
        MakeLabel(pauseBox, "<b>일시정지</b>", 44, 70);
        pauseFirstBtn = MakeMenuButton(pauseBox, "계속하기", ResumeGame, out _);
        MakeMenuButton(pauseBox, "저장하고 종료하기", () => OpenSlotPicker(SlotMode.Save), out _);
        MakeMenuButton(pauseBox, "설정", OpenSettingsPanel, out _);
        MakeMenuButton(pauseBox, "종료", QuitGame, out _);
        pausePanel.SetActive(false);
        BuildSlotPanel(canvas);
        BuildSettingsPanel(canvas);   // 설정 창 (Settings.cs)   // 칸 선택 화면 (타이틀과 일시정지가 함께 쓴다, 가장 위에 그린다)

        // 조작법: 시작 직후 중앙 상단에 잠깐 보이고, 일시정지 때는 구석에 보인다 (마지막에 만들어 가장 위에 그린다)
        controlsPanel = new GameObject("Controls", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        controlsPanel.transform.SetParent(canvas, false);
        var cImg = controlsPanel.GetComponent<Image>();
        cImg.color = new Color(0.02f, 0.04f, 0.08f, 0.75f);
        ApplyUiFrame(cImg, "Art/UI/ui_hud_frame_fit.png", UiFrameBorder);
        cImg.raycastTarget = false;
        controlsGroup = controlsPanel.GetComponent<CanvasGroup>();
        controlsGroup.blocksRaycasts = false;
        controlsGroup.interactable = false;
        hintText = MakeText(controlsPanel.transform, 17, TextAnchor.MiddleLeft);
        hintText.text = string.Join("\n", ControlsLeft);
        hintText.lineSpacing = 1.12f;
        hintText.horizontalOverflow = HorizontalWrapMode.Overflow;   // 줄이 접히면 다섯 줄 칸이 무너진다
        var hintRight = MakeText(controlsPanel.transform, 17, TextAnchor.MiddleLeft);
        hintRight.text = string.Join("\n", ControlsRight);
        hintRight.lineSpacing = 1.12f;
        hintRight.horizontalOverflow = HorizontalWrapMode.Overflow;
        // 두 열의 실제 글 너비로 칸 너비를 정한다 (고정 너비일 때는 오른쪽이 크게 비어 글이 왼쪽으로 쏠려 보였다)
        float lw = Mathf.Ceil(hintText.preferredWidth) + 8f, rw = Mathf.Ceil(hintRight.preferredWidth) + 8f;
        controlsW = Mathf.Max(640f, ControlsPad * 2f + lw + ControlsGap + rw);
        float colX = (controlsW - (lw + ControlsGap + rw)) * 0.5f;   // 최소 너비보다 좁으면 가운데로 모은다
        Place(hintText.rectTransform, new Vector2(colX, 0), new Vector2(lw, 176), new Vector2(0, 0.5f));
        Place(hintRight.rectTransform, new Vector2(colX + lw + ControlsGap, 0), new Vector2(rw, 176), new Vector2(0, 0.5f));
        LayoutControls();
        controlsPanel.SetActive(false);
    }

    void UpdateTitle()
    {
        UpdateLoadingAndTitleArt();
        float p = loadTotal > 0 ? Mathf.Clamp01((float)loadDone / loadTotal) : 0f;
        if (loadFill != null) loadFill.rectTransform.anchorMax = new Vector2(p, 1f);
        loadLabel.text = worldReady ? "처음부터" : "불러오는 중... " + Mathf.RoundToInt(p * 100f) + "%";
        startBtn.interactable = worldReady;
        continueBtn.interactable = worldReady;
        // 키보드로도 메뉴를 고를 수 있게: 선택된 버튼이 없으면 '처음부터'를 고른다 (↑↓ + Enter). 칸 선택 화면이 열려 있으면 건드리지 않는다.
        if (worldReady && slotMode == SlotMode.None) { if (!UseNewUi) EnsureSelected(startBtn); }   // 새 UI에서는 키트 타이틀 메뉴가 입력을 받는다
        else if (worldReady && slotBtns != null && slotBtns.Length > 0) EnsureSelected(slotBtns[0]);   // 칸 선택 창 안에서 선택을 잃지 않게
    }

    Button pauseFirstBtn;

    static void EnsureSelected(Button b)
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es == null || b == null) return;
        var cur = es.currentSelectedGameObject;
        if (cur == null || !cur.activeInHierarchy) es.SetSelectedGameObject(b.gameObject);
    }

    // 메뉴 버튼을 Enter·스페이스로 누른 프레임: 같은 키가 기지 강화 구매로 한 번 더 먹지 않게 그 프레임은 강화 입력을 건너뛴다
    int uiConsumedFrame = -1;

    void StartGame()
    {
        if (!worldReady) return;
        inTitle = false;
        uiConsumedFrame = Time.frameCount;
        StopTitleMusic();
        PreloadShardModels();   // 이미 불렀으면 아무 일도 하지 않는다
        paused = false;
        Sfx.SetPaused(false);   // 일시정지 → 저장하고 타이틀 → 이어하기로 오면 소리가 일시정지 상태(작은 음량, 배경음 멈춤)로 남아 있었다
        titlePanel.SetActive(false);
        HbTitleHide();   // 새 UI: 키트 타이틀 메뉴가 남아 있으면 내린다
        pausePanel.SetActive(false);
        hud.SetActive(true);
        Cursor.lockState = CursorLockMode.Locked;   // FPS 시점: 커서를 화면 가운데에 잠근다
        Cursor.visible = false;
    }

    void TogglePause()
    {
        if (paused) ResumeGame();
        else PauseGame();
    }

    void PauseGame()
    {
        paused = true;
        Sfx.SetPaused(true);
        hud.SetActive(false);
        if (UseNewUi) HbPauseShow();   // 새 UI: 키트 일시정지 화면 (조작법 표 포함, HbMenus.cs)
        else
        {
            pausePanel.SetActive(true);
            controlsPanel.SetActive(true);
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void ResumeGame()
    {
        CloseSlotPanel();
        CloseSettingsPanel();
        HbPauseHide();   // 새 UI: 키트 일시정지·설정 화면을 내린다
        paused = false;
        uiConsumedFrame = Time.frameCount;
        Sfx.SetPaused(false);
        pausePanel.SetActive(false);
        hud.SetActive(true);
        controlsPanel.SetActive(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // 마지막 단계를 끝내면 한 번만: 글자 없이 우주선 비행 연출 뒤 타이틀로 돌아간다 (클리어 메시지 원칙 유지)
    // 엔딩은 자동으로 시작하지 않는다: 조건을 채우면 알려 주고, 플레이어가 5를 눌러야 지구로 귀환한다
    bool endingReadyNotified;
    const int EndingKeyNumber = 5;

    // 지구 귀환 준비: 모든 단계 끝 (마지막 단계 = 용암 결정 채굴 + 기지 4곳). 강화 레벨은 조건이 아니다
    bool EndingReady() => state.CurrentStage >= Balance.Stages.Length;

    void CheckEnding()
    {
        if (endingFlight || endingReadyNotified || !EndingReady()) return;
        endingReadyNotified = true;
        ShowFeedback("귀환 준비 완료!  탐사선 앞에서 " + KeyWith(KeyInteract, "F", "를", "를") + " 누르고 " + EndingKeyNumber + "를 누르세요");
        ShowFeedback(ReturnCostNote());   // 귀환하면 창고가 비워지고 다음 탐사 비용이 크게 오른다: 떠나기 전에 강화를 사 두라고 알린다
        Sfx.Play("fanfare");
        SpawnEndingBeacon();   // 놓치지 않도록 기지 위 금색 기둥을 남긴다 (MapFill.cs)
    }

    // 귀환 전 안내: 귀환하면 창고 광물은 사라지고, 다음 탐사 강화 비용은 회차 배율만큼 오른다
    string ReturnCostNote()
    {
        int can = state.AffordableUpgrades;
        string s = "귀환하면 창고 광물은 사라지고, 다음 탐사 강화 비용은 지금의 약 " + Balance.Format(state.NextRunCostRatio) + "배가 됩니다";
        if (can > 0) s += "  ·  지금 살 수 있는 강화 " + can + "개: 기지에서 올려 두세요";
        return s;
    }

    // 지구 귀환 줄의 작은 글 (TravelPanel.cs): 다음 탐사 비용 배율과 지금 살 수 있는 강화 수
    string ReturnRowNote()
    {
        int can = state.AffordableUpgrades;
        string s = "다음 탐사 비용 ×" + Balance.Format(state.NextRunCostRatio);
        return can > 0 ? s + " · 강화 " + can + "개 가능" : s;
    }

    float endingConfirmUntil = -1f;   // 이 시각까지 5를 한 번 더 누르면 남은 강화가 있어도 떠난다

    void HandleEndingKey()
    {
        if (!travelPanelOpen) return;   // 지구 귀환도 탐사선 앞에서 F로 연 목록에서만 (TravelPanel.cs)
        if (!Input.GetKeyDown(KeyCode.Alpha5) && !Input.GetKeyDown(KeyCode.Keypad5)) return;
        // 창고 광물로 아직 살 수 있는 강화가 있으면 한 번 더 묻는다 (귀환하면 창고가 비워진다). 4초 안에 5를 다시 누르면 떠난다.
        // 오토플레이는 TryStartEnding을 바로 부르므로 이 확인을 거치지 않는다
        int can = EndingReady() && !endingFlight && !traveling ? state.AffordableUpgrades : 0;
        if (can > 0 && Time.time > endingConfirmUntil)
        {
            endingConfirmUntil = Time.time + 4f;
            ShowFeedback("아직 살 수 있는 강화가 " + can + "개 있습니다. 귀환하면 창고 광물은 사라집니다  ·  그래도 떠나려면 " + EndingKeyNumber + "를 한 번 더");
            Sfx.Play("scan_cooldown");
            return;
        }
        endingConfirmUntil = -1f;
        if (!TryStartEnding())
        {
            ShowFeedback(state.CurrentStage < Balance.Stages.Length
                ? "아직 귀환할 수 없습니다: 4단계까지 완료하세요"
                : "아직 귀환할 수 없습니다: 업그레이드를 모두 최대로 올리세요");
            Sfx.Play("fail");
        }
    }

    // 5를 눌렀을 때 (오토플레이도 같은 함수를 쓴다). 조건이 안 되면 false.
    bool TryStartEnding()
    {
        if (endingFlight || traveling || !EndingReady()) return false;
        state.Data.endingSeen = true;
        state.Save();
        StartCoroutine(EndingSequence());
        return true;
    }

    bool endingFlight;   // 엔딩(귀환 비행 → 크레딧)이 진행 중인지
    const float EarthArriveHold = 6f;   // 귀환 비행 끝에 지구 앞에서 머무는 시간 (Travel.cs)
    bool earthLineSaid;                 // 지구 앞에서 도착 대사를 이미 했다: 탐사 결과 창에서 다시 하지 않는다 (Prestige.cs)

    // 지구 앞에서 노바가 하는 도착 대사 (1~2회차와 자유 탐사). 마지막 엔딩은 FinalEnding이 따로 정한다
    string EarthArrivalLine()
    {
        int run = state.Data.expedition;
        if (run > Balance.FinalExpedition) return "무한 모드 배달 완료. 지구가 이제 우리 이름을 외웠대요.";
        return run >= 1 && run < EarthLines.Length && !string.IsNullOrEmpty(EarthLines[run]) ? EarthLines[run] : null;
    }

    System.Collections.IEnumerator EndingSequence()
    {
        endingFlight = true;
        Sfx.StopAmbience();
        // 이륙 장면 위에 "귀환 준비 완료! … 5를 누르세요" 알림이나 가운데 안내가 남지 않게 모두 치운다
        ClearBigNotices();
        if (UseNewUi) HbUiKit.HomeboundUiBridge.OnEndingStart();
        // 마지막 회차(3회차)를 처음 끝냈을 때: 지구 대신 신호 좌표의 미지의 행성으로 간다 → 엔딩 (FinalEnding).
        // 엔딩을 이미 본 세이브(자유 탐사)는 다른 회차처럼 지구로 귀환해 탐사 결과 화면으로 간다
        if (state.IsFinalExpedition && !state.Data.finalSeen)
        {
            yield return LiftoffSequence();   // 이륙 대사: "신호 좌표로 출발!" (Story.cs)
            yield return FinalEnding();
            yield break;
        }
        // 엔딩 칸의 ???가 '지구로 귀환'으로 바뀌고, 비행 뒤 타이틀로 돌아간다
        // 귀환 비행의 목적지는 1번 행성이 아니라 VARCO로 만든 지구 모델 (Models/planet_earth.glb)
        var earthTask = LoadGlbTemplate("Models/planet_earth.glb", 40f);
        yield return new WaitUntil(() => earthTask.IsCompleted);
        var earth = earthTask.IsFaulted ? null : earthTask.Result;
        var earthMats = FixEarthMaterials(earth);
        yield return LiftoffSequence();   // 스토리: 기지 옆 탐사선이 이륙하는 장면 + 노바의 대사 (Story.cs)
        // 지구 앞에서 잠깐 머물며 노바가 도착 대사를 한다 (비행이 끝나자마자 결과 창으로 넘어가지 않게)
        string arrive = EarthArrivalLine();
        yield return TravelTo(0, "지구로 귀환", earth, EarthArriveHold, arrive);
        earthLineSaid = arrive != null;
        UnloadEarthReturnScene();   // 지구 귀환 전용 씬을 내린다 (조명은 EnterPlanet이 이미 행성 것으로 되돌렸다)
        if (earth != null) Destroy(earth);
        foreach (var em in earthMats) if (em != null) Destroy(em);   // 지구 재질도 함께 해제한다 (비행 중 쓴 복제본은 이미 사라졌다)
        OpenExpeditionPanel();
        ClearFade();             // 비행이 검은 화면으로 끝났다: 결과 창을 띄운 뒤에 걷는다 (행성·HUD가 먼저 비치지 않게)
        // 지구 도착: 1~2회차는 에너지가 더 필요하다 → 다음 회차 (Prestige.cs)
    }

    // 3회차 엔딩: 미지의 행성으로 비행 → 미지의 행성 무대(신호탑 셋 → 앞선 탐사대의 기록) → 지구 귀환 → 노바 → 크레딧 → 자유 탐사
    // 다른 화면(탐사 준비)은 거치지 않는다. 무대 도중에 끄면 엔딩은 본 것으로 치지 않는다: 이어하면 5를 눌러 다시 떠난다
    System.Collections.IEnumerator FinalEnding()
    {
        hud.SetActive(false);

        // 1) 미지의 행성으로 비행 (이 장면이 엔딩으로 가는 장면이다)
        var unknownTask = LoadGlbTemplate("Models/planet_unknown.glb", 40f);
        yield return new WaitUntil(() => unknownTask.IsCompleted);
        var planet = !unknownTask.IsFaulted && unknownTask.Result != null ? unknownTask.Result : MakeUnknownPlanet();
        yield return TravelTo(0, "미지의 행성으로", planet);
        UnloadEarthReturnScene();
        if (planet != null) Destroy(planet);

        // 2) 미지의 행성 무대 (UnknownPlanet.cs). 검은 화면으로 끝난다
        yield return UnknownPlanetStage();
        traveling = false;

        // 3) 지구로 귀환
        var earthTask = LoadGlbTemplate("Models/planet_earth.glb", 40f);
        yield return new WaitUntil(() => earthTask.IsCompleted);
        var earth = earthTask.IsFaulted ? null : earthTask.Result;
        var earthMats = FixEarthMaterials(earth);
        // 첫 대사는 지구를 크게 보여 주는 동안 한다 (Travel.cs). 나머지는 검은 화면에서 이어진다
        yield return TravelTo(0, "지구로 귀환", earth, EarthArriveHold, "지구 도착. …이번엔 경보가 아니라 환영 인사가 들려요.");
        UnloadEarthReturnScene();
        if (earth != null) Destroy(earth);
        foreach (var em in earthMats) if (em != null) Destroy(em);
        hud.SetActive(false);

        // 4) 검은 화면에서 노바의 마지막 대사 (노바 대화창은 페이드 위에 뜬다)
        if (fadeImage != null && fadeImage.color.a < 0.99f) yield return Fade(fadeImage.color.a, 1f, 1.2f);
        NovaEnqueue("하모니 호 이야기도 전했어요. 지구가 그 행성에 이름을 붙이기로 했대요. '귀향'이래요.");
        NovaEnqueue("412일 동안 아무것도 못 찾던 탐사였는데, 집을 찾았네요. 같이 와 줘서 고마워요.");
        float waited = 0f;
        while ((novaCur != null || novaQueue.Count > 0) && waited < 90f)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        HideNova();
        state.Data.finalSeen = true;   // 엔딩을 끝까지 봤다
        state.Save();

        // 5) 크레딧 → 감사 문구 → 타이틀
        yield return CreditsRoll();
        yield return ThanksCard("Thank You for Playing", 3f);
        // 무한 모드 안내: 엔딩 뒤에도 이어하기로 계속 탐사할 수 있다
        yield return ThanksCard("<b>무한 모드가 열렸습니다</b>\n<size=26><color=#c8d4e0>이어하기를 누르면 지금의 기지·강화를 그대로 가지고 계속 탐사해요.\n목표 광물과 강화 최대 레벨이 끝없이 커집니다.</color></size>", 4.5f);
        // 엔딩 뒤 자유 탐사: 이 세이브를 5회차로 넘겨 둔다. 이어하기를 하면 강화·기지가 이어진 채로 계속 캘 수 있다
        AchieveRunDone(state.Data.runSeconds);
        double gain = state.CompleteExpedition();
        GameLog.Write("마지막 엔딩 끝: 항성 데이터 +" + gain + " → 자유 탐사 " + state.Data.expedition + "회차");
        lastStage = -1;
        regrowAt.Clear();
        endingReadyNotified = false;
        EnterPlanet(0);   // 타이틀 뒤 배경과 다음 '이어하기'를 새 회차 상태로 맞춘다
        ReturnToTitle();  // 여기서 저장한다
    }

    // 엔딩 끝의 글자 카드 (페이드 인 → 유지 → 페이드 아웃). 키를 누르면 유지 중에도 넘어간다
    System.Collections.IEnumerator ThanksCard(string message, float hold)
    {
        var canvasGo = new GameObject("ThanksCanvas", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var bg = new GameObject("ThanksBg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(canvasGo.transform, false);
        var bgi = bg.GetComponent<Image>();
        bgi.color = Color.black;
        bgi.raycastTarget = false;
        Stretch(bgi.rectTransform);
        var t = MakeText(canvasGo.transform, 44, TextAnchor.MiddleCenter);
        UseHeadFont(t);
        t.supportRichText = true;
        t.text = message;
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(1500, 320);   // 여러 줄 카드(무한 모드 안내)도 들어가게
        GameLog.Write("엔딩 카드: " + message);
        const float FadeIn = 2f, FadeOut = 1.2f;
        for (float k = 0f; k < FadeIn + hold + FadeOut; k += Time.unscaledDeltaTime)
        {
            float a = k < FadeIn ? k / FadeIn : k < FadeIn + hold ? 1f : 1f - (k - FadeIn - hold) / FadeOut;
            t.color = new Color(1f, 0.92f, 0.7f, a);
            if (k > 1.5f && Input.anyKeyDown) break;
            yield return null;
        }
        Destroy(canvasGo);
    }

    void ReturnToTitle()
    {
        endingFlight = false;
        Sfx.StopAmbience();
        CancelDrone();   // 나르던 화물을 이 세이브에 넣고 저장한다 (다음에 불러온 칸으로 들어가지 않게)
        state.Save();
        HbPauseHide();   // 새 UI: 키트 일시정지·설정 화면이 남아 있으면 내린다
        CloseKitModals();   // 갈림길·오프라인 보상·회차 결과 화면이 떠 있으면 고르지 않고 닫는다 (다음 이어하기에서 다시 뜬다)
        paused = false;
        Sfx.SetPaused(false);
        inTitle = true;
        StartTitleMusic();
        ClearNova();
        ClearBigNotices();   // 기다리던 가운데 안내가 다음에 불러온 게임에서 뒤늦게 뜨지 않게 (Tutorial.cs 대기열)
        pausePanel.SetActive(false);
        hud.SetActive(false);
        controlsPanel.SetActive(false);
        titlePanel.SetActive(true);
        ClearFade();   // 엔딩이 검은 화면으로 끝난 뒤 타이틀로 올 때
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void QuitGame()
    {
        GameLog.Write("'종료' 버튼으로 종료 요청");
        GameLog.QuitReason = "'종료' 버튼";
        state.Save();
        Application.Quit();
    }

    // 조작법 패널: 일시정지(Esc) 중에만 화면 아래쪽에 보인다. 플레이 중에는 보이지 않는다.
    void UpdateControls(float dt)
    {
        controlsPanel.SetActive(paused && !UseNewUi);   // 새 UI: 조작법 표는 키트 일시정지 화면에 있다
        if (!paused) return;
        // 칸 선택 창이 열려 있으면(일시정지 창은 숨김) 그 창 안에서 선택을 지킨다
        if (slotMode == SlotMode.None) { if (!UseNewUi) EnsureSelected(pauseFirstBtn); }   // 새 UI: 키트 일시정지 화면이 입력을 받는다
        else if (slotBtns != null && slotBtns.Length > 0) EnsureSelected(slotBtns[0]);
    }

    const float ControlsPad = 48f, ControlsGap = 96f;   // 조작 안내 칸 안쪽 여백, 두 열 사이 간격
    float controlsW = 1000f;                            // BuildMenus에서 글 너비로 다시 정한다

    void LayoutControls()
    {
        Place(controlsPanel.GetComponent<RectTransform>(), new Vector2(0, 24), new Vector2(controlsW, 200), new Vector2(0.5f, 0));
    }

    static GameObject MakeScreen(Transform parent, Color c)
    {
        var go = new GameObject("Screen", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = c;
        Stretch(go.GetComponent<RectTransform>());
        return go;
    }

    static Transform MakeBox(Transform parent, Vector2 size)
    {
        var go = new GameObject("Box", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = new Color(0.04f, 0.07f, 0.12f, 0.95f);
        // 새 UI: 강화 창·이동 목록과 같은 홀로그램 틀 (HbHolo.cs). 예전 UI: Flow로 만든 HUD 틀
        if (UseNewUi) HbHolo.Skin(go.GetComponent<Image>(), 1.3f);
        else ApplyUiFrame(go.GetComponent<Image>(), "Art/UI/ui_hud_frame_fit.png", UiFrameBorder);
        Place(go.GetComponent<RectTransform>(), Vector2.zero, size, new Vector2(0.5f, 0.5f));
        var vlg = go.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(40, 40, 40, 40);
        vlg.spacing = 16;
        vlg.childAlignment = TextAnchor.MiddleCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        return go.transform;
    }

    static Text MakeLabel(Transform parent, string text, int size, float height)
    {
        var t = MakeText(parent, size, TextAnchor.MiddleCenter);
        t.text = text;
        t.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
        return t;
    }

    static Button MakeMenuButton(Transform parent, string label, System.Action onClick, out Text text)
    {
        var btn = MakeButton(parent, out text, 64, 28, TextAnchor.MiddleCenter);
        text.text = label;
        // 키보드로 고른 버튼이 잘 보이게 (선택 = 금색)
        var cb = btn.colors;
        cb.selectedColor = new Color(1f, 0.8f, 0.4f, 1f);
        cb.highlightedColor = new Color(0.85f, 0.92f, 1f, 1f);
        btn.colors = cb;
        var nav = btn.navigation;
        nav.mode = Navigation.Mode.Vertical;
        btn.navigation = nav;
        btn.onClick.AddListener(() => { Sfx.Play("ui_confirm"); onClick(); });
        return btn;
    }

    static void Stretch(RectTransform rt, float pad = 0)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    bool upPanelOpen;   // F(또는 U)로 연 강화 창. 열려 있는 동안 커서를 풀어 마우스로 칸을 누른다
    // 마우스로 누른 칸이 선택 상태로 남아 스페이스(점프)·Enter가 다시 눌러 버리지 않게 선택을 푼다
    static void ClearUiSelection()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es != null) es.SetSelectedGameObject(null);
    }

    void OpenUpgradePanel(bool open)
    {
        upPanelOpen = open;
        bool free = open && !UseNewUi;   // 새 UI의 강화 창은 키보드·휠로만 다룬다: 커서를 풀지 않고 시점을 잠근 채 둔다
        Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = free;
        if (!open && UnityEngine.EventSystems.EventSystem.current != null)
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);   // 선택된 칸이 스페이스·Enter에 또 눌리지 않게
    }

    // 강화 창은 기지 근처에서만 보인다 (U로 끄고 켤 수 있다).
    bool UpgradePanelVisible() => upPanelOpen && AtBase();

    // 기지 근처: ↑↓로 업그레이드를 고르고 Enter로 강화한다 (마우스 커서가 잠긴 플레이 중에도 가능)
    void HandleUpgradeInput()
    {
        if (Time.frameCount == uiConsumedFrame) return;   // 메뉴를 Enter로 닫은 그 프레임 (원치 않는 구매 방지)
        if (upPanelOpen && !AtBase()) OpenUpgradePanel(false);   // 기지에서 멀어지면 강화 창을 닫고 시점을 다시 잠근다
        // 강화 창은 마우스로 누를 수 있어야 한다. 잠금만 풀고 커서를 숨긴 채 두면(보상 선택 직후) 보이지 않는 마우스로 눌러야 했다
        if (!UseNewUi && upPanelOpen && (Cursor.lockState != CursorLockMode.None || !Cursor.visible)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (!UpgradePanelVisible()) return;
        if (UseNewUi) { HbUpgradeInput(); return; }   // 새 UI: 키트 강화 창의 선택·구매 (입력은 여기 한 곳에서만 읽는다, HbMenus.cs)
        int n = Balance.Upgrades.Length;
        if (Input.GetKeyDown(KeyCode.DownArrow)) { upSel = (upSel + 1) % n; Sfx.Play("ui_move", 0.6f); }
        if (Input.GetKeyDown(KeyCode.UpArrow)) { upSel = (upSel - 1 + n) % n; Sfx.Play("ui_move", 0.6f); }
        // 마우스 휠: 아래로 굴리면 다음 칸, 위로 굴리면 이전 칸 (빠르게 굴려도 한 번에 한 칸씩)
        float wheel = Input.mouseScrollDelta.y;
        if (wheel < -0.01f) { upSel = (upSel + 1) % n; Sfx.Play("ui_move", 0.6f); }
        else if (wheel > 0.01f) { upSel = (upSel - 1 + n) % n; Sfx.Play("ui_move", 0.6f); }
        // Enter: 선택한 강화 구매 (스페이스바는 점프)
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) BuyUpgrade(upSel);
    }

    void BuyUpgrade(int idx)
    {
        if (!UpgradePanelVisible())
        {
            ShowFeedback("강화는 탐사기지 근처에서만 할 수 있습니다");
            return;
        }
        HbBuyBegin(idx);   // 새 UI: 쓴 광물("-N")과 새로 열린 행성을 알 수 있게 사기 전 값을 적어 둔다
        if (state.Buy(idx))
        {
            HbBought(idx);   // 새 UI: 보유량 칸 아래에 "-N" (HbStaging.cs)
            if (idx == (int)Balance.Up.Mining)
            {
                toolBought = true;
                VfxPop(VfxPerfectTex, probe.position + Vector3.up * 1f, new Vector2(6f, 6f), 0.9f, Color.white);   // 새 채굴 도구: 별빛 폭발
            }
            if (idx == (int)Balance.Up.BaseEvolve)
            {
                // 기지·탐사선 외형이 다음 단계로 바뀐다: 팡파레와 함께 작아졌다가 커지며 새 모습이 된다
                evolveT = 0f;
                evolveSwapPending = true;
                Sfx.Play("fanfare");
                EvolveBurst(70);   // 팡파레와 함께 첫 축포
                SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 1.8f);
                if (state.Level(Balance.Up.BaseEvolve) >= Balance.EvolveMaxLevel) HbUiKit.HbAchievements.Unlock(AchEvolveMax);
            }
            else
            {
                // 일반 강화도 기지 위에서 짧게 반짝여 구매가 눈에 보이게 한다
                EvolveBurst(14);
                SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 0.8f);
                EvolvePillarFx();   // 강화 빛기둥 (VfxEvents.cs)
            }
            ShowFeedback(Balance.Upgrades[idx].name + " 강화! (Lv " + state.Level((Balance.Up)idx) + ")");
            // 진화 때는 팡파레만 울리고, 일반 강화 소리를 겹치지 않게 뺀다
            if (idx != (int)Balance.Up.BaseEvolve) Sfx.Play("upgrade");
            state.Save();
            if (idx == (int)Balance.Up.BaseEvolve) TryOfferFork();   // 강화 보상 = 강화 갈림길 고르기 (Forks.cs)
        }
        else
        {
            ShowFeedback("자원이 부족하거나 아직 잠겨 있습니다");
            Sfx.Play("fail");
        }
    }

    // HUD 글자 문자열은 0.1초마다 새로 만든다 (매 프레임 수십 개 문자열 할당 방지). 선택 칸이 바뀐 프레임에는 즉시 갱신한다.
    const float HudTextInterval = 0.1f;
    float hudTextTimer;
    int hudLastUpSel = -1;

    void UpdateUI()
    {
        // 채굴 진행 링: 채굴 중인 매장지의 진행도만큼 차오른다
        var mineTarget = IsMining() ? TargetDeposit() : null;
        if (mineRing != null)
        {
            // 채굴 중이면 빠르게 나타나고, 끝나면 살짝 줄어들며 부드럽게 사라진다 (툭 꺼지지 않게)
            float dt = Time.deltaTime;
            if (mineTarget != null)
            {
                if (!mineRing.gameObject.activeSelf)
                {
                    mineRing.gameObject.SetActive(true);
                    mineRingFill = mineTarget.progress;   // 처음 나타날 때는 목표에서 시작 (0에서 쓸려 올라오지 않게)
                }
                mineRingFill = Mathf.Lerp(mineRingFill, mineTarget.progress, 1f - Mathf.Exp(-14f * dt));   // 진행도를 부드럽게 따라간다
                mineRingAlpha = Mathf.MoveTowards(mineRingAlpha, 1f, dt * 8f);
            }
            else
            {
                mineRingAlpha = Mathf.MoveTowards(mineRingAlpha, 0f, dt * 5f);   // 약 0.2초에 걸쳐 사라진다
            }

            if (mineRing.gameObject.activeSelf)
            {
                mineRing.fillAmount = mineRingFill;
                float s = Mathf.Lerp(0.85f, 1f, Mathf.SmoothStep(0f, 1f, mineRingAlpha));
                mineRing.rectTransform.localScale = new Vector3(s, s, 1f);
                mineRing.canvasRenderer.SetAlpha(mineRingAlpha);
                if (mineTarget == null && mineRingAlpha <= 0.001f) mineRing.gameObject.SetActive(false);
            }
        }

        hudTextTimer -= Time.deltaTime;
        bool hudTextDue = hudTextTimer <= 0f || upSel != hudLastUpSel;
        if (hudTextDue) { hudTextTimer = HudTextInterval; hudLastUpSel = upSel; }

        // 창고: 광물 2D 아이콘 + 수량 (이름 대신 아이콘을 쓴다. 아이콘이 없을 때만 이름을 적는다)
        for (int k = 0; hudTextDue && k < oreAmtText.Length; k++)
        {
            // 인벤토리 = 탐사선이 지금 가진 광물(화물칸). 가진 광물은 크게, 없는 광물은 작고 흐리게
            string amt = Balance.Format(state.Data.cargo[k]);
            bool has = state.Data.cargo[k] >= 1;
            oreWhText[k].text = "창고 " + Balance.Format(state.Data.warehouse[k]);
            oreAmtText[k].text = oreIcon[k] != null ? amt : Balance.OreName[k] + " " + amt;
            oreAmtText[k].fontSize = has ? 34 : 18;
            oreAmtText[k].color = has ? new Color(0.92f, 0.96f, 1f) : new Color(0.5f, 0.56f, 0.64f);
            float icon = has ? 56f : 34f;
            if (oreIconImg[k] != null)
            {
                oreIconImg[k].rectTransform.sizeDelta = new Vector2(icon, icon);
                oreIconImg[k].color = has ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            }
            var trt = oreAmtText[k].rectTransform;
            trt.anchoredPosition = new Vector2(oreCellX[k] + icon + 8f, trt.anchoredPosition.y);
            trt.sizeDelta = new Vector2(oreStepW - icon - 12f, trt.sizeDelta.y);
        }

        bool atBase = AtBase();
        bool canUp = UpgradePanelVisible() && !UseNewUi;   // 새 UI: 옛 강화 창은 띄우지 않는다 (키트 강화 창이 같은 조건으로 뜬다, HbMenus.cs)
        upPanel.SetActive(canUp);
        if (upBackdrop != null && upBackdrop.activeSelf != canUp) upBackdrop.SetActive(canUp);

        // 글자 HUD는 0.1초마다만 다시 만든다 (매 프레임 문자열을 이어 붙이면 쓰레기 메모리가 계속 생긴다)
        if (hudTextDue) UpdateBaseHint();

        bool full = state.CargoTotal >= state.CargoCap;
        UpdateCargoBar(full);
        if (hudTextDue)
            cargoText.text = "<color=#9fe8ff>화물</color>  " + (full ? "<color=#ff9a6a>" : "") + Balance.Format(state.CargoTotal) + " / " + Balance.Format(state.CargoCap) + (full ? "  가득 참</color>" : "")   // 왼쪽 위 HUD에는 최대치를 보여 준다 (강화 창에서만 숨긴다)
                           + (atBase ? "" : DroneHudText());   // 기지 상호작용 안내는 커서 옆 F 키캡이 맡는다

        UpdateCrosshair(mineTarget, hudTextDue);

        if (hudTextDue)
        {
            string sig = SignalText();
            bool sigOn = !string.IsNullOrEmpty(sig);
            if (signalBg.gameObject.activeSelf != sigOn) signalBg.gameObject.SetActive(sigOn);
            if (signalText.text != sig)
            {
                signalText.text = sig;
                if (sigOn) signalBg.rectTransform.sizeDelta = new Vector2(signalText.preferredWidth + 56f, 36f);
            }
            stageText.text = StageText();
            UpdateFuelRowText();
        }

        // 강화 창 칸: 고른 칸만 펼쳐 설명을 보여 준다 (PlayUI.cs). 창이 숨어 있으면 갱신하지 않는다
        UpdateUpgradeRows(canUp, hudTextDue);

        // 알림: 사라지는 동안만 색을 바꾸고, 크기는 글이 바뀔 때만 잰다 (preferredWidth는 매번 글자 배치를 다시 계산한다)
        float fade = Mathf.Clamp01(feedbackTimer);
        if (fade != feedbackFadeShown)
        {
            feedbackFadeShown = fade;
            feedbackText.color = new Color(1, 1, 1, fade);
            feedbackBg.color = new Color(PillTint.r, PillTint.g, PillTint.b, PillTint.a * fade);
        }
        if (!ReferenceEquals(feedbackText.text, feedbackSizedFor))
        {
            feedbackSizedFor = feedbackText.text;
            feedbackBg.rectTransform.sizeDelta = new Vector2(Mathf.Min(940f, feedbackText.preferredWidth + 56f), 40f);
        }
    }

    float feedbackFadeShown = -1f;
    string feedbackSizedFor;

    // 조준점: 캘 수 있는 광물이 손 닿는 거리에 있으면 금색으로 부드럽게 커진다 (확인은 0.1초마다)
    void UpdateCrosshair(Deposit mineTarget, bool due)
    {
        if (crosshair == null) return;
        if (due) crossTarget = mineTarget != null || TargetDeposit() != null;
        crossScale = Mathf.MoveTowards(crossScale, crossTarget ? 1.18f : 1f, Time.deltaTime * 2.5f);
        crosshair.rectTransform.localScale = new Vector3(crossScale, crossScale, 1f);
        crosshair.color = Color.Lerp(CrossNormal, CrossTarget, (crossScale - 1f) / 0.18f);
    }

    // 조준점 그림: 가운데 점 + 네 갈래 짧은 막대, 바깥에 검은 테두리 (밉맵을 만들어 작게 그려도 깨끗하다)
    static Sprite MakeCrosshairSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Trilinear;
        float c = (size - 1) * 0.5f;
        float s = size / 64f;
        float dotR = 4.2f * s, t0 = 11f * s, t1 = 23f * s, hw = 2.1f * s, ol = 2.4f * s;
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - c, dy = y - c;
                float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                float d = Mathf.Sqrt(dx * dx + dy * dy) - dotR;           // 가운데 점
                d = Mathf.Min(d, CapsuleDist(ax, ay, t0, t1, hw));         // 좌우 막대
                d = Mathf.Min(d, CapsuleDist(ay, ax, t0, t1, hw));         // 위아래 막대
                float fill = Mathf.Clamp01(0.5f - d);                      // 안쪽 (가장자리 1px 부드럽게)
                float edge = Mathf.Clamp01(0.5f - (d - ol));               // 테두리까지
                float a = Mathf.Max(fill, edge * 0.7f);
                float v = a > 0f ? fill / a : 0f;                          // 안쪽 흰색, 테두리 검정
                byte g = (byte)(255f * v);
                px[y * size + x] = new Color32(g, g, g, (byte)(255f * a));
            }
        tex.SetPixels32(px);
        tex.Apply(true, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    // 축 위의 끝이 둥근 막대(along 방향 t0~t1, 두께 반 hw)까지의 거리
    static float CapsuleDist(float along, float across, float t0, float t1, float hw)
    {
        float qa = Mathf.Max(Mathf.Max(t0 - along, along - t1), 0f);
        return Mathf.Sqrt(qa * qa + across * across) - hw;
    }

    // 배경이 있는 글자: 무거운 외곽선 대신 옅은 그림자만 (작은 글자가 뭉개지지 않게)
    static void AddSoftShadow(Text t)
    {
        var s = t.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.55f);
        s.effectDistance = new Vector2(1.2f, -1.2f);
    }

    Image signalBg;

    // 글자를 밝은 배경에서도 읽히게: 검은 외곽선 + 그림자
    static void AddReadable(Text t)
    {
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0f, 0f, 0f, 0.8f);
        o.effectDistance = new Vector2(1.5f, -1.5f);
        var s = t.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.5f);
        s.effectDistance = new Vector2(2f, -2f);
    }

    // 현재 단계 목표와 진행 상황
    string StageText()
    {
        int cur = state.CurrentStage;
        // 단계 완료 메시지는 띄우지 않는다 (HUD의 목표 줄과 행성 이동 목록만 바뀐다). 대신 단계가 올라갈 때 짧은 소리만 낸다.
        if (lastStage >= 0 && cur > lastStage)
        {
            // 새 UI: 단계 달성 배너(배너 소리 포함)가 짧은 확인음을 대신한다 (HbStaging.cs)
            if (UseNewUi) HbStageCleared(lastStage, cur);
            else Sfx.Play("ui_confirm", 0.8f);
        }
        lastStage = cur;

        if (cur >= Balance.Stages.Length)
            return "<color=#ffd76a><b>모든 행성 탐사기지 완성</b></color>\n<size=17><color=#c8d4e0>자원을 모아 탐사선과 기지를 계속 강화하세요</color></size>";

        var st = Balance.Stages[cur];

        // 이 단계의 행성이 아직 잠겨 있으면: 행성 이름은 ???로 가리고, 기지 강화부터 하라고 안내한다
        int needPlanet = Mathf.Min(cur, Balance.Planets.Length - 1);
        if (!state.IsPlanetUnlocked(needPlanet))
        {
            int evo = state.Level(Balance.Up.BaseEvolve);
            return "<color=#ffd76a><b>" + (cur + 1) + "단계 " + (cur == Balance.Stages.Length - 1 ? "용암 채굴" : "???") + "</b></color>  <size=17><color=#b4c3d2>기지를 강화하세요</color></size>\n"
                 + "<size=17><color=#9fe8ff>잠금 해제</color>  다음 기지/탐사선 강화 Lv " + needPlanet + " 필요 (현재 " + evo + ")</size>";
        }

        // 진행 줄: 채운 조건은 초록으로 바꿔 무엇이 남았는지 한눈에 보이게 한다
        bool lastSt = cur == Balance.Stages.Length - 1;
        string prog = lastSt
            ? (st.ore >= 0 ? Met(state.FinalOreMet, Balance.OreName[st.ore] + " " + Balance.Format(state.Mined(st.ore)) + " / " + Balance.Format(state.StageGoal(cur))) + "    " : "")
              + Met(state.BasesBuilt >= Balance.Planets.Length, "기지 " + state.BasesBuilt + " / " + Balance.Planets.Length)
            : st.ore >= 0
            ? Met(state.Mined(st.ore) >= state.StageGoal(cur), Balance.OreName[st.ore] + " " + Balance.Format(state.Mined(st.ore)) + " / " + Balance.Format(state.StageGoal(cur)))
              + (cur == 0 ? "    " + (state.IsBaseBuilt(0) ? Met(true, "기지 완료") : "기지 <color=#ffd76a>B</color>로 건설") : "")
            : Met(state.BasesBuilt >= Balance.Planets.Length, "기지 " + state.BasesBuilt + " / " + Balance.Planets.Length);
        string run = "";   // 회차는 화면에 적지 않는다
        // 제목(금색)이 먼저 읽히도록 목표 설명은 한 단계 흐린 색으로 둔다
        return run + "<color=#ffd76a><b>" + st.title + "</b></color>  <size=17><color=#b4c3d2>" + string.Format(state.Data.expedition > 1 ? st.goal.Replace("기지를 세우고 ", "") : st.goal, st.ore >= 0 ? Balance.Format(state.StageGoal(cur)) : state.EvolveCap.ToString(), state.EvolveCap.ToString()) + "</color></size>\n<size=17><color=#9fe8ff>진행</color>  " + prog + "</size>";
    }

    static string Met(bool done, string s) => done ? "<color=#8ff0c8>" + s + "</color>" : s;

    void ShowFeedback(string msg)
    {
        if (UseNewUi)
        {
            // 새 UI: 오른쪽 위 알림 카드로 보낸다. 타이머는 그대로 돌린다 (시추 설비 알림이 이 값을 보고 차례를 기다린다, Drill.cs)
            feedbackTimer = 2.5f;
            HbUiKit.HomeboundUiBridge.Feedback(msg);
            return;
        }
        feedbackText.text = msg;
        feedbackTimer = 2.5f;
    }

    // ---------- 헬퍼 ----------

    static float Dist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // 색별 재질은 한 번만 만들어 같이 쓴다. .material은 호출마다 새 재질을 만들고, 오브젝트를 지워도 재질은 남아 누수가 된다.
    static readonly Dictionary<Color, Material> primMats = new Dictionary<Color, Material>();

    static GameObject MakePrim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Color color, Quaternion rot)
    {
        var go = GameObject.CreatePrimitive(type);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.transform.localRotation = rot;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var rend = go.GetComponent<Renderer>();
        if (!primMats.TryGetValue(color, out var pm) || pm == null)
        {
            pm = new Material(rend.sharedMaterial);   // 기본 재질을 복제해 색만 바꾼다 (보이는 결과는 .material과 같다)
            pm.color = color;
            primMats[color] = pm;
        }
        rend.sharedMaterial = pm;
        return go;
    }

    static void SetSize(SpriteRenderer sr, float width, float height)
    {
        if (sr.sprite == null) return;
        Vector3 nat = sr.sprite.bounds.size;
        if (nat.x <= 0 || nat.y <= 0) return;
        sr.transform.localScale = new Vector3(width / nat.x, height / nat.y, 1f);
    }

    // 한글 폰트 (모두 OFL, Assets/Resources/Fonts)
    //  본문·HUD: IBM Plex Sans KR Medium (작은 크기에서도 또렷하고 숫자가 반듯하다). 없으면 Noto Sans KR → 기본 폰트.
    //  제목·버튼·큰 글자: Do Hyeon (각진 기하학 형태라 우주 탐사 분위기에 맞다). 없으면 본문 폰트.
    static Font uiFont, headFont;
    static Font UiFont
    {
        get
        {
            if (uiFont == null) uiFont = Resources.Load<Font>("Fonts/IBMPlexSansKR-Medium");
            if (uiFont == null) uiFont = Resources.Load<Font>("Fonts/NotoSansKR-Regular");
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return uiFont;
        }
    }
    static Font HeadFont
    {
        get
        {
            if (headFont == null) headFont = Resources.Load<Font>("Fonts/DoHyeon-Regular");
            return headFont != null ? headFont : UiFont;
        }
    }
    const int HeadFontMinSize = 24;   // 이 크기 이상의 글자(제목·메뉴 버튼·비행 문구)는 제목 폰트로 쓴다

    static void UseHeadFont(Text t) { if (t != null) t.font = HeadFont; }

    // 글자가 칸보다 길면 minSize까지 줄여서 칸 안에 넣는다 (틀 밖으로 튀어나가지 않게)
    static void FitText(Text t, int minSize)
    {
        if (t == null) return;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.resizeTextForBestFit = true;
        t.resizeTextMaxSize = t.fontSize;
        t.resizeTextMinSize = Mathf.Min(minSize, t.fontSize);
    }

    // 얇은 테두리 틀의 9-슬라이스 크기 (Tools/make_thin_frames.ps1로 그린 이미지와 맞춘다)
    const int UiFrameBorder = 16;
    const int UiButtonBorder = 12;

    static Text MakeText(Transform parent, int size, TextAnchor anchor)
    {
        var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = size >= HeadFontMinSize ? HeadFont : UiFont;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }

    // selectFx: 메뉴용 선택 연출(마우스를 올리면 선택, 선택하면 왼쪽 금색 막대). 강화 칸처럼 직접 그리는 버튼은 끈다.
    static Button MakeButton(Transform parent, out Text label, float height = 60f, int font = 20, TextAnchor align = TextAnchor.MiddleLeft, bool selectFx = true)
    {
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        var btnImg = go.GetComponent<Image>();
        // 새 UI: 홀로그램 카드 (기본 / 고르면 밝은 시안). 예전 UI: Flow로 만든 버튼 그림
        var btnSprite = UseNewUi ? HbHolo.CardSprite(HbHolo.Card.Normal) : LoadUiSprite("Art/UI/ui_button_fit.png", UiButtonBorder);
        if (UseNewUi)
        {
            HbHolo.Sliced(btnImg, btnSprite);
            var hb = go.GetComponent<Button>();
            hb.transition = Selectable.Transition.SpriteSwap;
            var sel = HbHolo.CardSprite(HbHolo.Card.Selected);
            var ss = hb.spriteState;
            ss.highlightedSprite = selectFx ? btnSprite : sel;
            ss.selectedSprite = sel;
            ss.pressedSprite = sel;
            ss.disabledSprite = HbHolo.CardSprite(HbHolo.Card.Locked);
            hb.spriteState = ss;
        }
        else if (btnSprite != null)
        {
            btnImg.sprite = btnSprite; btnImg.type = Image.Type.Sliced; btnImg.color = Color.white;
            // 키보드로 고르면 밝은 발광 버튼 이미지로 바뀐다. 마우스를 올리면 그 버튼이 선택되므로(UiButtonFx)
            // '마우스 강조' 그림은 따로 쓰지 않는다 (키보드 선택 + 마우스 강조로 버튼 두 개가 밝게 보이지 않게)
            var hoverSprite = LoadUiSprite("Art/UI/ui_button_hover_fit.png", UiButtonBorder) ?? btnSprite;
            var hb = go.GetComponent<Button>();
            hb.transition = Selectable.Transition.SpriteSwap;
            var ss = hb.spriteState;
            ss.highlightedSprite = selectFx ? btnSprite : hoverSprite;
            ss.selectedSprite = hoverSprite;
            ss.pressedSprite = hoverSprite;
            ss.disabledSprite = btnSprite;
            hb.spriteState = ss;
        }
        else btnImg.color = new Color(0.2f, 0.25f, 0.45f, 0.95f);
        go.GetComponent<LayoutElement>().preferredHeight = height;
        label = MakeText(go.transform, font, align);
        var rt = label.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(16, 4);
        rt.offsetMax = new Vector2(-16, -4);
        FitText(label, 12);

        if (selectFx)
        {
            var acc = new GameObject("SelAccent", typeof(RectTransform), typeof(Image));
            acc.transform.SetParent(go.transform, false);
            var ai = acc.GetComponent<Image>();
            ai.color = UseNewUi ? HbHolo.Cyan : new Color(1f, 0.8f, 0.38f, 1f);
            ai.raycastTarget = false;
            var art = ai.rectTransform;
            art.anchorMin = new Vector2(0f, 0f);
            art.anchorMax = new Vector2(0f, 1f);
            art.pivot = new Vector2(0f, 0.5f);
            art.offsetMin = new Vector2(6f, 11f);
            art.offsetMax = new Vector2(10f, -11f);
            ai.enabled = false;
            var fx = go.AddComponent<UiButtonFx>();
            fx.button = go.GetComponent<Button>();
            fx.label = label;
            fx.accent = ai;
        }
        return go.GetComponent<Button>();
    }

    // 반투명 어두운 패널: 글자 뒤에 깔아 HUD를 읽기 쉽게 한다
    static Image MakePanel(Transform parent, Vector2 pos, Vector2 size, Vector2 anchor)
    {
        var go = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = new Color(0.02f, 0.04f, 0.08f, 0.55f);
        img.raycastTarget = false;
        // 큰 패널은 Flow로 만든 HUD 틀을 쓴다 (얇은 띠·작은 배경은 색 그대로)
        // 세로로 긴 패널은 세로 틀, 큰 패널은 HUD 틀, 얇은 띠(알림 배너)는 버튼 배경을 쓴다 (작은 띠는 색 그대로)
        Sprite frame = null;
        if (UseNewUi && size.x >= 120f && size.y >= 120f)
        {
            // 새 UI: 큰 판은 홀로그램 틀 (강화 창·이동 목록과 같은 모양)
            Place(go.GetComponent<RectTransform>(), pos, size, anchor);
            HbHolo.Skin(img, 1.3f);
            return img;
        }
        if (UseNewUi && size.x >= 200f && size.y <= 60f)
        {
            img.sprite = HbHolo.CardSprite(HbHolo.Card.Normal); img.type = Image.Type.Sliced; img.color = Color.white;
            Place(go.GetComponent<RectTransform>(), pos, size, anchor);
            return img;
        }
        if (size.x >= 120f && size.y >= size.x * 1.4f) frame = LoadUiSprite("Art/UI/ui_panel_tall_fit.png", UiFrameBorder);
        else if (size.x >= 120f && size.y >= 120f) frame = LoadUiSprite("Art/UI/ui_hud_frame_fit.png", UiFrameBorder);
        else if (size.x >= 200f && size.y <= 60f) frame = LoadUiSprite("Art/UI/ui_button_fit.png", UiButtonBorder);
        if (frame != null) { img.sprite = frame; img.type = Image.Type.Sliced; img.color = Color.white; }
        Place(go.GetComponent<RectTransform>(), pos, size, anchor);
        return img;
    }

    static void Place(RectTransform rt, Vector2 pos, Vector2 size, Vector2 anchor)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    static Sprite MakeGlowSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float r = size / 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - r) / r, dy = (y - r) / r;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
        }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }
}
