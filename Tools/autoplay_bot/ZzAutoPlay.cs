// HOMEBOUND 오토플레이 봇 (원본 보관: Tools/autoplay_bot/ZzAutoPlay.cs)
// - 게임 원본 Assets에는 넣지 않는다. Tools/autoplay_bot/apply_to_copy.ps1이 프로젝트 복사본에만 넣고
//   HbKeys.cs(복사본)에 가상 키 연결 줄(BotKey)을 더한다. 사용법은 Tools/autoplay_bot/README.md
// - 개발 빌드 + 실행 인자 -autoplay 일 때만 켜진다 (출시 빌드·에디터에서는 아무 일도 하지 않는다)
// - 하는 일: 새 게임(오프닝) → 튜토리얼 → 채굴·제출·강화·갈림길·회차 보상·연구 → 행성 이동·스캔·드론·재해 피하기
//   → 하모니 잔해 스캔·조사 → 1·2·3회차 → 미지의 행성(신호탑 3개·기록) → 엔딩·크레딧 → 타이틀에서 종료
// - 키 입력은 HbKeys.BotKey로 넣는다(이동·점프·스캔·채굴·상호작용·건설·광역 채굴). 숫자 키·Enter처럼 HbKeys를 거치지 않는
//   입력(행성 번호, 카드 고르기, 기록 화면 넘기기, 연구 창 출발)은 그 키가 부르는 게임 함수를 직접 부른다.
// - 결과: <exe 폴더>/../autoplay_out/ (bot_log.txt, summary.txt, shots/*.png, game_log 복사본)
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using HbUiKit;

// 부팅용 (파일 이름과 같은 MonoBehaviour). GameManager가 생기면 봇 코루틴을 GameManager 위에서 돌린다
public class ZzAutoPlay : MonoBehaviour
{
    bool started;
    void Update()
    {
        if (started || GameManager.ZzInstance == null) return;
        started = true;
        GameManager.ZzInstance.ZzStart();
    }
}

public partial class GameManager
{
    internal static GameManager ZzInstance => Hb;

    static bool ZzRequested()
    {
        if (!Debug.isDebugBuild || Application.isEditor) return false;
        return Array.IndexOf(Environment.GetCommandLineArgs(), "-autoplay") >= 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ZzBeforeScene()
    {
        if (!ZzRequested()) return;
        // 세이브는 임시 폴더 (사용자 세이브를 건드리지 않는다)
        GameState.SaveDirOverride = Path.Combine(Application.temporaryCachePath, "autoplay_save");
        try { if (Directory.Exists(GameState.SaveDirOverride)) Directory.Delete(GameState.SaveDirOverride, true); } catch { }
        Directory.CreateDirectory(GameState.SaveDirOverride);
        Application.runInBackground = true;   // 창이 포커스를 잃어도 멈추지 않게
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void ZzAfterScene()
    {
        if (!ZzRequested()) return;
        var go = new GameObject("ZzAutoPlay");
        DontDestroyOnLoad(go);
        go.AddComponent<ZzAutoPlay>();
    }

    // ================= 상태 =================
    string zzOut, zzShotDir;
    StreamWriter zzLogW;
    float zzReal0;
    int zzShotN;
    float zzNextPeriodic;
    const float ZzPeriodicShot = 45f;       // 정기 스크린샷 간격 (실제 초)
    const float ZzTimeScale = 2f;
    const float ZzRealLimit = 200f * 60f;   // 실제 시간 상한

    readonly Dictionary<string, int> zzDown = new Dictionary<string, int>();
    readonly HashSet<string> zzHeld = new HashSet<string>();
    bool zzMineHold;

    Vector3? zzGoal;
    float zzArrive = 1.5f;
    Vector3? zzLookAt;
    float zzPitchWant = 6f;
    Vector3 zzStuckPos; float zzStuckT; int zzStuckCount; float zzDetourT; Vector3 zzDetourDir;
    int zzStuckEvents, zzDetours, zzFallbacks;
    bool zzDodging; int zzDodges;

    bool zzFinal, zzEndingRequested, zzFinished;
    int zzTrip;
    float zzShopCheckAfter = -1f;
    bool zzWantShop;
    int zzDroneSends, zzTravels, zzBuys, zzConverts;
    readonly HashSet<Deposit> zzBad = new HashSet<Deposit>();

    // 기록
    int zzLastRun = -1, zzLastStage = -1;
    int[] zzLastLevels;
    float zzRunRealStart, zzRunGameStart;
    readonly List<string> zzTimeline = new List<string>();
    readonly Dictionary<string, int> zzCounters = new Dictionary<string, int>();
    HazardPhase zzLastHazPhase = HazardPhase.Idle;
    readonly Dictionary<HazardStrike, bool> zzStrikeInside = new Dictionary<HazardStrike, bool>();
    string zzLastNova;
    int zzErrors, zzExceptions, zzWarnings;
    readonly HashSet<string> zzOnce = new HashSet<string>();
    int zzLastLit = 0;

    // 성능
    class ZzPerf { public int n; public double sum; public int over33, over50, over100, over250; public float max; public readonly List<float> all = new List<float>(); }
    readonly Dictionary<string, ZzPerf> zzPerf = new Dictionary<string, ZzPerf>();
    readonly List<string> zzHitches = new List<string>();
    int zzShotFrame = -10;

    // ================= 시작 =================
    internal void ZzStart()
    {
        string exeDir = Path.GetDirectoryName(Application.dataPath);
        zzOut = Path.GetFullPath(Path.Combine(exeDir, "..", "autoplay_out"));
        zzShotDir = Path.Combine(zzOut, "shots");
        Directory.CreateDirectory(zzShotDir);
        foreach (var f in Directory.GetFiles(zzShotDir, "*.png")) { try { File.Delete(f); } catch { } }
        zzLogW = new StreamWriter(Path.Combine(zzOut, "bot_log.txt"), false, new UTF8Encoding(true)) { AutoFlush = true };
        zzReal0 = Time.realtimeSinceStartup;
        HbKeys.BotKey = (id, kind) => ZzKey(id, kind);
        Application.logMessageReceived += ZzOnUnityLog;
        ZzLog("봇 시작: 화면 " + Screen.width + "x" + Screen.height + ", 품질 " + QualitySettings.GetQualityLevel() + ", 저장 폴더 " + GameState.SaveDirOverride);
        StartCoroutine(ZzFrameLoop());
        StartCoroutine(ZzMain());
    }

    void ZzOnUnityLog(string msg, string stack, LogType type)
    {
        if (type == LogType.Exception) zzExceptions++;
        else if (type == LogType.Error || type == LogType.Assert) zzErrors++;
        else if (type == LogType.Warning) zzWarnings++;
        else return;
        if (zzLogW != null && (zzExceptions + zzErrors <= 60 || type == LogType.Exception))
            ZzLog("[유니티 " + type + "] " + msg + (type == LogType.Exception ? "\n" + stack : ""));
    }

    bool ZzKey(string id, int kind)
    {
        if (kind == 0) return zzDown.TryGetValue(id, out int f) && f == Time.frameCount;
        return zzHeld.Contains(id);
    }

    // 다음 프레임의 Update에서 '이번 프레임에 눌림'으로 읽힌다 (코루틴은 Update 뒤에 돈다)
    void ZzPress(string id) => zzDown[id] = Time.frameCount + 1;

    float ZzReal => Time.realtimeSinceStartup - zzReal0;
    static string ZzClock(double s) { int t = Mathf.Max(0, (int)s); return (t / 60).ToString("00") + ":" + (t % 60).ToString("00"); }

    string ZzStamp()
    {
        int run = state != null ? state.Data.expedition : 0;
        int st = state != null ? state.CurrentStage : 0;
        double rs = state != null ? state.Data.runSeconds : 0;
        return "[실 " + ZzClock(ZzReal) + " | 게임 " + ZzClock(Time.time) + " | " + run + "회차 " + (st + 1) + "단계 회차시간 " + ZzClock(rs) + " | 행성 " + planetIndex + "]";
    }

    void ZzLog(string s)
    {
        try { zzLogW?.WriteLine(ZzStamp() + " " + s); } catch { }
    }

    void ZzCount(string k, int add = 1) { zzCounters.TryGetValue(k, out int v); zzCounters[k] = v + add; }

    string ZzShotPrefix()
    {
        int run = state != null ? state.Data.expedition : 0;
        return "r" + run + "_";
    }

    void ZzShot(string name)
    {
        if (Time.frameCount - zzShotFrame < 3) return;   // 같은 프레임에 두 장 찍지 않는다
        zzShotN++;
        string file = zzShotN.ToString("000") + "_" + ZzShotPrefix() + name + ".png";
        ScreenCapture.CaptureScreenshot(Path.Combine(zzShotDir, file));
        zzShotFrame = Time.frameCount;
        ZzLog("스크린샷 " + file);
    }

    void ZzShotOnce(string key, string name = null)
    {
        if (!zzOnce.Add(key)) return;
        ZzShot(name ?? key);
    }

    // ================= 매 프레임 =================
    IEnumerator ZzFrameLoop()
    {
        while (!zzFinished)
        {
            float dt = Time.deltaTime;
            // 배속: 오프닝·마지막 엔딩은 1배속(연출·곡을 제 속도로), 나머지는 2배속
            float want = (openingPlaying || zzFinal) ? 1f : ZzTimeScale;
            if (Time.timeScale > 0f && Mathf.Abs(Time.timeScale - want) > 0.01f) Time.timeScale = want;

            ZzPerfTick();
            ZzWatch();
            if (ZzUnknownWalking()) ZzUnknownTick(dt);
            else ZzSteer(dt);
            if (zzMineHold && ZzCanControl()) zzHeld.Add(KeyMine); else zzHeld.Remove(KeyMine);

            if (ZzReal >= zzNextPeriodic && worldReady)
            {
                zzNextPeriodic = ZzReal + ZzPeriodicShot;
                ZzShot(ZzPhase() + "_p" + planetIndex);
            }
            yield return null;
        }
    }

    string ZzPhase()
    {
        if (inTitle) return "title";
        if (openingPlaying) return "opening";
        if (zzFinal && (traveling || endingFlight)) return ZzUnknownWalking() ? "unknown" : "ending";
        if (endingFlight) return "liftoff";
        if (traveling) return "travel";
        if (expeditionOpen) return "result";
        if (forkOpen || KitModalUp) return "modal";
        if (upPanelOpen) return "shop";
        return "play";
    }

    void ZzPerfTick()
    {
        float ms = Time.unscaledDeltaTime * 1000f;
        if (Time.frameCount - zzShotFrame <= 2) return;   // 스크린샷 순간은 뺀다
        if (Time.frameCount < 10) return;
        string ph = ZzPhase();
        if (!zzPerf.TryGetValue(ph, out var p)) zzPerf[ph] = p = new ZzPerf();
        p.n++; p.sum += ms; if (ms > p.max) p.max = ms;
        if (ms > 33.4f) p.over33++;
        if (ms > 50f) p.over50++;
        if (ms > 100f) p.over100++;
        if (ms > 250f) p.over250++;
        if (p.all.Count < 400000) p.all.Add(ms);
        if (ms > 100f && zzHitches.Count < 400) zzHitches.Add(ZzStamp() + " " + ph + " " + ms.ToString("0") + "ms");
    }

    // 회차·단계·강화·재해·노바 대사·연출 지켜보기
    void ZzWatch()
    {
        if (state == null) return;
        var d = state.Data;
        // 노바 대사
        if (novaCur != zzLastNova)
        {
            zzLastNova = novaCur;
            if (!string.IsNullOrEmpty(novaCur))
            {
                ZzLog("노바: " + novaCur.Replace("\n", " / "));
                if (zzFinal && !ZzUnknownWalking()) StartCoroutine(ZzShotLater(1.2f, "ending_nova"));
            }
        }
        if (inTitle) return;
        // 회차
        if (d.expedition != zzLastRun && !openingPlaying)
        {
            if (zzLastRun >= 1)
            {
                string line = zzLastRun + "회차 끝: 실제 " + ZzClock(ZzReal - zzRunRealStart) + ", 게임 " + ZzClock(Time.time - zzRunGameStart);
                zzTimeline.Add(ZzStamp() + " " + line);
                ZzLog(line);
            }
            zzLastRun = d.expedition;
            zzRunRealStart = ZzReal; zzRunGameStart = Time.time;
            zzEndingRequested = false; zzLastStage = -1;
            zzTimeline.Add(ZzStamp() + " " + d.expedition + "회차 시작 (메모리 " + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576) + "MB)");
            ZzLog(d.expedition + "회차 시작");
        }
        int st = state.CurrentStage;
        if (st != zzLastStage)
        {
            if (zzLastStage >= 0)
            {
                string s = d.expedition + "회차 " + (zzLastStage + 1) + "단계 완료 → " + (st >= Balance.Stages.Length ? "귀환 준비" : (st + 1) + "단계");
                zzTimeline.Add(ZzStamp() + " " + s);
                ZzLog(s);
            }
            zzLastStage = st;
        }
        // 강화 구매
        if (zzLastLevels == null || zzLastLevels.Length != d.levels.Length) zzLastLevels = (int[])d.levels.Clone();
        for (int i = 0; i < d.levels.Length; i++)
        {
            if (d.levels[i] != zzLastLevels[i])
            {
                if (d.levels[i] > zzLastLevels[i])
                {
                    zzBuys++;
                    ZzCount("buy_r" + d.expedition);
                    ZzLog("강화 구매: " + Balance.Upgrades[i].name + " Lv" + d.levels[i]);
                }
                zzLastLevels[i] = d.levels[i];
            }
        }
        // 재해
        if (hazardPhase != zzLastHazPhase)
        {
            if (hazardPhase == HazardPhase.Warning)
            {
                ZzCount("haz_r" + d.expedition);
                ZzCount("haz_kind" + HazardKind);
                ZzLog("재해 경고: " + Balance.HazardNames[HazardKind] + " (" + Balance.Planets[planetIndex].name + ")");
                StartCoroutine(ZzShotLater(1.0f, "hazard_warn_k" + HazardKind, "hw" + d.expedition + "_" + HazardKind));
            }
            else if (hazardPhase == HazardPhase.Active)
            {
                StartCoroutine(ZzShotLater(HazardKind == 1 ? 4f : 2.5f, "hazard_active_k" + HazardKind, "ha" + d.expedition + "_" + HazardKind));
                if (HazardKind == 1) StartCoroutine(ZzShotLater(10f, "blizzard_mid", "bz" + d.expedition));
            }
            zzLastHazPhase = hazardPhase;
        }
        // 맞은 횟수: 원이 터지는 순간 원 안에 있었는가
        if (hazardStrikes.Count > 0 && probe != null)
        {
            foreach (var s in hazardStrikes)
            {
                bool inside = !s.done && Dist(probe.position, s.pos) < s.radius;
                if (zzStrikeInside.TryGetValue(s, out bool was) && was && s.done && !InHazardSafeZone())
                {
                    ZzCount("hit_r" + d.expedition);
                    ZzLog("재해 원에 맞음 (종류 " + s.type + ", 반지름 " + s.radius.ToString("0.0") + ")");
                }
                zzStrikeInside[s] = inside;
            }
        }
        else if (zzStrikeInside.Count > 0) zzStrikeInside.Clear();

        // 미지의 행성 신호탑
        if (unknownTowers.Count > 0)
        {
            int lit = 0;
            foreach (var t in unknownTowers) if (t.lit) lit++;
            if (lit != zzLastLit)
            {
                zzLastLit = lit;
                if (lit > 0)
                {
                    ZzLog("미지의 행성: 신호탑 " + lit + "/" + unknownTowers.Count + " 켬");
                    StartCoroutine(ZzShotLater(0.4f, "unknown_tower" + lit));
                    if (lit == unknownTowers.Count) { StartCoroutine(ZzShotLater(2.6f, "unknown_final_flash")); StartCoroutine(ZzShotLater(5.0f, "unknown_wreck_beam")); }
                }
            }
        }
        else zzLastLit = 0;
    }

    IEnumerator ZzShotLater(float realDelay, string name, string onceKey = null)
    {
        if (onceKey != null && zzOnce.Contains(onceKey)) yield break;
        if (onceKey != null) zzOnce.Add(onceKey);
        yield return new WaitForSecondsRealtime(realDelay);
        ZzShot(name);
    }

    bool ZzCanControl()
        => !inTitle && worldReady && !paused && !traveling && !endingFlight && !openingPlaying && !expeditionOpen
           && !forkOpen && !KitModalUp && mode == Mode.Planet && probe != null && !HbSettingsUp;

    // ================= 걷기·조준 =================
    void ZzReleaseMove()
    {
        zzHeld.Remove(HbKeys.Forward); zzHeld.Remove(HbKeys.Back); zzHeld.Remove(HbKeys.Left); zzHeld.Remove(HbKeys.Right);
    }

    static float ZzYawTo(Vector3 from, Vector3 to) { Vector3 d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }
    static float ZzFlat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    void ZzSteer(float dt)
    {
        ZzReleaseMove();
        zzHeld.Remove(KeyInteract);
        if (!ZzCanControl()) { zzDodging = false; return; }
        Vector3 p = probe.position;
        if (ZzThreat(out Vector3 away))
        {
            if (!zzDodging) { zzDodges++; ZzLog("재해 원 피하기 시작"); }
            zzDodging = true;
            float wy = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, wy, 720f * dt);
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, wy)) < 70f) zzHeld.Add(HbKeys.Forward);
            pitch = Mathf.MoveTowards(pitch, 4f, 90f * dt);
            return;
        }
        zzDodging = false;
        if (zzGoal.HasValue)
        {
            Vector3 g = zzGoal.Value;
            float dist = ZzFlat(p, g);
            if (dist > zzArrive)
            {
                // 기지로 갈 때는 게임의 길 지도(ReturnFlow.cs, 귀환 화살표와 같은 길)를 따라간다
                Vector3 steerTo = g;
                if (ZzFlat(g, BaseOrigin) < BaseReach + 6f && ZzFlat(p, BaseOrigin) > BaseReach + 4f) steerTo = ReturnFlowTarget(p);
                Vector3 dir = new Vector3(steerTo.x - p.x, 0f, steerTo.z - p.z).normalized;
                if (zzDetourT > 0f) { zzDetourT -= dt; dir = zzDetourDir; }
                float wy = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                yaw = Mathf.MoveTowardsAngle(yaw, wy, 420f * dt);
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, wy)) < 50f) zzHeld.Add(HbKeys.Forward);
                zzStuckT += dt;
                if (zzStuckT >= 1.0f)
                {
                    float moved = ZzFlat(p, zzStuckPos);
                    float expect = state.MoveSpeed * zzStuckT * 0.25f;
                    if (moved < Mathf.Min(1.2f, expect) && zzDetourT <= 0f)
                    {
                        zzStuckCount++; zzStuckEvents++;
                        float side = (zzStuckCount % 2 == 0) ? 1f : -1f;
                        Vector3 toGoal = new Vector3(g.x - p.x, 0f, g.z - p.z).normalized;
                        zzDetourDir = Quaternion.Euler(0f, side * (70f + 10f * Mathf.Min(zzStuckCount, 6)), 0f) * toGoal;
                        zzDetourT = 0.9f + 0.35f * Mathf.Min(zzStuckCount, 6);
                        zzDetours++;
                        ZzPress(KeyJump);
                    }
                    else if (moved > 2f) zzStuckCount = 0;
                    zzStuckPos = p; zzStuckT = 0f;
                }
                pitch = Mathf.MoveTowards(pitch, zzPitchWant, 60f * dt);
                return;
            }
        }
        if (zzLookAt.HasValue) ZzFacePoint(zzLookAt.Value, 300f * dt);
    }

    void ZzFacePoint(Vector3 at, float maxDeg)
    {
        Vector3 eye = probe.position + Vector3.up * EyeHeight;
        float wy = ZzYawTo(eye, at);
        float flat = ZzFlat(eye, at);
        float wp = Mathf.Clamp(Mathf.Atan2(eye.y - at.y, Mathf.Max(0.1f, flat)) * Mathf.Rad2Deg, -80f, 80f);
        yaw = Mathf.MoveTowardsAngle(yaw, wy, maxDeg);
        pitch = Mathf.MoveTowards(pitch, wp, maxDeg);
    }

    bool ZzFacing(Vector3 at, float tol = 4f)
    {
        Vector3 eye = probe.position + Vector3.up * EyeHeight;
        float flat = ZzFlat(eye, at);
        float wp = Mathf.Clamp(Mathf.Atan2(eye.y - at.y, Mathf.Max(0.1f, flat)) * Mathf.Rad2Deg, -80f, 80f);
        return Mathf.Abs(Mathf.DeltaAngle(yaw, ZzYawTo(eye, at))) < tol && Mathf.Abs(pitch - wp) < tol;
    }

    bool ZzThreat(out Vector3 away)
    {
        away = Vector3.zero;
        if (hazardStrikes.Count == 0 || probe == null || InHazardSafeZone()) return false;
        Vector3 p = probe.position;
        bool any = false;
        foreach (var s in hazardStrikes)
        {
            if (s.done) continue;
            Vector3 d = p - s.pos; d.y = 0f;
            float m = d.magnitude;
            float r = s.radius + 2.2f;
            if (m >= r) continue;
            any = true;
            Vector3 dir = m > 0.1f ? d / m : Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f) * Vector3.forward;
            away += dir * (r - m + 1f);
        }
        if (!any) return false;
        float half = Balance.Planets[planetIndex].half;
        Vector2 flat = new Vector2(p.x, p.z);
        if (flat.magnitude > half - 12f) away += new Vector3(-p.x, 0f, -p.z).normalized * 3f;   // 맵 끝으로 몰리지 않게
        away.y = 0f;
        away = away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.forward;
        return true;
    }

    // 목표까지 걷는다. 다 왔으면 true. 조작할 수 없게 되면(모달·비행) false
    // 목표 자리가 장애물(세워 둔 탐사선·잔해·바위) 안이면 가장 가까운 빈 자리로 옮긴다. 그 안에 서려다 시간을 다 썼다 (7차 마지막 오토플레이)
    Vector3 ZzFreeNear(Vector3 g)
    {
        float lim = Balance.Planets[planetIndex].half - 2f;
        if (!Blocked(g.x, g.z) && new Vector2(g.x, g.z).magnitude < lim) return g;
        for (float r = 0.5f; r <= 8f; r += 0.5f)
        {
            Vector3 best = g; float bd = float.MaxValue;
            for (int a = 0; a < 16; a++)
            {
                float ang = a * Mathf.PI / 8f;
                Vector3 q = g + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * r;
                if (Blocked(q.x, q.z) || new Vector2(q.x, q.z).magnitude >= lim) continue;
                float d = ZzFlat(q, probe.position);
                if (d < bd) { bd = d; best = q; }
            }
            if (bd < float.MaxValue) return best;
        }
        return g;
    }

    IEnumerator ZzWalk(Vector3 goal, float arrive, float timeout, string what, Action<bool> done)
    {
        goal = ZzFreeNear(goal);
        // 먼 목표는 걸어서 걸리는 시간만큼 기다린다 (눈보라 감속 몫 포함)
        timeout = Mathf.Max(timeout, ZzFlat(probe.position, goal) / Mathf.Max(1f, state.MoveSpeed) * 2.5f + 6f);
        zzGoal = goal; zzArrive = arrive; zzLookAt = null;
        zzStuckPos = probe.position; zzStuckT = 0f; zzStuckCount = 0; zzDetourT = 0f;
        float t = 0f, stallT = 0f, bestD = float.MaxValue;
        bool ok = false;
        while (true)
        {
            if (!ZzCanControl()) break;
            float dNow = ZzFlat(probe.position, goal);
            if (dNow <= arrive && !zzDodging) { ok = true; break; }
            // 목표 바로 곁(도착 거리 + 1.5m)에서 2초 동안 더 가까워지지 못하면 닿은 것으로 본다 (장애물 모서리에 붙은 자리)
            if (dNow < bestD - 0.05f) { bestD = dNow; stallT = 0f; } else stallT += Time.deltaTime;
            if (dNow <= arrive + 1.5f && stallT > 2f && !zzDodging) { ok = true; break; }
            t += Time.deltaTime;
            if (t > timeout)
            {
                ZzLog("걷기 시간 초과 (" + what + ", 남은 거리 " + ZzFlat(probe.position, goal).ToString("0.0") + "m, 막힘 " + zzStuckCount + "번)");
                ZzCount("walk_timeout");
                break;
            }
            yield return null;
        }
        zzGoal = null;
        done?.Invoke(ok);
    }

    IEnumerator ZzWaitGame(float sec)
    {
        for (float t = 0f; t < sec; t += Time.deltaTime) { if (!ZzCanControl()) yield break; yield return null; }
    }

    // ================= 큰 흐름 =================
    IEnumerator ZzMain()
    {
        float w = 0f;
        while (!worldReady && w < 240f) { w += Time.unscaledDeltaTime; yield return null; }
        ZzLog("월드 준비: " + Time.realtimeSinceStartup.ToString("0.0") + "초 (메모리 " + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576) + "MB)");
        zzTimeline.Add(ZzStamp() + " 월드 준비 " + Time.realtimeSinceStartup.ToString("0.0") + "초");
        yield return new WaitForSecondsRealtime(3f);
        ZzShot("title");
        yield return new WaitForSecondsRealtime(1f);
        // 처음부터 → 칸 1
        OpenSlotPicker(SlotMode.NewGame);
        yield return null; yield return null;
        ZzShot("title_slots");
        yield return new WaitForSecondsRealtime(1f);
        OnSlotChosen(1);
        ZzLog("새 게임 시작 (칸 1)");
        zzTimeline.Add(ZzStamp() + " 새 게임");
        float ow = 0f;
        while (!openingPlaying && ow < 5f) { ow += Time.unscaledDeltaTime; yield return null; }
        float o0 = ZzReal;
        float[] marks = { 2f, 7f, 13f, 20f, 28f, 38f };
        int mi = 0;
        while (openingPlaying && ZzReal - o0 < 120f)
        {
            if (mi < marks.Length && ZzReal - o0 >= marks[mi]) { ZzShot("opening_" + ((int)marks[mi]).ToString("00") + "s"); mi++; }
            yield return null;
        }
        ZzLog("오프닝 끝: " + (ZzReal - o0).ToString("0.0") + "초 (실제)");
        zzTimeline.Add(ZzStamp() + " 오프닝 끝 (" + (ZzReal - o0).ToString("0.0") + "초)");
        zzRunRealStart = ZzReal; zzRunGameStart = Time.time; zzLastRun = state.Data.expedition;
        yield return new WaitForSecondsRealtime(1.5f);
        ZzShot("after_opening");

        while (!zzFinished)
        {
            if (ZzReal > ZzRealLimit) { ZzLog("실제 시간 상한을 넘어 멈춤"); break; }
            if (ZzModalUp()) { yield return ZzModal(); continue; }
            if (inTitle)
            {
                if (zzFinal) { yield return ZzFinish(true); yield break; }
                yield return null; continue;
            }
            if (!worldReady || traveling || endingFlight || openingPlaying || paused) { yield return null; continue; }
            if (!ZzCanControl()) { yield return null; continue; }
            yield return ZzPlanetTask();
            yield return null;
        }
        if (!zzFinished) yield return ZzFinish(false);
    }

    bool ZzModalUp() => HbSummary.IsVisible || HbChoice.IsVisible || HbIdle.IsVisible || HbAchievements.IsVisible
                        || (expeditionOpen && !KitModalUp) || (paused && !inTitle && !traveling && !endingFlight);

    IEnumerator ZzModal()
    {
        zzMineHold = false; zzGoal = null;
        if (HbSummary.IsVisible)
        {
            yield return new WaitForSecondsRealtime(4.5f);   // 줄이 하나씩 나온다
            ZzShot("runend_summary");
            yield return new WaitForSecondsRealtime(1f);
            ZzLog("기록 화면 넘김");
            if (HbSummary.IsVisible) HbSummary.Continue();
            yield return new WaitForSecondsRealtime(1f);
            yield break;
        }
        if (HbChoice.IsVisible)
        {
            yield return new WaitForSecondsRealtime(0.8f);
            int pick = 0;
            string what;
            if (forkOpen)
            {
                int k = state.ForkDue;
                what = k >= 0 && k < ForkTitles.Length ? "갈림길 " + ForkTitles[k] : "갈림길 ?";
                if (k >= 0)
                {
                    ForkCards(k, out int[] ids);
                    int want = ZzForkPolicy(k);
                    int at = ids != null ? Array.IndexOf(ids, want) : -1;
                    pick = at >= 0 ? at : 0;
                }
                ZzShot("fork_k" + k);
            }
            else
            {
                what = "회차 보상";
                pick = 0;   // 연구 카드 (sim 기본과 같다)
                ZzShot("run_reward");
            }
            yield return new WaitForSecondsRealtime(1.2f);
            for (int g = 0; g < 8 && HbChoice.IsVisible && HbChoice.Selected != pick; g++)
            {
                HbChoice.MoveSelection(pick > HbChoice.Selected ? 1 : -1);
                yield return null;
            }
            ZzLog(what + ": " + (pick + 1) + "번째 카드 고름 (카드 " + HbChoice.Count + "장)");
            if (HbChoice.IsVisible) HbChoice.Confirm();
            yield return new WaitForSecondsRealtime(1f);
            yield break;
        }
        if (HbIdle.IsVisible) { ZzShotOnce("idle_reward"); yield return new WaitForSecondsRealtime(1f); HbIdle.Collect(); ZzLog("오프라인 보상 받음"); yield return new WaitForSecondsRealtime(0.5f); yield break; }
        if (HbAchievements.IsVisible) { ZzShotOnce("achievements"); yield return new WaitForSecondsRealtime(1f); HbAchievements.Hide(); ZzLog("도전 과제 창 닫음"); yield return new WaitForSecondsRealtime(0.5f); yield break; }
        if (expeditionOpen && !KitModalUp)
        {
            yield return new WaitForSecondsRealtime(1.0f);
            if (expMode == ExpMode.Depart)
            {
                ZzShot("research_before");
                int bought = 0;
                for (int g = 0; g < 40; g++)
                {
                    int best = -1; double bc = double.MaxValue;
                    for (int k = 0; k < Balance.Perks.Length; k++)
                        if (state.CanBuyPerk(k)) { double c = Balance.PerkCost(k, state.Data.perks[k]); if (c < bc) { bc = c; best = k; } }
                    if (best < 0) break;
                    TryBuyPerk(best);
                    bought++;
                    ZzLog("연구 구매: " + Balance.Perks[best].name + " Lv" + state.Data.perks[best]);
                    yield return new WaitForSecondsRealtime(0.25f);
                }
                if (bought > 0) { yield return new WaitForSecondsRealtime(0.6f); ZzShot("research_after"); }
                yield return new WaitForSecondsRealtime(1.0f);
                ZzLog("다음 탐사 출발 누름");
                DepartNextExpedition();
                yield return new WaitForSecondsRealtime(2f);
                ZzShot("new_run_start");
            }
            else { ZzLog("연구 창 닫기 (" + expMode + ")"); CloseExpeditionScreen(); }
            yield return new WaitForSecondsRealtime(0.5f);
            yield break;
        }
        if (paused) { ZzLog("일시정지가 열려 있어 닫음"); TogglePause(); yield return new WaitForSecondsRealtime(0.5f); }
    }

    // 갈림길 고르는 법 (balance_sim 기본 'ABABA' → 게임 갈림길 번호): 나르는 A, 캐는 B, 버는 A, 재해 A, 스캔 B
    static int ZzForkPolicy(int k)
    {
        switch (k)
        {
            case Balance.ForkHaul: return 1;
            case Balance.ForkDig: return 2;
            case Balance.ForkEarn: return 1;
            case Balance.ForkHazard: return 1;
            case Balance.ForkScan: return 2;
        }
        return 1;
    }

    // ================= 행성에서 할 일 하나 =================
    IEnumerator ZzPlanetTask()
    {
        if (upPanelOpen) { yield return ZzShop(); if (upPanelOpen) OpenUpgradePanel(false); yield break; }
        if (EndingReady() && !zzEndingRequested) { yield return ZzGoHome(); yield break; }
        int tp = ZzChoosePlanet();
        if (tp != planetIndex)
        {
            // 기지 곁이고 화물이 있으면 먼저 내린다 (떠나면 정제 없이 보관된다)
            if (state.CargoTotal > 0 && state.IsBaseBuilt(planetIndex) && ZzFlat(probe.position, BaseOrigin) < BaseReach + 25f)
            { yield return ZzSubmitAndShop(); yield break; }
            yield return ZzTravel(tp); yield break;
        }
        int ore = Balance.Planets[planetIndex].ore;
        if (!state.IsBaseBuilt(planetIndex))
        {
            if (state.Data.cargo[ore] >= Balance.BaseBuildCost) yield return ZzBuildBase();
            else yield return ZzMine(Balance.BaseBuildCost);
            yield break;
        }
        if (ZzHarmonyWanted()) { yield return ZzHarmony(); yield break; }
        if (state.CargoTotal >= state.CargoCap - 0.5) { yield return ZzUnload(); yield break; }
        if (zzWantShop || (zzShopCheckAfter > 0f && Time.time > zzShopCheckAfter && !droneBusy && ZzAffordable() > 0))
        {
            zzShopCheckAfter = -1f;
            yield return ZzSubmitAndShop(); yield break;
        }
        zzTrip++;
        yield return ZzMine(-1);
    }

    static readonly int[] ZzPrio =
    {
        (int)Balance.Up.Mining, (int)Balance.Up.Collect, (int)Balance.Up.Cargo, (int)Balance.Up.Refine, (int)Balance.Up.Drone,
        (int)Balance.Up.Engine, (int)Balance.Up.BaseEvolve, (int)Balance.Up.Drill, (int)Balance.Up.Scanner, (int)Balance.Up.DeepScanner, (int)Balance.Up.Signal,
    };

    IEnumerable<int> ZzPrioNow()
    {
        int st = Mathf.Min(state.CurrentStage, 3);
        bool needEvolve = !state.IsPlanetUnlocked(st) || (state.CurrentStage >= 3 && !state.IsPlanetUnlocked(3));
        if (needEvolve) yield return (int)Balance.Up.BaseEvolve;
        foreach (int i in ZzPrio) if (!(needEvolve && i == (int)Balance.Up.BaseEvolve)) yield return i;
    }

    int ZzAffordable()
    {
        int n = 0;
        foreach (int i in ZzPrio) if (!Balance.IsRemoved(i) && state.CanBuy(i)) n++;
        return n;
    }

    int ZzBlockedOre()
    {
        foreach (int i in ZzPrioNow())
        {
            if (Balance.IsRemoved(i) || !state.IsUnlocked(i) || state.IsMaxed(i)) continue;
            int o = state.CostOre(i);
            if (state.Data.warehouse[o] < state.Cost(i) && state.IsOreAvailable(o)) return o;
        }
        return -1;
    }

    int ZzChoosePlanet()
    {
        int cs = state.CurrentStage;
        int st = Mathf.Min(cs, 3);
        if (cs >= 3)
            for (int p = 0; p < Balance.Planets.Length; p++)
                if (state.IsPlanetUnlocked(p) && !state.IsBaseBuilt(p)) return p;
        if (state.IsPlanetUnlocked(st))
        {
            int b = ZzBlockedOre();
            // 두 번 캐러 나갈 때마다 한 번은 강화가 막힌 광물을 캐러 간다 (balance_sim choose_ore와 비슷)
            if (b >= 0 && b != st && (zzTrip / 2) % 2 == 1) return b;
            return st;
        }
        int o = state.CostOre((int)Balance.Up.BaseEvolve);
        for (int p = 0; p < Balance.Planets.Length; p++) if (Balance.Planets[p].ore == o && state.IsPlanetUnlocked(p)) return p;
        return planetIndex;
    }

    // ================= 채굴 =================
    Deposit ZzNearestDeposit(float maxDist)
    {
        Deposit best = null; float bd = maxDist;
        foreach (var d in deposits)
        {
            if (!d.scanned || d.t == null || zzBad.Contains(d)) continue;
            float dd = ZzFlat(probe.position, d.pos);
            if (dd < bd) { bd = dd; best = d; }
        }
        return best;
    }

    bool ZzScanReady => scanCooldownLeft <= 0f && !DischargeActive && !scanActive;

    // limitOre > 0: 이 행성 광물이 그만큼 화물에 차면 멈춘다. -1: 화물칸이 찰 때까지
    IEnumerator ZzMine(int limitOre)
    {
        int ore = Balance.Planets[planetIndex].ore;
        float tripT = 0f;
        int explore = 0;
        int startStage = state.CurrentStage;
        while (ZzCanControl())
        {
            if (state.CargoTotal >= state.CargoCap - 0.5) break;
            if (limitOre > 0 && state.Data.cargo[ore] >= limitOre) break;
            if (EndingReady() && !zzEndingRequested) break;
            if (tripT > 240f) { ZzLog("한 번 캐러 나간 시간이 240초를 넘어 돌아감"); break; }
            if (state.CurrentStage != startStage && ZzChoosePlanet() != planetIndex) break;
            if (zzShopCheckAfter > 0f && Time.time > zzShopCheckAfter && !droneBusy && ZzAffordable() > 0) break;

            var dep = ZzNearestDeposit(18f);
            if (dep == null && ZzScanReady)
            {
                ZzPress(KeyScan);
                ZzCount("scan");
                if (!zzOnce.Contains("scan_first")) StartCoroutine(ZzShotLater(0.6f, "scan_wave", "scan_first"));
                float t0 = Time.time;
                yield return ZzWaitGame(PingDuration + 0.25f);
                tripT += Time.time - t0;
                continue;
            }
            if (dep == null) dep = ZzNearestDeposit(70f);
            if (dep == null)
            {
                // 아무것도 없다: 다른 쪽으로 걸어가 스캔
                explore++;
                float half = Balance.Planets[planetIndex].half;
                float a = UnityEngine.Random.Range(0f, 360f);
                float r = Mathf.Clamp(ZzFlat(probe.position, BaseOrigin) + 22f, 20f, half - 12f);
                Vector3 g = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad) * r, 0f, Mathf.Cos(a * Mathf.Deg2Rad) * r);
                float t0 = Time.time;
                bool ok = false;
                yield return ZzWalk(g, 3f, 14f, "탐색", v => ok = v);
                tripT += Time.time - t0;
                if (explore > 12) { ZzLog("탐색 12번째: 매장지를 못 찾음"); ZzCount("explore_fail"); explore = 0; }
                continue;
            }
            explore = 0;
            // 광역 채굴: 주변에 드러난 광물이 둘 이상이면
            if (state.HasAreaBuff && !AreaBuffActive && areaCooldownLeft <= 0f)
            {
                int near = 0;
                foreach (var d in deposits) if (d.scanned && d.t != null && ZzFlat(dep.pos, d.pos) <= state.AreaRadius) near++;
                if (near >= 2 && ZzFlat(probe.position, dep.pos) < 8f) { ZzPress(KeyArea); ZzCount("area"); }
            }
            // 걸어가서 캔다
            {
                float t0 = Time.time;
                bool ok = false;
                yield return ZzWalk(dep.pos, Mathf.Min(1.7f, MineReach * 0.75f), 25f, "광물", v => ok = v);
                tripT += Time.time - t0;
                if (!ZzCanControl()) break;
                if (!ok) { zzBad.Add(dep); ZzCount("deposit_unreachable"); continue; }
            }
            {
                float t0 = Time.time;
                zzLookAt = dep.pos + Vector3.up * 0.3f;
                zzMineHold = true;
                float timeout = state.MineSecondsAt(ore) * 3f + 6f;
                float t = 0f;
                float lastProg = -1f, still = 0f;
                if (!zzOnce.Contains("mine_first")) StartCoroutine(ZzShotLater(1.2f, "mining", "mine_first"));
                while (ZzCanControl() && dep.t != null && deposits.Contains(dep))
                {
                    if (state.CargoTotal >= state.CargoCap - 0.5) break;
                    if (zzDodging) { zzMineHold = false; yield return null; zzMineHold = true; continue; }
                    t += Time.deltaTime;
                    if (t > timeout) { ZzLog("채굴 시간 초과: 진행 " + dep.progress.ToString("0.00")); zzBad.Add(dep); ZzCount("mine_timeout"); break; }
                    if (Mathf.Abs(dep.progress - lastProg) < 0.0001f) { still += Time.deltaTime; if (still > 3f && TargetDeposit() != dep) { yield return ZzWalk(dep.pos, 1.2f, 5f, "광물 다시", null); still = 0f; } }
                    else { still = 0f; lastProg = dep.progress; }
                    yield return null;
                }
                zzMineHold = false;
                zzLookAt = null;
                tripT += Time.time - t0;
            }
            if (limitOre < 0 && state.CargoTotal >= state.CargoCap - 0.5 && !zzOnce.Contains("cargo_full_first")) { zzOnce.Add("cargo_full_first"); ZzShot("cargo_full"); }
            yield return null;
        }
        zzMineHold = false;
        zzGoal = null; zzLookAt = null;
    }

    // ================= 내리기·강화 =================
    IEnumerator ZzUnload()
    {
        float far = ZzFlat(probe.position, BaseOrigin);
        if (far > 35f && state.HasDrone && DroneReady() && !DroneGrounded)
        {
            // 상호작용 키는 기지 밖이면 드론 (탐사선을 보고 있으면 행성 목록이 열리니 시선을 기지 반대쪽 땅으로)
            pitch = 30f;
            yield return null;
            ZzPress(KeyInteract);
            yield return ZzWaitGame(0.4f);
            if (droneBusy)
            {
                zzDroneSends++;
                ZzLog("드론으로 화물 보냄 (기지까지 " + far.ToString("0") + "m)");
                if (!zzOnce.Contains("drone_first")) StartCoroutine(ZzShotLater(0.5f, "drone_send", "drone_first"));
                zzShopCheckAfter = Time.time + 10f;
                yield break;
            }
            ZzLog("드론 호출이 안 됨 → 걸어서 제출");
        }
        yield return ZzSubmitAndShop();
    }

    Vector3 ZzBaseStand()
    {
        Vector3 p = probe.position;
        Vector3 dir = new Vector3(p.x - BaseOrigin.x, 0f, p.z - BaseOrigin.z);
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.right;
        dir.Normalize();
        // 세워 둔 탐사선(기지의 -z 쪽) 방향이면 비켜 선다: 기지를 보는데 탐사선이 가려 행성 목록이 열리지 않게
        if (Vector3.Dot(dir, Vector3.back) > 0.7f) dir = Quaternion.Euler(0f, dir.x >= 0f ? -65f : 65f, 0f) * dir;
        float d = Mathf.Clamp(BaseApproachR + 1.8f, 6f, BaseReach - 1.6f);
        return BaseOrigin + dir * d;
    }

    IEnumerator ZzSubmitAndShop()
    {
        zzWantShop = false;
        bool ok = false;
        yield return ZzWalk(ZzBaseStand(), 1.3f, 60f, "기지", v => ok = v);
        if (!ZzCanControl()) yield break;
        if (!AtBase())
        {
            yield return ZzWalk(BaseOrigin, BaseReach - 1.5f, 15f, "기지(가까이)", v => ok = v);
            if (!AtBase()) { ZzLog("기지에 닿지 못함"); ZzCount("base_unreachable"); yield break; }
        }
        Vector3 aim = BaseOrigin + Vector3.up * 2.2f;
        bool opened = false;
        for (int tryN = 0; tryN < 3 && !opened; tryN++)
        {
            zzLookAt = aim + Vector3.up * (tryN * 0.8f);
            for (float t = 0f; t < 1.2f && !ZzFacing(zzLookAt.Value); t += Time.deltaTime) { if (!ZzCanControl()) { zzLookAt = null; yield break; } yield return null; }
            ZzPress(KeyInteract);
            yield return ZzWaitGame(0.35f);
            opened = upPanelOpen;
            if (travelPanelOpen) { travelPanelOpen = false; ZzLog("기지를 보고 눌렀는데 행성 목록이 열림 (탐사선이 가림)"); ZzCount("aim_parked_instead"); }
        }
        zzLookAt = null;
        if (!opened)
        {
            if (!ZzCanControl()) yield break;
            zzFallbacks++;
            ZzLog("기지 조준 실패 → 제출·강화 창을 직접 연다 (AimingAtBase=" + AimingAtBase() + ", 커서 " + Cursor.lockState + ")");
            if (state.CargoTotal > 0) SubmitCargo();
            OpenUpgradePanel(true);
        }
        yield return ZzShop();
        if (upPanelOpen) OpenUpgradePanel(false);
    }

    IEnumerator ZzShop()
    {
        yield return ZzWaitGame(0.5f);
        if (!upPanelOpen) yield break;
        ZzCount("shop_open");
        if (zzCounters["shop_open"] <= 3 || !zzOnce.Contains("shop_r" + state.Data.expedition)) { zzOnce.Add("shop_r" + state.Data.expedition); ZzShot("upgrade_panel"); }
        for (int g = 0; g < 80; g++)
        {
            if (!upPanelOpen || forkOpen || KitModalUp || !ZzCanControl()) break;
            int idx = -1;
            foreach (int i in ZzPrioNow()) if (!Balance.IsRemoved(i) && state.CanBuy(i)) { idx = i; break; }
            if (idx < 0)
            {
                if (ZzTryConvert()) { yield return ZzWaitGame(0.3f); continue; }
                break;
            }
            int tile = hbBuildShown && hbUpMap != null ? Array.IndexOf(hbUpMap, idx) : -1;
            if (tile >= 0) { hbBuildSel = tile; HbBuildBuy(tile); }
            else BuyUpgrade(idx);
            yield return ZzWaitGame(0.3f);
            if (idx == (int)Balance.Up.BaseEvolve)
            {
                ZzLog("기지/탐사선 강화 → Lv" + state.Level(Balance.Up.BaseEvolve));
                StartCoroutine(ZzShotLater(2.2f, "evolve_lv" + state.Level(Balance.Up.BaseEvolve)));
                zzWantShop = true;   // 갈림길을 고른 뒤 다시 와서 마저 산다
                yield return ZzWaitGame(1.0f);
                yield break;
            }
        }
    }

    bool ZzTryConvert()
    {
        if (!state.ConvertOpenInRun) return false;
        for (int from = 2; from >= 0; from--)
        {
            if (!state.ConvertOpen(from)) continue;
            double g = state.ConvertGain(from, out bool fills);
            if (g <= 0 || !fills) continue;
            if (hbBuildShown && hbUpMap != null) HbBuildBuy(hbUpMap.Length + from);
            else state.Convert(from);
            zzConverts++;
            ZzLog("광물 변환: " + Balance.OreName[from] + " → " + Balance.OreName[from + 1] + " +" + g);
            return true;
        }
        return false;
    }

    // ================= 기지 건설 =================
    IEnumerator ZzBuildBase()
    {
        Vector3 stand = new Vector3(LandingX * 0.6f, 0f, 0f);
        bool ok = false;
        yield return ZzWalk(stand, 2.5f, 60f, "착륙 지점", v => ok = v);
        if (!ZzCanControl()) yield break;
        if (ZzFlat(probe.position, BaseOrigin) > BaseReach) yield return ZzWalk(BaseOrigin, BaseReach - 2f, 15f, "착륙 지점(가까이)", v => ok = v);
        ZzPress(KeyBuild);
        yield return ZzWaitGame(0.4f);
        if (!state.IsBaseBuilt(planetIndex))
        {
            zzFallbacks++;
            ZzLog("B로 기지가 안 세워짐 → TryBuildBase 직접");
            TryBuildBase();
        }
        if (state.IsBaseBuilt(planetIndex))
        {
            ZzLog("기지 건설: " + Balance.Planets[planetIndex].name);
            zzTimeline.Add(ZzStamp() + " 기지 건설 " + Balance.Planets[planetIndex].name);
            StartCoroutine(ZzShotLater(1.0f, "base_building_p" + planetIndex));
            StartCoroutine(ZzShotLater(3.0f, "base_built_p" + planetIndex));
            yield return ZzWaitGame(3.5f);
            zzWantShop = true;
        }
    }

    // ================= 행성 이동 =================
    IEnumerator ZzTravel(int tp)
    {
        int from = planetIndex;
        if (parkedProbe == null) { ZzLog("세워 둔 탐사선이 없어 바로 이동"); zzFallbacks++; TeleportTo(tp); yield return ZzWaitTravel(from, tp); yield break; }
        Vector3 c = parkedBounds.center;
        Vector3 side = probe.position - c; side.y = 0f;
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        Vector3 stand = c + side.normalized * (Mathf.Max(parkedBounds.extents.x, parkedBounds.extents.z) + 3f);
        bool ok = false;
        yield return ZzWalk(stand, 1.8f, 60f, "탐사선", v => ok = v);
        if (!ZzCanControl()) yield break;
        bool opened = false;
        for (int tryN = 0; tryN < 3 && !opened; tryN++)
        {
            zzLookAt = c + Vector3.up * (tryN * 0.7f - 0.5f);
            for (float t = 0f; t < 1.2f && !ZzFacing(zzLookAt.Value); t += Time.deltaTime) { if (!ZzCanControl()) { zzLookAt = null; yield break; } yield return null; }
            ZzPress(KeyInteract);
            yield return ZzWaitGame(0.35f);
            opened = travelPanelOpen;
            if (upPanelOpen) OpenUpgradePanel(false);
        }
        zzLookAt = null;
        if (!opened) { zzFallbacks++; ZzLog("탐사선 조준 실패 → 행성 목록을 직접 연다"); travelPanelOpen = true; }
        yield return new WaitForSecondsRealtime(0.4f);
        if (!zzOnce.Contains("travel_panel_" + state.Data.expedition)) { zzOnce.Add("travel_panel_" + state.Data.expedition); ZzShot("travel_panel"); yield return new WaitForSecondsRealtime(0.4f); }
        if (!state.IsPlanetUnlocked(tp)) { ZzLog("가려던 행성이 잠겨 있음: " + tp); travelPanelOpen = false; yield break; }
        TeleportTo(tp);
        yield return ZzWaitTravel(from, tp);
    }

    IEnumerator ZzWaitTravel(int from, int tp)
    {
        float r0 = ZzReal;
        float w = 0f;
        while (!traveling && w < 3f) { w += Time.unscaledDeltaTime; yield return null; }
        bool shot = false;
        while (traveling && ZzReal - r0 < 90f)
        {
            if (!shot && ZzReal - r0 > 1.6f && zzTravels < 6) { shot = true; ZzShot("travel_scene_" + from + "to" + tp); }
            yield return null;
        }
        travelPanelOpen = false;
        zzTravels++;
        ZzLog("행성 이동 " + Balance.Planets[from].name + " → " + Balance.Planets[Mathf.Max(0, planetIndex)].name + " (실제 " + (ZzReal - r0).ToString("0.0") + "초)");
        if (!zzOnce.Contains("arrive_" + tp + "_" + state.Data.expedition)) { zzOnce.Add("arrive_" + tp + "_" + state.Data.expedition); StartCoroutine(ZzShotLater(1.5f, "arrive_p" + tp)); }
    }

    // ================= 하모니 잔해 =================
    bool ZzHarmonyWanted()
        => harmonyRelic != null && state.Data.expedition >= 2 && HarmonySignalLiveOf(state.Data, planetIndex) && !harmonyInvestigating
           && !zzOnce.Contains("harmony_give_up_" + state.Data.expedition + "_" + planetIndex);

    IEnumerator ZzHarmony()
    {
        Vector3 c = harmonyRelicBounds.center;
        float ext = Mathf.Max(harmonyRelicBounds.extents.x, harmonyRelicBounds.extents.z);
        Vector3 side = probe.position - c; side.y = 0f;
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        bool ok = false;
        if (!HarmonySignalCaughtOf(state.Data, planetIndex))
        {
            float r = Mathf.Max(4f, state.ScanRadius * 0.6f);
            yield return ZzWalk(c + side.normalized * (ext + r * 0.5f), 2f, 60f, "하모니 잔해(스캔 자리)", v => ok = v);
            if (!ZzCanControl()) yield break;
            for (float t = 0f; t < 6f && !ZzScanReady; t += Time.deltaTime) { if (!ZzCanControl()) yield break; yield return null; }
            zzLookAt = c;
            ZzPress(KeyScan);
            yield return ZzWaitGame(PingDuration + 0.4f);
            if (HarmonySignalCaughtOf(state.Data, planetIndex))
            {
                ZzLog("하모니 신호 잡음");
                ZzShot("harmony_signal_p" + planetIndex);
            }
            else
            {
                ZzLog("하모니 신호를 못 잡음 (거리 " + HarmonyRelicGap(probe.position).ToString("0.0") + "m, 스캔 반경 " + state.ScanRadius + ")");
                zzOnce.Add("harmony_give_up_" + state.Data.expedition + "_" + planetIndex);
                zzLookAt = null;
                yield break;
            }
        }
        side = probe.position - c; side.y = 0f;
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        Vector3 stand = c + side.normalized * (ext + 1.6f);
        for (int k = 0; k < 3 && HarmonyRelicGap(probe.position) > HarmonyReach - 0.3f; k++)
        {
            yield return ZzWalk(stand, 1.0f, 25f, "하모니 잔해", v => ok = v);
            if (!ZzCanControl()) yield break;
            stand = c + Quaternion.Euler(0f, 60f * (k + 1), 0f) * side.normalized * (ext + 1.2f);
        }
        zzLookAt = c;
        yield return ZzWaitGame(0.4f);
        ZzPress(KeyInteract);
        yield return ZzWaitGame(0.3f);
        if (!harmonyInvestigating)
        {
            ZzLog("하모니 조사가 상호작용 키로 시작되지 않음 (거리 " + HarmonyRelicGap(probe.position).ToString("0.0") + "m) → 직접");
            zzFallbacks++;
            if (!TryHarmonyInteract()) { zzOnce.Add("harmony_give_up_" + state.Data.expedition + "_" + planetIndex); zzLookAt = null; yield break; }
        }
        StartCoroutine(ZzShotLater(0.5f, "harmony_investigate_p" + planetIndex));
        yield return ZzWaitGame(2.2f);
        StartCoroutine(ZzShotLater(0.3f, "harmony_log_p" + planetIndex));
        int logs = 0; for (int i = 0; i < 8; i++) if ((state.Data.harmonyLogs & (1 << i)) != 0) logs++;
        ZzLog("하모니 기록 조각: 모두 " + logs + "개");
        ZzCount("harmony_r" + state.Data.expedition);
        yield return ZzWaitGame(2.5f);
        zzLookAt = null;
    }

    // ================= 귀환 =================
    IEnumerator ZzGoHome()
    {
        ZzLog("귀환 준비 완료 → 남은 강화를 사고 탐사선으로");
        zzTimeline.Add(ZzStamp() + " 귀환 준비 완료");
        if (state.IsBaseBuilt(planetIndex))
        {
            yield return ZzSubmitAndShop();
            if (!ZzCanControl()) yield break;   // 갈림길이 떴다: 다녀와서 다시
            if (ZzAffordable() > 0) yield break;
        }
        if (parkedProbe == null) yield break;
        Vector3 c = parkedBounds.center;
        Vector3 side = probe.position - c; side.y = 0f;
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        bool ok = false;
        yield return ZzWalk(c + side.normalized * (Mathf.Max(parkedBounds.extents.x, parkedBounds.extents.z) + 3f), 1.8f, 60f, "탐사선(귀환)", v => ok = v);
        if (!ZzCanControl()) yield break;
        zzLookAt = c;
        for (float t = 0f; t < 1.2f && !ZzFacing(c); t += Time.deltaTime) yield return null;
        ZzPress(KeyInteract);
        yield return ZzWaitGame(0.4f);
        zzLookAt = null;
        if (!travelPanelOpen) { zzFallbacks++; travelPanelOpen = true; ZzLog("탐사선 조준 실패 → 목록 직접"); }
        yield return new WaitForSecondsRealtime(0.5f);
        ZzShot("travel_panel_return");
        bool final = state.IsFinalExpedition && !state.Data.finalSeen;
        if (final) { zzFinal = true; Time.timeScale = 1f; }
        travelPanelOpen = false;
        if (TryStartEnding())
        {
            zzEndingRequested = true;
            ZzLog(final ? "마지막 회차: 미지의 행성으로 출발 (1배속)" : "지구 귀환 출발");
            zzTimeline.Add(ZzStamp() + (final ? " 미지의 행성으로 출발" : " 지구 귀환 출발"));
            float r0 = ZzReal;
            float[] marks = { 0.8f, 1.8f, 3.0f, 4.5f, 6.5f };
            int mi = 0;
            while (mi < marks.Length && endingFlight && ZzReal - r0 < 20f)
            {
                if (ZzReal - r0 >= marks[mi]) { ZzShot("liftoff_" + mi); mi++; }
                yield return null;
            }
            if (final) StartCoroutine(ZzFinalWatch());
        }
        else { zzFinal = false; ZzLog("TryStartEnding 실패"); }
    }

    // 마지막 엔딩 동안 정기 스크린샷 (미지의 행성·지구·크레딧)
    IEnumerator ZzFinalWatch()
    {
        float next = ZzReal + 6f;
        bool stageSeen = false, stageDone = false;
        float creditStart = -1f;
        while (!inTitle && ZzReal < ZzRealLimit)
        {
            bool walking = ZzUnknownWalking();
            if (walking && !stageSeen) { stageSeen = true; ZzLog("미지의 행성 무대: 걷기 시작"); zzTimeline.Add(ZzStamp() + " 미지의 행성 착륙"); ZzShot("unknown_land"); }
            if (stageSeen && !walking && !stageDone && unknownTowers.Count > 0 && zzLastLit >= unknownTowers.Count) { stageDone = true; ZzLog("미지의 행성: 기록 장치 열림"); zzTimeline.Add(ZzStamp() + " 하모니 호 기록 열림"); }
            if (ZzReal >= next)
            {
                next = ZzReal + (walking ? 10f : 5f);
                ZzShot(walking ? "unknown_walk" : stageDone ? "ending_seq" : "final_flight");
            }
            if (creditStart < 0f && stageDone && unknownTowers.Count == 0 && novaCur == null) creditStart = ZzReal;
            yield return null;
        }
        zzTimeline.Add(ZzStamp() + " 타이틀로 돌아옴 (엔딩 끝)");
    }

    // ================= 미지의 행성 걷기 =================
    float zzUnkStuckT; Vector3 zzUnkStuckPos; float zzUnkDetourT; Vector3 zzUnkDetour; int zzUnkStuckN;

    bool ZzUnknownWalking() => unknownGuideRoot != null && unknownGuideRoot.activeInHierarchy && unknownPlayer != null && unknownTowers.Count > 0;

    void ZzUnknownTick(float dt)
    {
        ZzReleaseMove();
        zzHeld.Remove(KeyInteract);
        Vector3 p = unknownPlayer.position;
        bool allLit = true;
        foreach (var t in unknownTowers) if (!t.lit) { allLit = false; break; }
        Vector3 goal; bool inReach;
        if (!allLit)
        {
            int gi = UnknownNextUnlitInOrder();
            if (gi < 0) gi = 0;
            var tw = unknownTowers[gi];
            goal = tw.t.position;
            inReach = UnknownFlatDist(p, goal) - tw.radius < UnknownReach - 3f;
        }
        else
        {
            goal = UnknownWreckWorld();
            inReach = UnknownFlatDist(p, goal) - unknownWreckR < UnknownReach - 3f;
        }
        if (inReach) { zzHeld.Add(KeyInteract); zzUnkStuckT = 0f; return; }
        Vector3 dir = new Vector3(goal.x - p.x, 0f, goal.z - p.z).normalized;
        zzUnkStuckT += dt;
        if (zzUnkStuckT > 1.2f)
        {
            if (ZzFlat(p, zzUnkStuckPos) < 1.0f && zzUnkDetourT <= 0f)
            {
                zzUnkStuckN++;
                zzUnkDetour = Quaternion.Euler(0f, (zzUnkStuckN % 2 == 0 ? 1f : -1f) * 80f, 0f) * dir;
                zzUnkDetourT = 1.5f;
                ZzLog("미지의 행성: 막혀서 돌아감");
            }
            zzUnkStuckPos = p; zzUnkStuckT = 0f;
        }
        if (zzUnkDetourT > 0f) { zzUnkDetourT -= dt; dir = zzUnkDetour; }
        // 카메라 시선 기준으로 바꿔 누른다 (게임의 이동 키는 시선 방향 기준)
        float camY = cam != null ? cam.transform.eulerAngles.y : 0f;
        Vector3 local = Quaternion.Euler(0f, -camY, 0f) * dir;
        if (local.z > 0.35f) zzHeld.Add(HbKeys.Forward);
        if (local.z < -0.35f) zzHeld.Add(HbKeys.Back);
        if (local.x > 0.35f) zzHeld.Add(HbKeys.Right);
        if (local.x < -0.35f) zzHeld.Add(HbKeys.Left);
    }

    // ================= 끝 =================
    IEnumerator ZzFinish(bool completed)
    {
        zzFinished = true;
        ZzLog(completed ? "엔딩 뒤 타이틀 도착: 완주" : "완주하지 못하고 끝냄");
        yield return new WaitForSecondsRealtime(3f);
        ZzShot("title_after_ending");
        yield return new WaitForSecondsRealtime(1.5f);
        ZzWriteSummary(completed);
        try
        {
            string gl = Path.Combine(Application.persistentDataPath, "game_log.txt");
            if (File.Exists(gl)) File.Copy(gl, Path.Combine(zzOut, "game_log.txt"), true);
        }
        catch (Exception e) { ZzLog("게임 로그 복사 실패: " + e.Message); }
        zzLogW?.Flush();
        GameLog.QuitReason = "오토플레이 봇 종료";
        Time.timeScale = 1f;
        Application.Quit();
    }

    void ZzWriteSummary(bool completed)
    {
        var sb = new StringBuilder();
        sb.AppendLine("HOMEBOUND 오토플레이 요약 (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
        sb.AppendLine("완주: " + completed + ", 실제 " + ZzClock(ZzReal) + ", 게임 시간 " + ZzClock(Time.time) + " (오프닝·마지막 엔딩 1배속, 나머지 " + ZzTimeScale + "배속)");
        sb.AppendLine("화면 " + Screen.width + "x" + Screen.height + ", 유니티 오류 " + zzErrors + ", 예외 " + zzExceptions + ", 경고 " + zzWarnings);
        sb.AppendLine("강화 " + zzBuys + "번, 변환 " + zzConverts + "번, 드론 " + zzDroneSends + "번, 행성 이동 " + zzTravels + "번, 피하기 " + zzDodges + "번, 막힘 " + zzStuckEvents + "번(우회 " + zzDetours + "), 직접 호출로 넘어간 것 " + zzFallbacks + "번");
        sb.AppendLine();
        sb.AppendLine("[시간표]");
        foreach (var l in zzTimeline) sb.AppendLine(l);
        sb.AppendLine();
        sb.AppendLine("[숫자]");
        var keys = new List<string>(zzCounters.Keys); keys.Sort();
        foreach (var k in keys) sb.AppendLine(k + " = " + zzCounters[k]);
        sb.AppendLine("(haz_kind 0 유성우, 1 눈보라, 2 방전 폭풍, 3 분출 / hit = 경고 원이 터질 때 원 안)");
        sb.AppendLine();
        sb.AppendLine("[프레임] 장면, 프레임 수, 평균 fps, 중앙값/95%/99% ms, 최대 ms, >33ms, >50ms, >100ms, >250ms (스크린샷 순간 제외)");
        foreach (var kv in zzPerf)
        {
            var p = kv.Value;
            if (p.n == 0) continue;
            p.all.Sort();
            float Q(float q) => p.all[Mathf.Clamp((int)(q * (p.all.Count - 1)), 0, p.all.Count - 1)];
            sb.AppendLine(kv.Key + ", " + p.n + ", " + (1000.0 / (p.sum / p.n)).ToString("0.0") + ", " + Q(0.5f).ToString("0.0") + "/" + Q(0.95f).ToString("0.0") + "/" + Q(0.99f).ToString("0.0")
                + ", " + p.max.ToString("0") + ", " + p.over33 + ", " + p.over50 + ", " + p.over100 + ", " + p.over250);
        }
        sb.AppendLine();
        sb.AppendLine("[100ms 넘는 프레임]");
        foreach (var h in zzHitches) sb.AppendLine(h);
        File.WriteAllText(Path.Combine(zzOut, "summary.txt"), sb.ToString(), new UTF8Encoding(true));
    }
}
