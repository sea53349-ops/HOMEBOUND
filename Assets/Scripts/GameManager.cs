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
    readonly Dictionary<int, List<OreGlowMat>> oreMats = new Dictionary<int, List<OreGlowMat>>();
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

    CanvasGroup expeditionGroup;   // 연구·출발 창(Prestige.cs)의 입력 막기용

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
            // CanvasGroup은 처음 한 번만 찾거나 붙이고 기억해 둔다 (창이 떠 있는 동안 매 프레임 GetComponent를 하지 않게)
            if (expeditionPanel != null)
            {
                if (expeditionGroup == null || expeditionGroup.gameObject != expeditionPanel)
                {
                    expeditionGroup = expeditionPanel.GetComponent<CanvasGroup>();
                    if (expeditionGroup == null) expeditionGroup = expeditionPanel.AddComponent<CanvasGroup>();
                }
                bool inter = !KitModalUp;
                if (expeditionGroup.interactable != inter) expeditionGroup.interactable = inter;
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
    float probeAirT;                       // 땅에서 뜬 뒤 흐른 시간 (0이면 땅 위)
    const float JumpLandMinAir = 0.15f;    // 이보다 짧게 떠 있었으면 착지 소리를 내지 않는다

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
        if (KeyDown(KeyJump, KeyCode.Space) && probeJumpY <= 0f && !upPanelOpen) { probeJumpVel = ProbeJumpSpeed; Sfx.Play("jump"); }
        probeJumpVel -= ProbeGravity * dt;
        probeJumpY += probeJumpVel * dt;
        if (probeJumpY <= 0f)
        {
            // 착지: 잠깐 떴다 내려온 경우(0.15초 미만)는 조용히. 착지하면 다음 발소리는 한 걸음 뒤부터
            if (probeAirT >= JumpLandMinAir) { Sfx.Play("jump_land"); stepDist = 0f; }
            probeAirT = 0f;
            probeJumpY = 0f; probeJumpVel = 0f;
        }
        else probeAirT += dt;
        p.y = SurfaceY(p.x, p.z) + 0.5f + probeJumpY;
        // 발걸음 소리: 1.6m마다 한 번. 공중에 떠 있는 동안은 내지 않는다
        if (probeJumpY <= 0f) stepDist += new Vector2(p.x - cur.x, p.z - cur.z).magnitude;
        if (stepDist >= 1.6f)
        {
            stepDist = 0f;
            Sfx.Step(planetIndex);
        }
        probe.position = p;
        probe.rotation = Quaternion.Euler(0, yaw, 0);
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
            // 다시 쓴 모델은 텍스처·메시뿐 아니라 재질도 처음 불러온 것을 그대로 함께 쓴다.
            // 예전에는 재질을 복제했지만, 광물 발광(UpdateOreGlow)은 광물 종류마다 같은 색이라 나눌 까닭이 없고
            // 복제본은 아무도 지우지 않아 남았다. SetupOreGlow가 같은 재질을 한 번만 목록에 넣는다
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

        SortOldHudUnderKit();
    }

    // 새 UI: 원본 캔버스(정렬 0)는 키트 HUD 캔버스(HbTheme.HudSortingOrder, -10)보다 위에 그려져, 옛 HUD 조각(재해 띠·F 안내·튜토리얼 카드 등)이
    // 새 HUD 패널 위에 겹쳤다. 옛 HUD 묶음(hud)만 따로 정렬하는 캔버스로 만들어 키트 HUD 바로 아래에 둔다.
    // 원본 캔버스 자체는 그대로 둔다: 이동 페이드·컷신 막·연구 창·로딩·세이브 칸·미지의 행성 안내는 지금처럼 키트 HUD를 덮어야 한다
    void SortOldHudUnderKit()
    {
        if (!UseNewUi || hud == null) return;
        var c = hud.GetComponent<Canvas>();
        if (c == null) c = hud.AddComponent<Canvas>();
        c.overrideSorting = true;
        c.sortingOrder = HbUiKit.HbTheme.HudSortingOrder - 1;
        if (hud.GetComponent<GraphicRaycaster>() == null) hud.AddComponent<GraphicRaycaster>();   // 하위 캔버스는 자기 레이캐스터가 있어야 클릭을 받는다 (행성 이동 목록)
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
        // 엔딩 기록과 회차 넘기기를 한 번에 저장한다: 크레딧 중에 끄면 finalSeen만 남고 회차가 그대로라
        //   이어하기 뒤 5를 누르면 지구 귀환 비행이 다시 돌았다 (메타 디렉터 채점)
        AchieveRunDone(state.Data.runSeconds);
        double gain = state.CompleteExpedition();
        state.Save();
        GameLog.Write("마지막 엔딩 끝: 항성 데이터 +" + gain + " → 자유 탐사 " + state.Data.expedition + "회차");

        // 5) 크레딧 → 감사 문구 → 타이틀
        yield return CreditsRoll();
        yield return ThanksCard("Thank You for Playing", 3f);
        // 무한 모드 안내: 엔딩 뒤에도 이어하기로 계속 탐사할 수 있다
        yield return ThanksCard("<b>무한 모드가 열렸습니다</b>\n<size=26><color=#c8d4e0>이어하기를 누르면 지금의 기지·강화를 그대로 가지고 계속 탐사해요.\n목표 광물과 강화 최대 레벨이 끝없이 커집니다.</color></size>", 4.5f);
        // 엔딩 뒤 자유 탐사: 이 세이브를 5회차로 넘겨 둔다. 이어하기를 하면 강화·기지가 이어진 채로 계속 캘 수 있다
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

        // 새 UI: 목표·연료·알림 글자는 꺼져 있고(HbAfterBuildUi), 인벤토리(화물 게이지·광물 칸)는 I 키로 열 때만 보인다.
        // 보이지 않는 글자는 만들지 않는다. 인벤토리가 막 열린 프레임에는 바로 새로 쓴다
        bool invShown = invRoot != null && invRoot.activeInHierarchy;
        bool invDue = hudTextDue || (UseNewUi && invShown && !invShownLast);
        invShownLast = invShown;
        bool invLive = !UseNewUi || invShown;

        // 창고: 광물 2D 아이콘 + 수량 (이름 대신 아이콘을 쓴다. 아이콘이 없을 때만 이름을 적는다)
        for (int k = 0; invLive && invDue && k < oreAmtText.Length; k++)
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
        if (invLive) UpdateCargoBar(full);
        if (invLive && invDue)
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
            if (UseNewUi) StageClearTick();   // 새 UI: 목표 글자는 꺼져 있다. 단계 달성 배너만 챙긴다 (HbStaging.cs)
            else
            {
                stageText.text = StageText();
                UpdateFuelRowText();
            }
        }

        // 강화 창 칸: 고른 칸만 펼쳐 설명을 보여 준다 (PlayUI.cs). 창이 숨어 있으면 갱신하지 않는다
        UpdateUpgradeRows(canUp, hudTextDue);

        // 알림: 사라지는 동안만 색을 바꾸고, 크기는 글이 바뀔 때만 잰다 (preferredWidth는 매번 글자 배치를 다시 계산한다)
        if (UseNewUi) return;   // 새 UI: 알림은 키트 알림 카드가 맡고 옛 알림 글자는 꺼져 있다 (ShowFeedback)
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
    bool invShownLast;   // 지난 프레임에 인벤토리 창이 보였는지 (새 UI에서 막 열린 프레임에 글자를 바로 쓴다)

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
        int cur = StageClearTick();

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

    // 단계가 올라갔는지 확인하고 알린다 (StageText에서 떼어 냄: 새 UI는 목표 글자 없이 이것만 부른다). 지금 단계를 돌려준다
    int StageClearTick()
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
        return cur;
    }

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
