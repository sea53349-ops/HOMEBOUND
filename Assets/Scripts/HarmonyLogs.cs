using System.Collections;
using HbUiKit;
using UnityEngine;

// 하모니 호의 기록 조각: 2·3회차에 행성마다 놓인 하모니 호 잔해(신호탑·추락한 탐사선 조각·부서진 굴착기·쓰러진 신호탑) 하나를
//   스캔 파동으로 잡고(신호가 빛 기둥·빛 구슬로 반짝인다), 가까이 가서 상호작용 키로 조사하면 조각 하나를 얻는다 (회차당 4개, 모두 8개).
//   잔해는 1회차에도 그 자리에 서 있지만 신호가 없다. 조각을 다 찾은 뒤나 이번 회차에 이미 조사한 행성에서도 신호가 없다.
//   행성과 상관없이 찾은 순서대로 1→8: 회차가 바뀌면 같은 잔해에서 다음 조각이 나온다.
// 정사: 하모니 호가 돌아가지 못한 까닭은 연료가 아니라 엔진 고장이다. 이 성계에 내린 뒤 엔진이 떨리기 시작했고, 청색 결정 냉각재로 버티고
//   직접 뜯어 고쳐도 다시 멈췄으며, 갈아 끼울 부품이 성계에 없어 연료가 있어도 지구까지 갈 수 없었다. 그래서 귀환을 포기하고 광물 지도를 그려,
//   망가진 엔진의 마지막 분사로 신호가 멀리 닿는 성계 바깥 미지의 행성에 내려 신호탑으로 보냈다 (우리는 엔진이 멀쩡해 연료만 모으면 됐다는 대비).
//   조각은 이 순서대로 적는다 (1~2 엔진 이상 징후, 3~4 수리 실패·귀환 불가, 5~7 지도·신호, 8 마지막 분사로 미지의 행성에).
// 2회차 조각은 '먼저 온 탐사선이 있었다', 3회차 조각은 '그들이 지도를 그려 신호로 보냈다'까지 알려 주고,
// 엔딩(UnknownPlanet.cs)의 신호탑 기록에서 그 지도가 오프닝에 받은 광물 지도였다는 반전으로 이어진다.
// 이름: 첫 조각을 조사하기 전에는 화면 어디에도 '하모니 호'를 쓰지 않고 '??? 호'·'알 수 없는 신호'로 쓴다 (HarmonyName).
//   '이름이 밝혀졌다'는 따로 저장하지 않고 찾은 조각 비트(SaveData.harmonyLogs)가 하나라도 있는지(또는 마지막 엔딩을 봤는지)로 정한다: 조각을 받은 옛 세이브는 밝혀진 상태다.
// 세이브: 찾은 조각 = SaveData.harmonyLogs (비트마다 한 조각, 회차가 바뀌어도 남는다),
//   이번 회차에 조사를 마친 행성 = SaveData.harmonyRunMask (예전 '이번 회차에 조각을 찾은 행성'과 같은 비트라 옛 세이브와 맞는다),
//   이번 회차에 스캔으로 신호를 잡은 행성 = SaveData.harmonySignalMask (새 필드, 옛 세이브는 0 = 다시 스캔하면 된다). 두 마스크는 회차가 바뀌면 비운다.
// 찾은 조각은 연구 창의 '하모니 호 기록 보관함'에서 다시 읽는다 (ShowHarmonyArchive).
public partial class GameManager
{
    const int HarmonyLogCount = 8;

    static readonly string[] HarmonyLogLines =
    {
        "[하모니 호 기록 1] 대원 넷이 이 성계에 내렸다. 엔진에서 처음 듣는 떨림이 난다.",
        "[하모니 호 기록 2] 엔진 냉각관에 금이 갔다. 청색 결정을 냉각재로 써서 버텨 본다.",
        "[하모니 호 기록 3] 엔진을 직접 뜯어 고쳤다. 사흘 만에 다시 멈췄다.",
        "[하모니 호 기록 4] 갈아 끼울 부품이 이 성계에는 없다. 연료를 채워도 이 엔진으로는 지구까지 못 간다.",
        "[하모니 호 기록 5] 집에 가는 건 포기했다. 우리가 못 간 길을 누군가는 가도록 지도를 그린다.",
        "[하모니 호 기록 6] 네 행성의 광맥을 모두 적었다. 청색, 금빛, 보라, 용암.",
        "[하모니 호 기록 7] 지도를 신호에 실어 보냈다. 여기 세운 탑으로는 성계 밖까지 닿지 않는다.",
        "[하모니 호 기록 8] 엔진에 남은 건 마지막 분사 한 번뿐이다. 신호가 멀리 닿는 성계 바깥, 이름 없는 행성으로 간다.",
    };

    // 0번은 이름이 처음 밝혀지는 순간의 반응이다 (첫 조사는 언제나 0번 조각)
    static readonly string[] HarmonyNovaLines =
    {
        "기록 끝에 배 이름이 적혀 있어요. 하모니 호, 우리보다 먼저 온 탐사선이에요.",
        "청색 결정을 냉각재로 썼네요. 우리랑 똑같아서 이상하게 반가워요.",
        "사흘 만에 또 멈췄대요. 엔진 기침 소리, 남 일 같지 않네요.",
        "연료가 있어도 못 간다니… 우리 엔진이 멀쩡한 게 새삼 고마워요.",
        "지도요? 우리도 처음에 지도를 받았잖아요.",
        "우리가 받은 지도랑 순서가 똑같아요. 우연이겠죠?",
        "성계 밖까지 안 닿았다면… 우리가 받은 지도는 어디서 온 걸까요?",
        "마지막 분사로 성계 바깥까지… 요즘 잡히는 그 신호가 자꾸 생각나요.",
    };

    // 스캔으로 신호를 잡았을 때 노바 (이름을 모를 때 / 알 때)
    const string HarmonySignalNovaUnknown = "스캔에 낯선 신호가 섞였어요. 가까이 가서 조사해 봐요.";
    const string HarmonySignalNovaKnown = "하모니 호 신호가 또 잡혔어요. 가까이 가서 조사해 봐요.";

    // ---------- 이름 (첫 조각을 조사하기 전에는 ???) ----------
    const string HarmonyRealName = "하모니 호", HarmonyHiddenName = "??? 호";
    const string HarmonySignalKnownName = "하모니 호의 신호", HarmonySignalHiddenName = "알 수 없는 신호";
    const string HarmonyHintKnown = HarmonySignalKnownName + " 조사", HarmonyHintHidden = HarmonySignalHiddenName + " 조사";   // 매 프레임 새 문자열을 만들지 않게 미리 만든다

    // 조각을 하나라도 찾았거나, 잔해를 하나도 조사하지 않았어도 마지막 엔딩(미지의 행성에서 이름이 나온다)을 봤으면 밝혀진 것으로 친다
    static bool HarmonyNameKnownOf(SaveData d) => d != null && (d.harmonyLogs != 0 || d.finalSeen);
    bool HarmonyNameKnown => state != null && HarmonyNameKnownOf(state.Data);
    // 화면에 쓰는 배 이름. 밝혀지기 전에는 "??? 호"
    internal string HarmonyName() => HarmonyNameKnown ? HarmonyRealName : HarmonyHiddenName;
    string HarmonySignalName() => HarmonyNameKnown ? HarmonySignalKnownName : HarmonySignalHiddenName;

    // 도전 과제 이름: 과제 기록은 세이브 칸과 상관없이 하나라, 어느 칸에서든 조각을 하나라도 찾았으면(진행 > 0) 이름을 보인다
    static void DefineHarmonyAchievement()
    {
        bool known = HbAchievements.Progress(AchHarmony) > 0;
        HbAchievements.Define(AchHarmony, (known ? HarmonyRealName : HarmonyHiddenName) + "의 기록",
            (known ? HarmonyRealName + "의" : HarmonySignalHiddenName + "의") + " 기록 조각을 모두 모은다", HarmonyLogCount);
    }

    int HarmonyLogsFound
    {
        get
        {
            int n = 0;
            for (int i = 0; i < HarmonyLogCount; i++) if ((state.Data.harmonyLogs & (1 << i)) != 0) n++;
            return n;
        }
    }

    // ---------- 규칙 (세이브만 보고 정한다: 에디터 테스트가 리플렉션으로 부른다, AutoPlayTests_Meta.cs) ----------

    // 이번 회차에 나올 다음 조각 번호 (없으면 -1).
    // 조각은 행성 번호가 아니라 찾은 순서대로 나온다: 아직 못 찾은 조각 가운데 가장 앞 번호 (2회차 1→4, 3회차 5→8).
    //   어느 행성에서 먼저 조사하든 이야기 순서(연료 → 엔진 → 지도 → 신호 → 미지의 행성)가 지켜진다.
    //   2회차에는 앞 네 조각까지만, 3회차부터는 놓친 앞 조각을 먼저 채운 뒤 뒤 조각. 세이브 비트는 예전처럼 '조각 번호'라 옛 세이브와 맞는다
    static int NextHarmonyLogOf(SaveData d, int run)
    {
        int limit = run >= 3 ? HarmonyLogCount : run == 2 ? 4 : 0;
        for (int i = 0; i < limit; i++) if ((d.harmonyLogs & (1 << i)) == 0) return i;
        return -1;
    }

    int NextHarmonyLog(int run) => NextHarmonyLogOf(state.Data, run);

    // 행성 p의 잔해에 이번 회차 신호가 살아 있는가: 2회차부터, 이번 회차에 아직 조사하지 않았고, 남은 조각이 있다
    static bool HarmonySignalLiveOf(SaveData d, int p)
        => d != null && p >= 0 && p < 4 && d.expedition >= 2 && (d.harmonyRunMask & (1 << p)) == 0 && NextHarmonyLogOf(d, d.expedition) >= 0;

    // 스캔으로 신호를 잡아 조사할 수 있는 상태인가
    static bool HarmonySignalCaughtOf(SaveData d, int p) => HarmonySignalLiveOf(d, p) && (d.harmonySignalMask & (1 << p)) != 0;

    // 스캔 파동이 잔해에 닿았다: 새로 잡았으면 true
    static bool CatchHarmonySignalOf(SaveData d, int p)
    {
        if (!HarmonySignalLiveOf(d, p) || (d.harmonySignalMask & (1 << p)) != 0) return false;
        d.harmonySignalMask |= 1 << p;
        return true;
    }

    // 조사를 마쳤다: 얻은 조각 번호 (스캔 전·이미 조사함·남은 조각 없음이면 -1)
    static int InvestigateHarmonyOf(SaveData d, int p)
    {
        if (!HarmonySignalCaughtOf(d, p)) return -1;
        int idx = NextHarmonyLogOf(d, d.expedition);
        if (idx < 0) return -1;
        d.harmonyLogs |= 1 << idx;
        d.harmonyRunMask |= 1 << p;   // 한 회차에 행성마다 하나. 회차가 바뀌면 CompleteExpedition이 새 세이브를 만들며 비운다
        return idx;
    }

    // ---------- 잔해 오브젝트 (행성마다 하나, 기존 모델 재사용) ----------
    // 미지의 행성 기둥(크리스탈 unknown_pylon)은 쓰지 않는다 (사용자 결정 2026-12-15)
    // 암석: 부서진 탐사선(prop_probe_wreck, 맵 채우기의 '탐사선 잔해'와 같은 모델이라 암석에서는 그 장식을 따로 놓지 않는다)
    // 얼음: 추락한 탐사선 조각(unknown_wreck) · 크리스탈: 부서진 굴착기(decor_rock_drill) · 용암: 쓰러진 신호탑(prop_signal_tower를 눕히고 발치에 잔해 조각)
    static readonly string[] HarmonyRelicLabel = { "하모니 잔해: 부서진 탐사선", "하모니 잔해: 추락한 탐사선 조각", "하모니 잔해: 부서진 굴착기", "하모니 잔해: 쓰러진 신호탑" };
    // 놓을 각도(도, 튜토리얼 소품 HeroAngle 기준)와 맵 중심에서의 반경(m): 착륙 지점에서 약 45~65m, 다른 랜드마크와 다른 방향
    const float HarmonyRelicAngleOff = -40f, HarmonyRelicRadius = 58f;
    static readonly float[] HarmonyRelicTilt = { 0f, 0f, 9f, 40f };   // 용암: 신호탑이 비스듬히 쓰러져 땅에 박혀 있다
    const float HarmonyReach = 3.5f;          // 잔해 겉면(수평)에서 이 거리 안이면 조사할 수 있다(m)
    const float HarmonyInvestigateTime = 1.5f; // 조사 연출 길이(초)
    const float HarmonyPulsePeriod = 1.25f;    // 신호가 반짝이는 주기(초)
    const float HarmonyFlashTime = 0.8f;       // 스캔이 닿은 순간 크게 번쩍이는 시간(초)
    static readonly Color HarmonyBeamEdge = new Color(1f, 0.84f, 0.45f);   // 금빛 가장자리 (광물 기둥 색과 겹치지 않게)
    static readonly Color HarmonyBeamCore = new Color(0.85f, 0.96f, 1f);   // 청백 심

    GameObject harmonyWreckTpl, harmonyDrillTpl;
    GameObject harmonyRelic;
    Bounds harmonyRelicBounds;
    LineRenderer harmonyBeam, harmonyCore;
    Transform harmonyOrb;
    MeshRenderer harmonyOrbRend;
    MaterialPropertyBlock harmonyOrbMpb;
    float harmonyFlashT = -1f;
    bool harmonyInvestigating;

    // 로딩 진행률 수에는 넣지 않는다 (행성 고유 랜드마크와 같다). 없으면 맵 채우기의 잔해·신호탑으로 대신한다
    async System.Threading.Tasks.Task LoadHarmonyRelicAssets()
    {
        harmonyWreckTpl = await LoadGlbTemplateRaw("Models/unknown_wreck.glb", 6f);
        harmonyDrillTpl = await LoadGlbTemplateRaw("Models/decor_rock_drill.glb", 6.5f);
    }

    GameObject HarmonyRelicTemplate(int p)
    {
        switch (p)
        {
            case 0: return wreckTemplate;                                                   // 부서진 탐사선
            case 1: return harmonyWreckTpl != null ? harmonyWreckTpl : wreckTemplate;       // 추락한 탐사선 조각
            case 2: return harmonyDrillTpl != null ? harmonyDrillTpl : wreckTemplate;       // 부서진 굴착기
            default: return towerTemplate != null ? towerTemplate : wreckTemplate;          // 쓰러진 신호탑
        }
    }

    // 맵 채우기(MapFill.SpawnMapFill)에서 부른다: 광물보다 먼저 놓아 광물이 잔해 자리를 피한다
    void SpawnHarmonyRelic(Balance.PlanetDef def, int p)
    {
        harmonyRelic = null;
        harmonyBeam = harmonyCore = null;
        harmonyOrb = null;
        harmonyOrbRend = null;
        harmonyFlashT = -1f;
        harmonyInvestigating = false;
        if (p < 0 || p >= 4) return;
        var t = HarmonyRelicTemplate(p);
        if (t == null) { GameLog.Write("[맵] 하모니 잔해 모델 없음 (행성 " + p + ")"); return; }
        float size = p == 2 ? 6.5f : p == 3 ? 9f : 6f;
        int before = obstacles.Count;
        // 맵 채우기 규칙 그대로: 장애물·기지와 겹치지 않는 자리, 착륙 방향은 피하고, 자리가 없으면 반경·각도를 바꿔 다시 찾는다 (must)
        var go = SpawnPoi(t, HeroAngle[p] + HarmonyRelicAngleOff, HarmonyRelicRadius, 1f, size * 0.45f, true, true, HarmonyRelicLabel[p]);
        if (go == null) return;
        go.name = "HarmonyRelic";
        float tilt = HarmonyRelicTilt[p];
        if (tilt > 0f)
        {
            // 기울이면 모양이 바뀌므로 다시 땅에 맞추고 장애물 상자도 새로 잰다
            Vector3 c = RendererBounds(go).center;
            go.transform.rotation = go.transform.rotation * Quaternion.Euler(0f, 0f, tilt);
            // 기울어진 모델은 아래 끝만 땅에 닿아 떠 보인다: 높이의 22%(최소 1.5m)만큼 더 박는다 (사용자 지적 2026-12-15)
            float sinkTilt = tilt >= 20f ? -Mathf.Max(1.5f, RendererBounds(go).size.y * 0.22f) : SinkDepth * 0.5f;
            PlaceOnLowestGround(go, c.x, c.z, sinkTilt);
            if (obstacles.Count > before) obstacles[before] = RendererBounds(go);
        }
        if (p == 3 && harmonyWreckTpl != null)
        {
            // 쓰러진 신호탑 발치의 잔해 조각 (기존 모델 조합)
            Vector3 c = RendererBounds(go).center;
            for (int k = 0; k < 6; k++)
            {
                float a = (k * 60f + 30f) * Mathf.Deg2Rad;
                float x = c.x + Mathf.Cos(a) * 5f, z = c.z + Mathf.Sin(a) * 5f;
                if (!ClearOfObstacles(new Vector3(x, SurfaceY(x, z), z))) continue;
                var piece = Instantiate(harmonyWreckTpl);
                piece.SetActive(true);
                piece.transform.SetParent(go.transform, true);
                piece.transform.localScale = harmonyWreckTpl.transform.localScale * 0.55f / Mathf.Max(0.0001f, go.transform.lossyScale.x);
                piece.transform.rotation = Quaternion.Euler(0f, k * 47f, 0f);
                PlaceBottomOnGround(piece, x, z, SinkDepth * 0.5f);
                AddObstacle(piece);
                break;
            }
        }
        // 행성 색을 반쯤 섞는다 (맵 채우기의 잔해·신호탑과 같은 물들이기)
        TintRenderers(go, Color.Lerp(Color.white, HorizonTint[p], 0.5f));
        harmonyRelic = go;
        harmonyRelicBounds = RendererBounds(go);
        GameLog.Write("[맵] " + HarmonyRelicLabel[p] + " 놓음: (" + harmonyRelicBounds.center.x.ToString("F0") + ", " + harmonyRelicBounds.center.z.ToString("F0")
                      + "), 착륙 지점에서 " + Dist(harmonyRelicBounds.center, new Vector3(LandingX, 0f, 0f)).ToString("F0") + "m");
    }

    // 잔해 겉면까지의 수평 거리 (안이면 0)
    float HarmonyRelicGap(Vector3 pos)
    {
        var b = harmonyRelicBounds;
        float dx = Mathf.Max(0f, Mathf.Abs(pos.x - b.center.x) - b.extents.x);
        float dz = Mathf.Max(0f, Mathf.Abs(pos.z - b.center.z) - b.extents.z);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // ---------- 스캔으로 신호 잡기 (GameManager.Scan.cs 파동에서 매 프레임) ----------
    void HarmonyScanTick(Vector3 origin, float radius)
    {
        if (harmonyRelic == null || state == null) return;
        if (HarmonyRelicGap(origin) > radius) return;
        if (!CatchHarmonySignalOf(state.Data, planetIndex)) return;
        state.Save();
        bool known = HarmonyNameKnown;
        GameLog.Write("하모니 신호 잡음 (행성 " + planetIndex + ")");
        harmonyFlashT = 0f;   // 한 번 크게 번쩍
        Vector3 top = HarmonyMarkTop();
        SpawnPing(new Vector3(harmonyRelicBounds.center.x, harmonyRelicBounds.min.y, harmonyRelicBounds.center.z), 4f);
        VfxPopEx(VfxPillarTex, top + Vector3.up * 2f, new Vector2(2f, 8f), new Vector2(4f, 16f), 1.2f,
                 new Color(0.9f, 0.95f, 1f, 0.9f), new Color(1f, 0.84f, 0.45f, 0.5f), 0.3f, 2f, 2f);
        Sfx.Play("scan_find");
        ShowFeedback(HarmonySignalName() + " 감지 · 가까이 가서 " + KeyWith(KeyInteract, "F", "로", "로") + " 조사하세요");
        NovaEnqueue(known ? HarmonySignalNovaKnown : HarmonySignalNovaUnknown);
    }

    Vector3 HarmonyMarkTop() => new Vector3(harmonyRelicBounds.center.x, harmonyRelicBounds.max.y + 1.2f, harmonyRelicBounds.center.z);

    // ---------- 신호 표시: 빛 기둥 + 빛 구슬. 잡은 뒤 조사할 때까지 느리게 반짝인다 (UpdateScanner 끝에서 매 프레임) ----------
    void UpdateHarmonyMark(float dt)
    {
        bool on = harmonyRelic != null && state != null && HarmonySignalCaughtOf(state.Data, planetIndex);
        if (!on)
        {
            if (harmonyBeam != null && harmonyBeam.gameObject.activeSelf) HarmonyMarkShow(false);
            return;
        }
        if (harmonyBeam == null) HarmonyMarkCreate();
        if (!harmonyBeam.gameObject.activeSelf) HarmonyMarkShow(true);

        // 반짝임: 1.25초 주기로 밝아졌다 어두워진다. 흔들림·번쩍임을 끈 설정이면 일정한 밝기
        float pulse = HbShakeOff ? 0.85f : 0.62f + 0.38f * (0.5f + 0.5f * Mathf.Sin(Time.time * (2f * Mathf.PI / HarmonyPulsePeriod)));
        float flash = 0f;
        if (harmonyFlashT >= 0f)
        {
            harmonyFlashT += dt;
            float k = harmonyFlashT / HarmonyFlashTime;
            if (k >= 1f) harmonyFlashT = -1f;
            else flash = HbShakeOff ? 0f : 1f - k * k;
        }
        float bright = Mathf.Clamp01(pulse + flash);
        float w = 0.9f * (1f + 1.6f * flash) * (HbShakeOff ? 1f : 0.92f + 0.08f * pulse);
        Vector3 c = harmonyRelicBounds.center;
        float near = cam != null ? NearFade(c, cam.transform.position, 3f, 9f) : 1f;   // 바로 곁에서는 기둥이 화면을 덮지 않게 걷힌다
        float h = 20f + 8f * flash;
        Vector3 b0 = new Vector3(c.x, harmonyRelicBounds.min.y + 0.3f, c.z), b1 = b0 + Vector3.up * (harmonyRelicBounds.size.y + h);
        if (harmonyBeam.sharedMaterial != LineMat) w *= 2.2f;
        harmonyBeam.SetPosition(0, b0);
        harmonyBeam.SetPosition(1, b1);
        harmonyBeam.startWidth = w;
        harmonyBeam.endWidth = w * 0.3f;
        harmonyBeam.startColor = new Color(HarmonyBeamEdge.r, HarmonyBeamEdge.g, HarmonyBeamEdge.b, 0.75f * bright * near);
        harmonyBeam.endColor = new Color(HarmonyBeamEdge.r, HarmonyBeamEdge.g, HarmonyBeamEdge.b, 0f);
        harmonyCore.SetPosition(0, b0);
        harmonyCore.SetPosition(1, b0 + (b1 - b0) * 0.8f);
        harmonyCore.startWidth = w * 0.35f;
        harmonyCore.endWidth = w * 0.08f;
        harmonyCore.startColor = new Color(HarmonyBeamCore.r, HarmonyBeamCore.g, HarmonyBeamCore.b, bright * near);
        harmonyCore.endColor = new Color(HarmonyBeamCore.r, HarmonyBeamCore.g, HarmonyBeamCore.b, 0f);

        // 빛 구슬: 카메라를 보고, 멀어져도 화면에서 비슷한 크기로 보이게 거리만큼 키운다
        if (harmonyOrb != null && cam != null)
        {
            Vector3 top = HarmonyMarkTop();
            float dist = Vector3.Distance(cam.transform.position, top);
            float s = Mathf.Clamp(dist * 0.045f, 1.4f, 7f) * (1f + 0.8f * flash) * (HbShakeOff ? 1f : 0.9f + 0.15f * pulse);
            harmonyOrb.position = top;
            harmonyOrb.rotation = cam.transform.rotation;
            harmonyOrb.localScale = new Vector3(s, s, 1f);
            harmonyOrbMpb.SetColor("_TintColor", new Color(0.62f, 0.6f, 0.5f, 0.5f + 0.5f * bright));   // 0.5가 그림 원래 밝기 (셰이더가 ×2)
            harmonyOrbMpb.SetColor("_Color", new Color(1f, 0.95f, 0.8f, bright));
            harmonyOrbRend.SetPropertyBlock(harmonyOrbMpb);
        }
    }

    void HarmonyMarkCreate()
    {
        var parent = planetRoot != null ? planetRoot : harmonyRelic.transform;   // 행성을 떠나면 함께 지워진다. 잔해 아래에 두면 모델 배율이 구슬 크기에 곱해진다
        harmonyBeam = MakeBeamLine(parent, "HarmonyBeam");     // 광물 빛 기둥과 같은 선·재질 (색만 다르다)
        harmonyCore = MakeBeamLine(parent, "HarmonyBeamCore");
        var mat = VfxAdditiveMat(VfxOrbTex, null);
        if (mat != null)
        {
            var go = new GameObject("HarmonyOrb");
            go.transform.SetParent(parent, true);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            harmonyOrbRend = go.AddComponent<MeshRenderer>();
            harmonyOrbRend.sharedMaterial = mat;
            harmonyOrbRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            harmonyOrbRend.receiveShadows = false;
            if (harmonyOrbMpb == null) harmonyOrbMpb = new MaterialPropertyBlock();
            harmonyOrb = go.transform;
        }
    }

    void HarmonyMarkShow(bool on)
    {
        harmonyBeam.gameObject.SetActive(on);
        harmonyCore.gameObject.SetActive(on);
        if (harmonyOrb != null) harmonyOrb.gameObject.SetActive(on);
    }

    // ---------- 조사 (상호작용 키, GameManager.Input.cs) ----------

    // 잔해 곁에 있고 신호를 잡아 조사할 수 있다 (상호작용 안내도 이것으로 띄운다, Tutorial.cs)
    bool HarmonyInteractReady()
        => harmonyRelic != null && !harmonyInvestigating && mode == Mode.Planet && probe != null && state != null
           && HarmonySignalCaughtOf(state.Data, planetIndex) && HarmonyRelicGap(probe.position) <= HarmonyReach;

    // 잔해 곁이지만 아직 스캔하지 않았다: 상호작용 키를 누르면 스캔부터 하라고 알려 준다
    bool HarmonyNeedsScan()
        => harmonyRelic != null && mode == Mode.Planet && probe != null && state != null
           && HarmonySignalLiveOf(state.Data, planetIndex) && !HarmonySignalCaughtOf(state.Data, planetIndex) && HarmonyRelicGap(probe.position) <= HarmonyReach;

    string HarmonyInteractHint => HarmonyNameKnown ? HarmonyHintKnown : HarmonyHintHidden;

    // 상호작용 키를 잔해가 가져갔으면 true
    bool TryHarmonyInteract()
    {
        if (HarmonyInteractReady())
        {
            StartCoroutine(HarmonyInvestigateRun(planetIndex));
            return true;
        }
        if (HarmonyNeedsScan())
        {
            ShowFeedback("희미한 신호가 남아 있습니다. " + KeyWith(KeyScan, "E", "로", "로") + " 스캔해 신호를 잡으세요");
            Sfx.Play("scan_cooldown");
            return true;
        }
        return false;
    }

    // 1.5초 동안 잔해를 훑는 스캔 빛 → 기록 조각. 그사이 행성을 떠나면 그만둔다 (조각은 다음에 다시 조사하면 된다)
    IEnumerator HarmonyInvestigateRun(int p)
    {
        harmonyInvestigating = true;
        Vector3 c = harmonyRelicBounds.center;
        Vector3 foot = new Vector3(c.x, harmonyRelicBounds.min.y, c.z);
        Sfx.Play("tower_on");
        SpawnPing(foot, Mathf.Max(harmonyRelicBounds.extents.x, harmonyRelicBounds.extents.z) + 2f, false, HarmonyInvestigateTime);
        VfxPopEx(VfxPillarTex, c, new Vector2(1.5f, harmonyRelicBounds.size.y), new Vector2(3.5f, harmonyRelicBounds.size.y * 1.6f), HarmonyInvestigateTime,
                 new Color(0.75f, 0.92f, 1f, 0.8f), new Color(1f, 0.84f, 0.45f, 0.4f), 0.5f, 1.5f, 1f);
        ShowFeedback(HarmonySignalName() + " 조사 중...");
        var root = harmonyRelic;
        for (float t = 0f; t < HarmonyInvestigateTime; t += Time.deltaTime)
        {
            if (harmonyRelic == null || harmonyRelic != root || mode != Mode.Planet || planetIndex != p || traveling) { harmonyInvestigating = false; yield break; }
            yield return null;
        }
        harmonyInvestigating = false;
        GrantHarmonyLog(p);
    }

    void GrantHarmonyLog(int p)
    {
        bool firstName = !HarmonyNameKnown;
        int idx = InvestigateHarmonyOf(state.Data, p);
        if (idx < 0) return;
        state.Save();
        int n = HarmonyLogsFound;
        GameLog.Write("하모니 호 기록 조각 " + (idx + 1) + " 조사 (" + n + "/" + HarmonyLogCount + ", 행성 " + p + ")");
        HbToast.Show("기록 조각 " + n + " / " + HarmonyLogCount,
            firstName ? "잔해의 기록에서 배 이름을 읽었습니다: " + HarmonyRealName : HarmonyRealName + "의 기록을 읽었습니다", HbToastKind.Reward);
        Sfx.Play("scan_find");
        VfxPopEx(VfxPillarTex, HarmonyMarkTop(), new Vector2(2f, 6f), new Vector2(5f, 14f), 0.9f,
                 new Color(1f, 0.95f, 0.8f, 0.9f), new Color(1f, 0.84f, 0.45f, 0.3f), 0.2f, 2f, 3f);
        NovaEnqueueAs(HarmonyLogSpeaker, HarmonyLogLines[idx]);
        NovaEnqueue(HarmonyNovaLines[idx]);   // 첫 조각(0번)은 이름이 밝혀지는 반응
        HbAchievements.Report(AchHarmony, n);
        if (firstName) DefineHarmonyAchievement();   // 도전 과제 목록에도 이름이 보이게
    }

    // 연구 창의 보관함 버튼 글자 (Prestige.cs가 창을 열 때마다 부른다)
    string HarmonyArchiveTitle => HarmonyName() + " 기록 보관함";
    UnityEngine.UI.Text harmonyArchiveLabel;

    // 하모니 호 기록 보관함: 찾은 조각을 순서대로 다시 읽는다 (연구 창 버튼, Prestige.cs). 못 찾은 조각은 빈칸으로 둔다
    void ShowHarmonyArchive()
    {
        if (KitModalUp) return;
        string name = HarmonyName();
        var rows = new HbStat[HarmonyLogCount];
        for (int i = 0; i < HarmonyLogCount; i++)
        {
            bool have = (state.Data.harmonyLogs & (1 << i)) != 0;
            // 글자 줄(값 없음)은 키트가 한 줄 전체 폭으로 그린다 (HbSummary)
            rows[i] = new HbStat(have ? HarmonyLogLines[i] : "[" + name + " 기록 " + (i + 1) + "] · · · 아직 찾지 못했습니다", "");
        }
        HbSummary.Show(HarmonyArchiveTitle, "찾은 기록 " + HarmonyLogsFound + " / " + HarmonyLogCount, rows, () =>
        {
            HbSummary.Hide();
            uiConsumedFrame = UnityEngine.Time.frameCount;
        });
    }
}
