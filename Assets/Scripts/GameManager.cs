using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager 본체: 공용 필드, 부팅(Boot·Awake), 에셋 읽기, 매 프레임 흐름(Update), 카메라·조명, glb 읽기.
// 기능별 나머지는 GameManager.*.cs(기지·채굴·스캔·행성·지형·하늘·UI 생성·HUD·메뉴·입력·엔딩)와 다른 partial 파일에 있다.
// 어느 파일이 무엇을 맡는지는 Docs/hb-구조-지도.md를 본다.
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
    float yaw = LookYawStart;     // 판을 바꿀 때 ResetLook이 처음 값으로 되돌린다 (GameManager.Input.cs)
    float pitch = LookPitchStart;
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

    Text cargoText, signalText, hintText;   // 왼쪽 위 목표·위쪽 알림·창고 글자는 키트 HUD가 맡아 만들지 않는다 (지우기 전: 커밋 7360332)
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
    static readonly float[] SunIntensity = { 1.15f, 0.95f, 0.6f, 0.95f };   // 크리스탈 행성은 어둡게: 결정·광물의 빛과 번개가 돋보이게 (PlanetFx.cs). 얼음 1.1→0.95: 화면 0.78 → 약 0.73 (환경_톤표 0.75 아래)
    static readonly Vector3[] SunEuler = { new Vector3(38, -40, 0), new Vector3(30, -60, 0), new Vector3(45, 20, 0), new Vector3(26, -20, 0) };
    static readonly Color[] AmbSky = { new Color(0.44f, 0.44f, 0.48f), new Color(0.42f, 0.52f, 0.68f), new Color(0.28f, 0.2f, 0.38f), new Color(0.38f, 0.22f, 0.2f) };
    static readonly Color[] AmbEquator = { new Color(0.32f, 0.31f, 0.32f), new Color(0.32f, 0.4f, 0.5f), new Color(0.2f, 0.15f, 0.27f), new Color(0.34f, 0.18f, 0.12f) };
    // 평소 안개 농도 (지수 제곱, 색 = 하늘 지평선 색). 빌드에서 안개가 처음 켜진 뒤(GraphicsSettings 안개 제거 끔) 화면 보고 정했다:
    //  0.009면 맵 가장자리 바위산(반경 half+62~80m, 약 170~220m)이 90% 넘게 묻혀 사라졌다. 이 값이면 그 거리에서 약 30~45%가 남는다.
    //  얼음은 흰 땅이 뿌옇게 떠서 가장 약하게, 크리스탈은 밝은 보라 지평선 색이 언덕을 평평하게 칠해서 조금 더 약하게
    static readonly float[] FogDensity = { 0.0075f, 0.006f, 0.0068f, 0.0072f };
    static readonly Color[] AmbGround ={ new Color(0.17f, 0.16f, 0.15f), new Color(0.18f, 0.22f, 0.28f), new Color(0.1f, 0.07f, 0.13f), new Color(0.36f, 0.13f, 0.05f) };
    // 광석 단단함: 채굴 시간 배율 (청색 1.0 → 금빛 1.6 → 보라 2.2 → 용암 2.8)
    static readonly float[] OreHardness = Balance.OreHardness;   // 파랑 < 노랑 < 보라 < 용암. 수치와 근거는 Balance.OreHardness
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
        HbAfterBuildUi();   // 키트 다리·메뉴를 만들고 남은 원본 UI 조각 자리를 맞춘다 (HbBridgeAccess.cs)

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

        // 행성 지표 원본 그림(2048² PNG)도 로딩 화면에서 읽는다: 처음 가는 행성의 이륙 프레임에 읽으면 130~170ms 멈췄다 (GroundPrewarm.cs).
        // 원본은 한 번 읽으면 끝까지 들고 있으므로(spriteCache) 첫 회차를 다 돌고 난 뒤의 메모리는 같다
        for (int p = 0; p < Balance.Planets.Length; p++)
        {
            if (!string.IsNullOrEmpty(Balance.Planets[p].mapFile)) LoadSpriteCached(Balance.Planets[p].mapFile);
            await Task.Yield();
        }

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

        NovaFirstHoldTick();   // NovaSayFirst가 줄에 넣은 대사의 머무는 시간 (GameManager.Hud.cs)
        HbSlotGuardTick();   // 칸 선택 창을 연 마우스 누름이 칸 버튼까지 누르지 않게 (SaveSlots.cs)
        bool settingsUp = HbSettingsUp;   // 설정 창 (타이틀·일시정지에서 연다): 키트 설정 화면 (HbMenus.cs)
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
}
