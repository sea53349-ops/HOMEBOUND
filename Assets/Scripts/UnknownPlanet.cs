using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using HbUiKit;

// 마지막 무대: 미지의 행성 (Docs/ENDING_PLAN.md)
//  - 3회차 귀환 준비를 마치고 탐사선 앞 목록(F)에서 5를 누르면, 지구 대신 신호 좌표의 미지의 행성으로 날아간다 (엔딩으로 가는 장면)
//  - 행성 맵·채굴·기지 규칙은 쓰지 않는 짧은 무대다: 행성 맵과 멀리 떨어진 하늘 위(UnknownOrigin)에 따로 만든다.
//    플레이어(우주인)를 1인칭으로 직접 걸어 큰 신호탑들을 찾아가 F를 길게 눌러 켜고, 다 켜면 드러난 잔해에서 기록을 연다
//    (본 게임과 같은 1인칭이라 몸은 그리지 않는다.
//     몸의 가슴 등은 남겨 앞을 비추는 헤드램프로 쓴다)
//  - 기록을 읽으면 지구로 귀환 → 크레딧 → 자유 탐사로 넘어간다 (GameManager.FinalEnding)
//  - 그림: 지면 Art/surface_unknown_v1.png (Gemini 나노바나나3), 모델: 수정 탑·잔해 (Gemini 컨셉 → VARCO 3D),
//    신호탑·탐사선 잔해·행성 모델은 기존 것을 쓴다. 파일이 없으면 코드로 만든 대체물을 쓴다
//  - 이 무대는 GameManager.Update가 traveling 동안 일찍 반환하므로 코루틴 안에서 입력·카메라를 직접 돌린다 (Esc 일시정지 없음: 다른 비행 연출과 같다)
public partial class GameManager
{
    static readonly Vector3 UnknownOrigin = new Vector3(0f, 9000f, 0f);   // 행성 맵(0 근처)·비행 장면(5000)과 겹치지 않는 높이

    // ---------- 조정 값 (숫자만 바꿔 다듬는다) ----------
    const float UnknownHoldTime = 1.4f;          // F를 이만큼 누르고 있으면 켜진다
    const float UnknownTowerSize = 40f;          // 신호탑 크기 (m, 가장 긴 변)
    const float UnknownReach = 9f;               // 탑·잔해 밑동에서 이 거리 안이면 F로 켤 수 있다
    const float UnknownWalkMin = 8f, UnknownWalkMax = 15f;   // 걷는 속도: 게임 이동 속도(state.MoveSpeed)를 이 범위로 자른다
    const float UnknownWalkRadius = 260f;        // 걸을 수 있는 둥근 범위 (UnknownWalkCenter 기준)
    const float UnknownHintTime = 240f;          // 진전 없이 이만큼 지나면 노바가 길을 알려 준다
    const float UnknownHintRepeat = 90f;         // 그 뒤로 다시 알려 주는 간격
    const float UnknownFogStart = 110f, UnknownFogEnd = 620f, UnknownFarClip = 1800f;
    const float UnknownEyeHeight = 1.6f, UnknownCamPitch0 = 6f;   // 1인칭 눈높이 (발에서 m), 착륙 직후 시선 (아래로 6도)
    const float UnknownPitchMin = -70f, UnknownPitchMax = 70f;    // 40m 신호탑 꼭대기까지 올려다볼 수 있게
    const int UnknownGroundN = 256;              // 지면 격자 칸 수
    const float UnknownGroundSize = 1600f;       // 지면 한 변 (m): 걷는 범위 끝에서도 안개 끝까지 땅이 이어지게
    static readonly Vector2 UnknownWalkCenter = new Vector2(0f, 140f);
    // 소리·마지막 탑 연출
    // 음악: 미지의 행성에 착륙하는 순간 엔딩 곡(ending.mp3)이 시작해 크레딧까지 한 소스로 끊기지 않고 이어진다 (Sfx.cs 장면 음악).
    // 걷는 시간이 길면 곡의 숨 자리(177초 → 28.5초)에서 반복한다. 무대가 끝나도 끄지 않는다 (지구 도착 Travel.cs가 크기만 0.6으로 바꾼다)
    public static float UnknownMusicLevel = 0.7f;      // 무대 동안 엔딩 곡 크기 (곡 기본 크기에 곱한다. 노바·기록 대사와 발걸음 아래)
    public static float UnknownMusicFadeIn = 4f;       // 착륙 때 엔딩 곡이 커지는 시간
    const float UnknownFinalFlashPeak = 0.42f, UnknownFinalFlashTime = 0.6f;   // 마지막 탑: 화면 번쩍임 (한 번, 짧게)
    const float UnknownFinalShake = 0.16f, UnknownFinalShakeTime = 1.1f;       // 마지막 탑: 흔들림 (화면 흔들림 설정을 따른다)
    const float UnknownFinalPopTime = 1.8f, UnknownFinalPopWidth = 14f;        // 마지막 탑: 빛 기둥이 크게 번졌다 가라앉는 시간·폭
    const float UnknownRevealDelay = 1.2f;                                     // 소리 정점(번쩍임) 뒤 잔해 위 빛 기둥이 서기까지 (번쩍임과 겹치지 않게)
    public static float UnknownFinalPeak = 2.55f;      // tower_final.wav의 정점 (파일 앞 1초를 잘라 3.55초 → 2.55초. 파일을 바꾸면 이 값도)
    public static float UnknownFinalChargeTop = 0.35f; // 정점 직전까지 빛 기둥이 차오르는 정도 (정점의 폭을 1로 볼 때)
    public static float UnknownFinalDuck = 0.35f, UnknownFinalDuckHold = 0.9f, UnknownFinalDuckRelease = 1.6f;   // 정점에서 엔딩 곡을 잠깐 낮춘다 (크기 배율, 유지, 회복 초)
    const float CreditsSkipHold = 1f;                                          // 크레딧 건너뛰기: 아무 키나 이만큼 누르고 있어야 한다
    // 크레딧 길이: 감사 카드 두 장(약 14초)이 끝나 타이틀로 갈 때 엔딩 곡이 숨 고르는 자리에서 다 줄어들게 맞춘다 (CreditsFitToBreath).
    // 곡은 미지의 행성부터 흘러 크레딧 시작 위치가 매번 다르므로, 반복 구간까지 따라가며 CreditsFitMinDur~CreditsMaxDur에 드는 첫 숨 자리를 고른다
    public static float CreditsMinDur = 24f, CreditsMaxDur = 40f;   // 크레딧 길이 (숨 자리를 못 맞출 때 CreditsMinDur)
    public static float CreditsFitMinDur = 18f;   // 숨 자리에 맞출 때는 이만큼까지 줄일 수 있다
    public static float CreditsBreathLead = 19f;  // 크레딧이 끝나고 숨 자리까지: 감사 카드 두 장 13.9초 + 타이틀로 줄어드는 약 5초
    const float CreditsMusicUp = 3f;                                           // 크레딧이 시작되면 엔딩 곡이 이 시간에 걸쳐 제 크기로

    // 신호탑·잔해 위치 (무대 원점 기준, 착륙한 탐사선이 원점. 켜야 하는 탑 수 = 이 배열 길이)
    static readonly Vector3[] UnknownTowerPos =
    {
        // 3개: 왼쪽 가까이 → 오른쪽 가운데 → 잔해(하모니 호) 앞. 지그재그로 걸으며 잔해 쪽으로 다가간다
        new Vector3(-70f, 0f, 60f), new Vector3(110f, 0f, 175f), new Vector3(-115f, 0f, 265f),
    };
    static readonly Vector3 UnknownWreckPos = new Vector3(-60f, 0f, 355f);
    static readonly Vector3 UnknownSpawnPos = new Vector3(5f, 0f, 14f);

    class UnknownTowerInfo
    {
        public Transform t;
        public Vector3 top;        // 꼭대기 (빛·신호 줄기가 나오는 곳)
        public float radius;       // 밑동 반지름 (지나갈 수 없다)
        public Light light;
        public LineRenderer beam;
        public bool lit;
        public float litT;         // 켜진 뒤 흐른 시간 (켜짐 번쩍임)
        public bool final;         // 마지막으로 켠 탑 (번짐이 더 크고 길다)
    }

    Transform unknownRoot;
    readonly List<Object> unknownOwned = new List<Object>();   // 무대가 만든 재질·메시·그림 (끝나면 지운다)
    readonly List<UnknownTowerInfo> unknownTowers = new List<UnknownTowerInfo>();
    readonly List<Vector3> unknownBlockers = new List<Vector3>();   // (세계 x, 세계 z, 반지름): 걸어서 지나갈 수 없는 곳
    Transform unknownWreck;
    Light unknownWreckLight;
    LineRenderer unknownWreckBeam;
    float unknownWreckR = 3f;
    // 엔딩 전용 하모니 호 모델. 일반 행성에 흩어진 잔해(MapFill)는 prop_probe_wreck.glb를 그대로 쓴다
    static string HarmonyShipModel => System.IO.File.Exists(System.IO.Path.Combine(Application.streamingAssetsPath, "Models/harmony_ship.glb"))
        ? "Models/harmony_ship.glb" : "Models/prop_probe_wreck.glb";
    Transform unknownPlayer, unknownPlayerBody;
    float unknownHintBoost;   // 노바가 길을 알려 줄 때 꺼진 탑의 안내 줄기를 잠깐 밝힌다
    Text unknownPrompt;
    RectTransform unknownBarFill;
    GameObject unknownPromptRoot;
    GameObject unknownGuideRoot;
    RectTransform unknownArrow;
    Text unknownGuideText;

    // 낮은 구릉: 두 겹의 노이즈 (m)
    static float UnknownHeight(float x, float z)
        => (Mathf.PerlinNoise(x * 0.011f + 3.1f, z * 0.011f + 7.7f) - 0.5f) * 9f
         + (Mathf.PerlinNoise(x * 0.05f + 1.3f, z * 0.05f + 4.2f) - 0.5f) * 1.4f;

    // 무대 좌표(원점 기준 x,z) → 지면 위 세계 좌표
    static Vector3 UnknownGround(float x, float z) => UnknownOrigin + new Vector3(x, UnknownHeight(x, z), z);

    // 지면 메시의 실제 높이 (격자 삼각형을 그대로 보간한다: 발이 땅에 뜨거나 묻히지 않게)
    static float UnknownMeshHeight(float x, float z)
    {
        float cell = UnknownGroundSize / UnknownGroundN;
        float x0 = -UnknownGroundSize / 2f, z0 = UnknownWalkCenter.y - UnknownGroundSize / 2f;
        float fx = (x - x0) / cell, fz = (z - z0) / cell;
        int i = Mathf.Clamp(Mathf.FloorToInt(fx), 0, UnknownGroundN - 1);
        int j = Mathf.Clamp(Mathf.FloorToInt(fz), 0, UnknownGroundN - 1);
        float u = Mathf.Clamp01(fx - i), v = Mathf.Clamp01(fz - j);
        float xa = x0 + i * cell, za = z0 + j * cell;
        float h00 = UnknownHeight(xa, za), h10 = UnknownHeight(xa + cell, za);
        float h01 = UnknownHeight(xa, za + cell), h11 = UnknownHeight(xa + cell, za + cell);
        if (u + v <= 1f) return h00 + u * (h10 - h00) + v * (h01 - h00);
        return h11 + (1f - u) * (h01 - h11) + (1f - v) * (h10 - h11);
    }

    // 세계 좌표 x,z의 지면 높이 (세계 y)
    static float UnknownFloorY(float wx, float wz) => UnknownOrigin.y + UnknownMeshHeight(wx - UnknownOrigin.x, wz - UnknownOrigin.z);

    // ---------- 무대 진행 ----------

    // 검은 화면에서 시작해 검은 화면으로 끝난다 (앞뒤 비행이 화면을 연다)
    IEnumerator UnknownPlanetStage()
    {
        traveling = true;
        hud.SetActive(false);
        if (pickaxeInstance != null) pickaxeInstance.SetActive(false);
        GameLog.Write("미지의 행성 무대 시작");

        // 모델 읽기 (없으면 null → 대체물)
        var towerTask = LoadGlbTemplate("Models/prop_signal_tower.glb", UnknownTowerSize);
        var probeWreckTask = LoadGlbTemplate(HarmonyShipModel, 10f);
        var pylonTask = LoadGlbTemplate("Models/unknown_pylon.glb", 10f);
        var debrisTask = LoadGlbTemplate("Models/unknown_wreck.glb", 6f);
        yield return new WaitUntil(() => towerTask.IsCompleted && probeWreckTask.IsCompleted && pylonTask.IsCompleted && debrisTask.IsCompleted);
        GameObject towerTpl = towerTask.IsFaulted ? null : towerTask.Result;
        GameObject wreckTpl = probeWreckTask.IsFaulted ? null : probeWreckTask.Result;
        GameObject pylonTpl = pylonTask.IsFaulted ? null : pylonTask.Result;
        GameObject debrisTpl = debrisTask.IsFaulted ? null : debrisTask.Result;

        bool ok = true;
        try
        {
            BuildUnknownScene(towerTpl, wreckTpl, pylonTpl, debrisTpl);
        }
        catch (System.Exception e)
        {
            Debug.LogError("미지의 행성 무대 만들기 실패: " + e);
            ok = false;
        }
        foreach (var t in new[] { towerTpl, wreckTpl, pylonTpl, debrisTpl }) if (t != null) Destroy(t);

        if (ok)
        {
            var inner = UnknownStageInner();
            while (true)
            {
                object cur;
                try
                {
                    if (!inner.MoveNext()) break;
                    cur = inner.Current;
                }
                catch (System.Exception e)
                {
                    Debug.LogError("미지의 행성 무대 오류: " + e);
                    break;
                }
                yield return cur;
            }
        }

        // 정리: 어떤 경로로 끝나도 검은 화면 + 무대 제거. 엔딩 곡은 끄지 않는다 (지구 귀환·크레딧까지 이어진다)
        if (fadeImage != null) fadeImage.color = Color.black;
        unknownShakeLeft = 0f;
        unknownFinalStartU = -1f;
        ClearUnknownStage();
        ClearNova();
        GameLog.Write("미지의 행성 무대 끝");
    }

    IEnumerator UnknownStageInner()
    {
        int towerN = unknownTowers.Count;
        Cursor.lockState = CursorLockMode.Locked;   // 마우스로 시점을 돌린다
        Cursor.visible = false;
        EnsureUnknownPrompt();
        BuildUnknownGuide();
        unknownGuideRoot.SetActive(false);

        // 1) 착륙: 하늘 높은 곳에서 우주인의 눈높이로 내려온다 (1인칭)
        float camYaw = 0f, camPitch = UnknownCamPitch0;
        Vector3 shipAt = UnknownGround(0f, 0f);
        Vector3 camFrom = shipAt + new Vector3(-40f, 90f, -90f);
        UnknownCamPose(camYaw, camPitch, out Vector3 camTo, out Quaternion rotTo);
        Quaternion rotFrom = Quaternion.LookRotation(shipAt - camFrom);
        cam.transform.position = camFrom;
        cam.transform.rotation = rotFrom;
        StartCoroutine(Fade(1f, 0f, 2.2f));
        Sfx.Play("land", 0.8f);
        Sfx.PlayScore("ending", UnknownMusicLevel, UnknownMusicFadeIn, false);   // 엔딩 곡 시작: 여기서부터 크레딧까지 한 곡 (반복은 Sfx.cs)
        NovaSayNow("착륙 완료… 여기예요, 지도에 없는 그 행성.", 1.8f);
        for (float t = 0f; t < 5f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / 5f);
            cam.transform.position = Vector3.Lerp(camFrom, camTo, k);
            cam.transform.rotation = Quaternion.Slerp(rotFrom, rotTo, k);
            UpdateUnknownFx();
            yield return null;
        }
        string[] countWord = { "한", "두", "세", "네", "다섯", "여섯", "일곱", "여덟" };
        string nWord = towerN >= 1 && towerN <= countWord.Length ? countWord[towerN - 1] : towerN.ToString();
        NovaEnqueue("저 커다란 탑들 보이세요? 신호는 저기서 나와요." + NovaNext + (HarmonyNameKnown   // 이름은 첫 기록 조각을 읽었을 때만 말한다 (HarmonyLogs.cs)
            ? "하모니 호 잔해에서 본 탑이랑 똑같이 생겼어요. 설마, 그 사람들이 여기까지…"
            : "지도에도 없는 행성에 누가 탑을 세웠을까요?"));
        NovaEnqueue("탑 " + nWord + " 개가 다 꺼지기 직전이에요. 걸어가서 하나씩 다시 켜 봐요." + NovaNext + "금빛 화살표가 가까운 탑을 가리켜요.");

        // 2) 걸어 다니며 신호탑을 켠다 → 다 켜면 잔해에서 기록을 연다
        string[] towerLines =
        {
            "하나 켜졌어요! 신호가 조금 또렷해졌어요.",
            "둘! 두 신호가 같은 곳을 가리키기 시작했어요.",
        };
        const string lastTowerLine = "다 켜졌어요! 신호가 모이는 저 빛 기둥으로 가 봐요.";
        string moveKeys = KeyLabel(HbKeys.Forward, "W") + KeyLabel(HbKeys.Left, "A") + KeyLabel(HbKeys.Back, "S") + KeyLabel(HbKeys.Right, "D");

        int lit = 0;
        int holdTarget = -2;          // -2 없음, -1 잔해, 0 이상 탑 번호
        float held = 0f;
        float stuck = 0f, nextHint = UnknownHintTime;   // 마지막 진전 뒤 흐른 시간
        float walkedT = 0f;
        float jumpY = 0f, jumpVel = 0f, stepDist = 0f, bob = 0f, airT = 0f;
        Vector3 vel = Vector3.zero;
        unknownGuideRoot.SetActive(true);
        while (true)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            walkedT += dt;

            // 시점: 마우스(잠겨 있을 때) + 방향키. 게임과 같은 감도
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                camYaw += Input.GetAxis("Mouse X") * HbLookSens;
                camPitch -= Input.GetAxis("Mouse Y") * HbLookSens;
            }
            if (Input.GetKey(KeyCode.LeftArrow)) camYaw -= LookSpeed * dt;
            if (Input.GetKey(KeyCode.RightArrow)) camYaw += LookSpeed * dt;
            if (Input.GetKey(KeyCode.UpArrow)) camPitch -= LookSpeed * 0.5f * dt;
            if (Input.GetKey(KeyCode.DownArrow)) camPitch += LookSpeed * 0.5f * dt;
            camPitch = Mathf.Clamp(camPitch, UnknownPitchMin, UnknownPitchMax);
            camYaw = Mathf.Repeat(camYaw, 360f);

            // 이동: 게임과 같은 이동 키·가속 방식 (카메라 방향 기준)
            Vector2 input = MoveKeys();
            if (input.sqrMagnitude > 1f) input.Normalize();
            Quaternion yawRot = Quaternion.Euler(0f, camYaw, 0f);
            Vector3 targetVel = (yawRot * Vector3.right * input.x + yawRot * Vector3.forward * input.y)
                                * Mathf.Clamp(state.MoveSpeed, UnknownWalkMin, UnknownWalkMax);
            vel = Vector3.Lerp(vel, targetVel, dt * 6f);
            Vector3 cur = unknownPlayer.position;
            Vector3 p = cur + vel * dt;
            p = UnknownClampWalk(p);
            if (KeyDown(KeyJump, KeyCode.Space) && jumpY <= 0f) { jumpVel = ProbeJumpSpeed; Sfx.Play("jump"); }
            jumpVel -= ProbeGravity * dt;
            jumpY += jumpVel * dt;
            if (jumpY <= 0f)
            {
                if (airT >= JumpLandMinAir) { Sfx.Play("jump_land"); stepDist = 0f; }
                airT = 0f;
                jumpY = 0f; jumpVel = 0f;
            }
            else airT += dt;
            p.y = UnknownFloorY(p.x, p.z) + jumpY;
            float moved = new Vector2(p.x - cur.x, p.z - cur.z).magnitude;
            if (jumpY <= 0f) stepDist += moved;   // 공중에서는 발소리 거리를 세지 않는다
            if (stepDist >= 1.8f && jumpY <= 0f) { stepDist = 0f; Sfx.Step(2); }
            unknownPlayer.position = p;
            // 1인칭: 몸(헤드램프)은 시선 쪽을 보고, 걸을 때 시점이 살짝 들썩인다 (화면 흔들림 설정을 따른다)
            Vector3 flatVel = new Vector3(vel.x, 0f, vel.z);
            unknownPlayer.rotation = Quaternion.Euler(0f, camYaw, 0f);
            bob += moved * 3.2f;
            float headBob = Mathf.Abs(Mathf.Sin(bob)) * 0.06f * Mathf.Clamp01(flatVel.magnitude / 4f) * HbShakeMul;

            // 가까운 목표 (켤 수 있는 탑 또는 잔해)
            bool allLit = lit >= towerN;
            int near = -2;
            float nearD = float.MaxValue;
            if (!allLit)
            {
                for (int i = 0; i < towerN; i++)
                {
                    var tw = unknownTowers[i];
                    if (tw.lit) continue;
                    float d = UnknownFlatDist(p, tw.t.position) - tw.radius;
                    if (d < UnknownReach && d < nearD) { nearD = d; near = i; }
                }
            }
            else if (UnknownFlatDist(p, UnknownWreckWorld()) - unknownWreckR < UnknownReach) near = -1;
            if (near != holdTarget) { held = 0f; holdTarget = near; }

            bool pressing = false;
            if (near != -2)
            {
                unknownPromptRoot.SetActive(true);
                string what = near >= 0 ? "신호탑 켜기 (" + (lit + 1) + "/" + towerN + ")" : "기록 장치 열기";
                unknownPrompt.text = KeyBold(KeyInteract, "F", "를", "를", "<color=#7ff3ff><b>", "</b></color>") + " 길게 눌러  " + what;
                pressing = KeyHeld(KeyInteract, KeyCode.F);
                held = pressing ? held + dt : Mathf.Max(0f, held - dt * 0.8f);
                unknownBarFill.anchorMax = new Vector2(Mathf.Clamp01(held / UnknownHoldTime), 1f);
            }
            else unknownPromptRoot.SetActive(false);

            // 누르는 동안 탑 꼭대기 빛이 차오른다 (떼면 꺼진다)
            for (int i = 0; i < towerN; i++)
            {
                var tw = unknownTowers[i];
                if (tw.lit || tw.light == null) continue;
                bool charging = i == holdTarget && held > 0f;
                tw.light.enabled = charging;
                if (charging) tw.light.intensity = 0.4f + 1.6f * (held / UnknownHoldTime) + Random.Range(-0.15f, 0.15f);
            }

            if (near != -2 && held >= UnknownHoldTime)
            {
                held = 0f;
                if (near == -1) break;   // 기록 장치 열기
                var tw = unknownTowers[near];
                tw.lit = true;
                tw.litT = 0f;
                if (tw.light != null) tw.light.enabled = true;
                lit++;
                stuck = 0f;
                nextHint = UnknownHintTime;
                holdTarget = -2;
                NovaSayNow(lit >= towerN ? lastTowerLine : towerLines[Mathf.Min(lit - 1, towerLines.Length - 1)], 2.4f);
                GameLog.Write("미지의 행성: 신호탑 " + lit + "/" + towerN);
                if (lit >= towerN)
                {
                    // 마지막 탑: 클라이맥스. 올라가는 음 + 한 번의 번쩍임 + 흔들림, 빛 기둥이 크게 번진 뒤 잔해 위에 빛이 선다
                    // 소리(tower_final)는 차오르다 UnknownFinalPeak초에 정점이 온다: 빛 기둥은 그때까지 차오르고, 번쩍임·흔들림·덕킹은 정점에 맞춘다
                    tw.final = true;
                    tw.litT = -UnknownFinalPeak;
                    unknownFinalStartU = Time.unscaledTime;
                    Sfx.Play("tower_final", 1f, 0f);   // 음높이 흔들림 0: 흔들면 정점 시각이 최대 5% 어긋난다
                    StartCoroutine(UnknownFinalPeakFx());
                    StartCoroutine(RevealUnknownWreckLater(UnknownFinalPeak + UnknownRevealDelay));
                }
                else Sfx.Play("tower_on", 0.9f);
            }

            // 카메라: 우주인의 눈 (누르는 동안 살짝 떨린다)
            UnknownCamPose(camYaw, camPitch, out Vector3 cp, out Quaternion cr);
            cp.y += headBob;
            if (pressing) cp += Random.insideUnitSphere * 0.03f * HbShakeMul;
            if (unknownShakeLeft > 0f)   // 마지막 탑 흔들림: 세게 시작해 잦아든다
            {
                unknownShakeLeft -= dt;
                float sk = Mathf.Clamp01(unknownShakeLeft / UnknownFinalShakeTime);
                cp += Random.insideUnitSphere * UnknownFinalShake * sk * sk * HbShakeMul;
            }
            cam.transform.position = cp;
            cam.transform.rotation = cr;

            // 안내: 가장 가까운 꺼진 탑(다 켰으면 잔해) 쪽 화살표 + 거리
            Vector3 goal;
            if (!allLit)
            {
                int gi = UnknownNextUnlitInOrder();   // 땅 위 금빛 화살표(UnknownArrow.cs)와 같은 탑: 배열 순서대로 다음 꺼진 탑
                goal = gi >= 0 ? unknownTowers[gi].t.position : UnknownWreckWorld();
            }
            else goal = UnknownWreckWorld();
            float goalD = UnknownFlatDist(p, goal);
            float rel = UnknownRelAngle(goal);
            unknownArrow.localEulerAngles = new Vector3(0f, 0f, -rel);
            unknownArrow.gameObject.SetActive(near == -2);
            string head = allLit ? "앞선 탐사대의 흔적" : "신호탑 " + lit + "/" + towerN;
            string tail = walkedT < 14f
                ? "<size=18><color=#9fb8c8>" + moveKeys + " 이동 · 마우스 시점</color></size>"
                : "<size=18><color=#9fb8c8>" + Mathf.RoundToInt(goalD) + "m</color></size>";
            unknownGuideText.text = "<b>" + head + "</b>\n" + tail;

            // 너무 오래 헤매면 노바가 방향을 알려 준다
            stuck += dt;
            if (stuck >= nextHint && novaCur == null && novaQueue.Count == 0)
            {
                nextHint = stuck + UnknownHintRepeat;
                unknownHintBoost = 10f;
                string side = Mathf.Abs(rel) < 45f ? "앞" : Mathf.Abs(rel) > 135f ? "뒤" : rel > 0f ? "오른쪽" : "왼쪽";
                string what = allLit ? "빛 기둥" : "켤 탑";
                NovaSayNow("길 잃었어요? 다음 " + what + "은 " + side + " 쪽으로 " + Mathf.RoundToInt(goalD) + "m쯤이니 화살표를 따라가요.", 3.4f);
            }

            UpdateUnknownFx();
            UpdateUnknownArrow(allLit);   // 땅 위 금빛 화살표: 다음 신호탑(다 켰으면 하모니 호) 쪽 (UnknownArrow.cs)
            yield return null;
        }
        UpdateUnknownArrow(true, true);   // 기록을 여는 동안은 숨긴다

        // 3) 기록 열기: 조작을 멈추고 잔해 둘레로 카메라가 옮겨 간다
        unknownPromptRoot.SetActive(false);
        unknownGuideRoot.SetActive(false);
        Sfx.Play("ui_move", 0.8f);
        Vector3 wp = UnknownWreckWorld();
        Vector3 side0 = unknownPlayer.position - wp; side0.y = 0f;
        if (side0.sqrMagnitude < 1f) side0 = Vector3.back;
        side0.Normalize();
        Vector3 near0 = wp + Quaternion.Euler(0f, 35f, 0f) * side0 * (unknownWreckR + 9f);
        near0.y = UnknownFloorY(near0.x, near0.z) + 3.4f;
        yield return UnknownGlide(near0, wp + Vector3.up * 1.5f, 2.2f);

        // 4) 옛 기록 → 노바
        // 하모니 호 정사: 못 돌아간 까닭은 연료가 아니라 엔진 고장이다. 고칠 부품이 성계에 없어 귀환을 포기하고 광물 지도를 그렸고,
        // 망가진 엔진의 마지막 분사로 신호가 멀리 닿는 성계 바깥 이 행성에 내려 신호탑으로 지도를 보냈다. 고장·수리 실패·지도·마지막 분사는
        // 기록 조각 1~8(HarmonyLogs.cs)이 이미 했으므로, 여기서는 그 뒤(엔진이 완전히 멈춤, 남은 전력, 지도를 누가 받아 주기를)만 잇는다.
        // 우리는 엔진이 멀쩡해 연료만 모으면 됐다는 대비를 노바가 한 번 짚는다. 화자는 노바가 아니라 기록 장치다
        NovaSayNowAs(HarmonyLogSpeaker, "하모니 호, 마지막 기록. 엔진은 마지막 분사를 끝으로 완전히 멈췄다.", 2.8f);
        NovaEnqueueAs(HarmonyLogSpeaker, "다시는 날 수 없다. 남은 전력은 모두 신호탑에 돌린다.");
        NovaEnqueueAs(HarmonyLogSpeaker, "우리도 집에 돌아가고 싶었다. 그 마음까지 이 신호에 실어 보낸다.");
        NovaEnqueueAs(HarmonyLogSpeaker, "이 신호를 받은 당신은, 꼭 집에 돌아가기를.");
        NovaEnqueue("…그 광물 지도, 우리가 처음 불시착했을 때 받은 그 데이터예요. 우리를 살린 게 이 사람들이었어요.");
        NovaEnqueue("우린 연료만 모으면 됐는데, 이 사람들은 그럴 수조차 없었네요." + NovaNext + "이번엔 우리가 이 사람들 이야기를 지구에 전해 줄 차례예요.");
        NovaEnqueue("자, 진짜 집으로 가요. 같이요.");
        float orbit = 0f;
        Vector3 center = wp + Vector3.up * 1.5f;
        Vector3 off = near0 - center;
        float waited = 0f;
        while ((novaCur != null || novaQueue.Count > 0) && waited < 80f)
        {
            waited += Time.deltaTime;
            orbit += Time.deltaTime * 4f;   // 잔해 둘레를 천천히 돈다
            Vector3 op = center + Quaternion.Euler(0f, orbit, 0f) * off;
            float floor = UnknownFloorY(op.x, op.z) + 0.8f;
            if (op.y < floor) op.y = floor;
            cam.transform.position = op;
            cam.transform.rotation = Quaternion.LookRotation(center - op);
            UpdateUnknownFx();
            yield return null;
        }
        HideNova();

        // 5) 하늘로: 신호 줄기 사이로 카메라가 떠오르며 검게. 엔딩 곡은 그대로 이어진다 (지구 도착 때 Travel.cs가 크기만 낮춘다)
        Vector3 up0 = cam.transform.position;
        Sfx.Play("takeoff", 0.9f);
        var fade = StartCoroutine(Fade(0f, 1f, 2.6f));
        Vector3 skyLook = UnknownGround(UnknownWalkCenter.x, UnknownWalkCenter.y) + Vector3.up * 60f;
        for (float t = 0f; t < 2.8f; t += Time.deltaTime)
        {
            float k = t / 2.8f;
            cam.transform.position = up0 + new Vector3(0f, k * k * 70f, -k * 20f);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(skyLook - cam.transform.position), 2f * Time.deltaTime);
            UpdateUnknownFx();
            yield return null;
        }
        StopCoroutine(fade);
        fadeImage.color = Color.black;
    }

    // 1인칭 카메라 자리: 우주인의 눈 (발 위치 + 눈높이). 본 게임(UpdateCamera)과 같은 방식이다
    void UnknownCamPose(float yaw, float pitch, out Vector3 pos, out Quaternion rot)
    {
        rot = Quaternion.Euler(pitch, yaw, 0f);
        pos = unknownPlayer.position + Vector3.up * UnknownEyeHeight;
    }

    // 걷는 범위 안으로 + 탑·바위·탐사선 밖으로 밀어낸다
    Vector3 UnknownClampWalk(Vector3 p)
    {
        Vector2 c = new Vector2(UnknownOrigin.x + UnknownWalkCenter.x, UnknownOrigin.z + UnknownWalkCenter.y);
        Vector2 rel = new Vector2(p.x, p.z) - c;
        if (rel.magnitude > UnknownWalkRadius) rel = rel.normalized * UnknownWalkRadius;
        p.x = c.x + rel.x;
        p.z = c.y + rel.y;
        foreach (var b in unknownBlockers)
        {
            float dx = p.x - b.x, dz = p.z - b.y;
            float d2 = dx * dx + dz * dz;
            if (d2 >= b.z * b.z) continue;
            float d = Mathf.Sqrt(d2);
            if (d < 0.001f) { dx = 1f; dz = 0f; d = 1f; }
            p.x = b.x + dx / d * b.z;
            p.z = b.y + dz / d * b.z;
        }
        return p;
    }

    static float UnknownFlatDist(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

    Vector3 UnknownWreckWorld() => unknownWreck != null ? unknownWreck.position : UnknownGround(UnknownWreckPos.x, UnknownWreckPos.z);

    // 지금 쓰는 곳 없음 (길 안내는 UnknownArrow.UnknownNextUnlitInOrder: 배열 순서). 나중을 위해 지우지 않고 둔다
    int UnknownNearestUnlit(Vector3 p)
    {
        int best = -1;
        float bestD = float.MaxValue;
        for (int i = 0; i < unknownTowers.Count; i++)
        {
            if (unknownTowers[i].lit) continue;
            float d = UnknownFlatDist(p, unknownTowers[i].t.position);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    // 카메라 정면 기준 목표 방향 (도, 오른쪽이 +)
    float UnknownRelAngle(Vector3 goal)
    {
        Vector3 f = cam.transform.forward; f.y = 0f;
        Vector3 d = goal - cam.transform.position; d.y = 0f;
        if (f.sqrMagnitude < 0.0001f || d.sqrMagnitude < 0.0001f) return 0f;
        return Vector3.SignedAngle(f, d, Vector3.up);
    }

    float unknownShakeLeft;   // 마지막 탑 흔들림 남은 시간
    float unknownFinalStartU = -1f;   // 마지막 탑 소리를 낸 실제 시각 (Time.unscaledTime, -1 = 아직)

    // 마지막 탑 연출의 시계(초, 소리 시작 = 0): 나고 있는 tower_final의 재생 위치를 그대로 쓴다.
    // 소리는 일시정지 중에도 계속 나므로(작아질 뿐) 게임 시간(deltaTime)으로 세면 어긋난다. 소리가 없으면(끝났거나 꺼짐) 실제 시간
    float UnknownFinalClock()
    {
        if (unknownFinalStartU < 0f) return 0f;
        float ct = Sfx.ClipTime("tower_final");
        return ct >= 0f ? ct : Time.unscaledTime - unknownFinalStartU;
    }

    // 마지막 탑 소리의 정점: 번쩍임(옛 UI 포함) + 흔들림 + 엔딩 곡 덕킹 (Sfx.Duck은 장면 음악에도 걸린다)
    IEnumerator UnknownFinalPeakFx()
    {
        float guardU = Time.unscaledTime + UnknownFinalPeak + 2f;   // 시계가 멈춰도(소리 장치 문제) 무한히 기다리지 않게
        while (unknownFinalStartU >= 0f && UnknownFinalClock() < UnknownFinalPeak && Time.unscaledTime < guardU) yield return null;
        if (unknownRoot == null) yield break;   // 무대가 이미 치워졌다
        Sfx.Duck(UnknownFinalDuck, UnknownFinalDuckHold, 0.12f, UnknownFinalDuckRelease);
        unknownShakeLeft = UnknownFinalShakeTime;
        var col = new Color(0.75f, 1f, 0.98f);
        HbUiKit.HbScreenFx.Flash(col, UnknownFinalFlashTime, UnknownFinalFlashPeak);
    }

    IEnumerator RevealUnknownWreckLater(float delay)
    {
        float guardU = Time.unscaledTime + delay + 2f;
        while (unknownFinalStartU >= 0f && UnknownFinalClock() < delay && Time.unscaledTime < guardU) yield return null;
        if (unknownRoot != null) RevealUnknownWreck();   // 무대가 이미 치워졌으면 하지 않는다
    }

    // 탑을 다 켜면: 잔해 위로 빛 기둥이 서고 둘레가 밝아진다
    void RevealUnknownWreck()
    {
        if (unknownWreckLight != null) unknownWreckLight.enabled = true;
        if (unknownWreckBeam != null) unknownWreckBeam.enabled = true;
        Sfx.Play("scan_find", 0.9f);
    }

    // 카메라를 부드럽게 옮긴다
    IEnumerator UnknownGlide(Vector3 to, Vector3 look, float time)
    {
        Vector3 from = cam.transform.position;
        Quaternion r0 = cam.transform.rotation;
        Quaternion r1 = Quaternion.LookRotation(look - to);
        for (float t = 0f; t < time; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / time);
            cam.transform.position = Vector3.Lerp(from, to, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 3f;
            cam.transform.rotation = Quaternion.Slerp(r0, r1, k);
            UpdateUnknownFx();
            yield return null;
        }
        cam.transform.position = to;
        cam.transform.rotation = r1;
    }

    void EnsureUnknownPrompt()
    {
        if (unknownPromptRoot != null) return;
        var bg = MakePanel(uiCanvas.transform, new Vector2(0, 290), new Vector2(620, 78), new Vector2(0.5f, 0));
        bg.color = new Color(0.02f, 0.05f, 0.08f, 0.82f);
        unknownPromptRoot = bg.gameObject;
        unknownPromptRoot.name = "UnknownPrompt";
        unknownPrompt = MakeText(bg.transform, 24, TextAnchor.MiddleCenter);
        var tr = unknownPrompt.rectTransform;
        tr.anchorMin = new Vector2(0f, 0.35f); tr.anchorMax = new Vector2(1f, 1f);
        tr.offsetMin = tr.offsetMax = Vector2.zero;
        var bar = new GameObject("HoldBar", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(bg.transform, false);
        var bi = bar.GetComponent<Image>();
        bi.color = new Color(0.12f, 0.2f, 0.26f, 1f);
        bi.raycastTarget = false;
        var br = bar.GetComponent<RectTransform>();
        br.anchorMin = new Vector2(0.08f, 0.14f); br.anchorMax = new Vector2(0.92f, 0.26f);
        br.offsetMin = br.offsetMax = Vector2.zero;
        var fill = new GameObject("HoldFill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(bar.transform, false);
        var fi = fill.GetComponent<Image>();
        fi.color = new Color(0.45f, 0.95f, 1f);
        fi.raycastTarget = false;
        unknownBarFill = fill.GetComponent<RectTransform>();
        unknownBarFill.anchorMin = Vector2.zero;
        unknownBarFill.anchorMax = new Vector2(0f, 1f);
        unknownBarFill.offsetMin = unknownBarFill.offsetMax = Vector2.zero;
        unknownPromptRoot.SetActive(false);
    }

    // 화면 위 길 안내: 목표 쪽 화살표 + 진행(i/N)·거리. 무대마다 새로 만들고 ClearUnknownStage가 지운다
    void BuildUnknownGuide()
    {
        if (unknownGuideRoot != null) Destroy(unknownGuideRoot);
        var bg = MakePanel(uiCanvas.transform, new Vector2(0, -40), new Vector2(300, 112), new Vector2(0.5f, 1f));
        bg.sprite = null;
        bg.color = new Color(0.02f, 0.05f, 0.08f, 0.6f);
        unknownGuideRoot = bg.gameObject;
        unknownGuideRoot.name = "UnknownGuide";

        // 세모 화살표 그림 (위쪽이 끝)
        const int S = 32;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "UnknownArrow", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float half = 13f * (30f - y) / 26f;   // y=4에서 반폭 13, y=30에서 0
                bool inside = y >= 4 && y <= 30 && Mathf.Abs(x + 0.5f - S / 2f) <= half;
                px[y * S + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
        tex.SetPixels32(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
        unknownOwned.Add(tex);
        unknownOwned.Add(sp);

        var ar = new GameObject("Arrow", typeof(RectTransform), typeof(Image));
        ar.transform.SetParent(bg.transform, false);
        var ai = ar.GetComponent<Image>();
        ai.sprite = sp;
        ai.color = new Color(0.5f, 1f, 0.97f);
        ai.raycastTarget = false;
        unknownArrow = ai.rectTransform;
        unknownArrow.anchorMin = unknownArrow.anchorMax = new Vector2(0.5f, 1f);
        unknownArrow.pivot = new Vector2(0.5f, 0.5f);
        unknownArrow.anchoredPosition = new Vector2(0f, -26f);
        unknownArrow.sizeDelta = new Vector2(34f, 34f);

        unknownGuideText = MakeText(bg.transform, 22, TextAnchor.MiddleCenter);
        unknownGuideText.supportRichText = true;
        var tr = unknownGuideText.rectTransform;
        tr.anchorMin = new Vector2(0f, 0f); tr.anchorMax = new Vector2(1f, 0.58f);
        tr.offsetMin = new Vector2(8f, 4f); tr.offsetMax = new Vector2(-8f, 0f);
    }

    // ---------- 무대 만들기 ----------

    void BuildUnknownScene(GameObject towerTpl, GameObject wreckTpl, GameObject pylonTpl, GameObject debrisTpl)
    {
        ClearUnknownStage();
        unknownRoot = new GameObject("UnknownPlanetStage").transform;
        unknownRoot.position = UnknownOrigin;

        // 하늘·빛·안개: 청록빛 낮은 해 + 보랏빛 하늘 (크리스탈 행성의 절차적 하늘을 쓰고 색을 덧입힌다)
        ApplySky(Balance.Planets[2], false);
        if (sun != null)
        {
            sun.color = new Color(0.72f, 0.95f, 1f);
            sun.intensity = 0.95f;
            sun.transform.rotation = Quaternion.Euler(24f, 150f, 0f);
            SyncSkySun();   // 엔딩 무대에서는 UpdatePlanetFx가 돌지 않으므로 하늘의 해를 여기서 맞춘다 (SkyProcedural.cs)
        }
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.26f, 0.36f, 0.42f);
        RenderSettings.ambientEquatorColor = new Color(0.16f, 0.24f, 0.27f);
        RenderSettings.ambientGroundColor = new Color(0.07f, 0.1f, 0.11f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        // 안개색은 하늘 지평선의 보라(화면에서 잰 값)에 맞춘다: 청록 안개면 먼 땅과 하늘 사이에 곧은 경계선이 보였다 (12-15)
        RenderSettings.fogColor = new Color(0.26f, 0.15f, 0.35f);
        RenderSettings.fogStartDistance = UnknownFogStart;   // 큰 탑이 멀리서도 보이게 넓게 잡는다
        RenderSettings.fogEndDistance = UnknownFogEnd;
        cam.farClipPlane = UnknownFarClip;

        // 지면
        BuildUnknownGround();

        // 오로라처럼 흐르는 청록 하늘 띠 (얼음 행성 오로라 셰이더를 다른 색으로)
        if (EnsureSkyFxShaders() && auroraShader != null && auroraShader.isSupported)
        {
            if (auroraMesh == null) auroraMesh = BuildAuroraMesh();
            var keepRoot = planetFxRoot;
            var sky = new GameObject("UnknownSky").transform;
            sky.SetParent(unknownRoot, false);
            planetFxRoot = sky;
            AddAuroraCurtain(10f, 1f, new Color(0.2f, 1f, 0.9f), new Color(0.55f, 0.35f, 1f), 0.8f, 2.2f);
            AddAuroraCurtain(-95f, 1.1f, new Color(0.3f, 0.85f, 1f), new Color(0.2f, 1f, 0.7f), 0.55f, 7.4f);
            planetFxRoot = keepRoot;
        }

        // 착륙한 우리 탐사선 (지나갈 수 없다)
        var shipTpl = TierTemplate(probeTemplates, state.ProbeTier);
        if (shipTpl != null)
        {
            var s = PlaceUnknownProp(shipTpl, 0f, 0f, 5f, 200f);
            if (s != null)
            {
                s.name = "OurShip";
                AddUnknownBlocker(s, 0.8f, 1.5f, 6f);
            }
        }

        // 우주인: 게임에는 사람 모델이 없어 기본 도형으로 만든다
        unknownPlayer = MakeUnknownPlayer(UnknownGround(UnknownSpawnPos.x, UnknownSpawnPos.z));

        // 신호탑 (꺼진 상태: 희미한 안내 줄기만 보이고, 켜면 빛과 굵은 신호 줄기가 선다)
        for (int i = 0; i < UnknownTowerPos.Length; i++)
        {
            var p = UnknownTowerPos[i];
            Transform t = towerTpl != null ? PlaceUnknownProp(towerTpl, p.x, p.z, UnknownTowerSize, 30f * i) : MakeFallbackTower(p.x, p.z);
            var b = RendererBounds(t.gameObject);
            Vector3 g = UnknownGround(p.x, p.z);
            var info = new UnknownTowerInfo { t = t };
            info.top = new Vector3(g.x, Mathf.Max(b.max.y, g.y + 8f) - 1f, g.z);
            info.radius = Mathf.Clamp(Mathf.Min(b.extents.x, b.extents.z) * 0.6f, 2f, 9f);
            unknownBlockers.Add(new Vector3(g.x, g.z, info.radius));
            var lgo = new GameObject("TowerLight");
            lgo.transform.SetParent(t, true);
            lgo.transform.position = info.top;
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.4f, 1f, 0.95f);
            l.range = 70f;
            l.intensity = 2.6f;
            l.shadows = LightShadows.None;
            l.enabled = false;
            info.light = l;
            info.beam = MakeSignalBeam(info.top, 700f);
            if (info.beam != null) info.beam.enabled = true;   // 꺼진 탑도 희미한 줄기로 위치를 알린다
            unknownTowers.Add(info);
        }

        // 앞선 탐사대의 배 '하모니 호' (harmony_ship.glb, 없으면 예전 잔해 prop_probe_wreck.glb: 휜 태양 날개·금 간 조종석·꺾인 착륙 다리. 탑을 다 켜면 빛 기둥이 선다).
        // 다리가 보이도록 조금만 묻는다
        unknownWreck = wreckTpl != null ? PlaceUnknownProp(wreckTpl, UnknownWreckPos.x, UnknownWreckPos.z, 10f, 35f, 0.25f) : null;
        if (unknownWreck != null) unknownWreckR = AddUnknownBlocker(unknownWreck, 0.7f, 2f, 6f);
        else
        {
            unknownWreckR = 2.5f;
            var wg = UnknownGround(UnknownWreckPos.x, UnknownWreckPos.z);
            unknownBlockers.Add(new Vector3(wg.x, wg.z, unknownWreckR));
        }
        if (debrisTpl != null)
        {
            var d1 = PlaceUnknownProp(debrisTpl, UnknownWreckPos.x - 9f, UnknownWreckPos.z - 5f, 5.5f, 120f, 0.3f);
            var d2 = PlaceUnknownProp(debrisTpl, UnknownWreckPos.x + 8f, UnknownWreckPos.z + 6f, 4.5f, 250f, 0.3f);
            var d3 = PlaceUnknownProp(debrisTpl, -110f, 290f, 4f, 60f, 0.3f);
            AddUnknownBlocker(d1, 0.6f, 1f, 3f);
            AddUnknownBlocker(d2, 0.6f, 1f, 3f);
            AddUnknownBlocker(d3, 0.6f, 1f, 3f);
        }
        Vector3 wTop = UnknownGround(UnknownWreckPos.x, UnknownWreckPos.z);
        var wl = new GameObject("WreckBeacon");
        wl.transform.SetParent(unknownRoot, true);
        wl.transform.position = wTop + Vector3.up * 3f;
        unknownWreckLight = wl.AddComponent<Light>();
        unknownWreckLight.type = LightType.Point;
        unknownWreckLight.color = new Color(0.4f, 1f, 0.9f);
        unknownWreckLight.range = 26f;
        unknownWreckLight.intensity = 2f;
        unknownWreckLight.shadows = LightShadows.None;
        unknownWreckLight.enabled = false;
        unknownWreckBeam = MakeSignalBeam(wTop + Vector3.up * 1f, 700f);
        if (unknownWreckBeam != null)
        {
            unknownWreckBeam.startColor = new Color(1f, 0.92f, 0.65f, 0.9f);
            unknownWreckBeam.endColor = new Color(1f, 0.92f, 0.65f, 0f);
            unknownWreckBeam.startWidth = 4f;
            unknownWreckBeam.endWidth = 1.2f;
            unknownWreckBeam.enabled = false;
        }

        // 수정 탑: 무대 둘레에 흩어 놓는다 (신호탑·잔해·착륙 지점은 비운다). 일부는 바닥을 물들이는 빛
        var rng = new System.Random(5150);
        int lights = 0;
        for (int i = 0; i < 48; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = 24f + (float)rng.NextDouble() * 320f;
            float x = UnknownWalkCenter.x + Mathf.Sin(a) * r, z = UnknownWalkCenter.y + Mathf.Cos(a) * r;
            bool nearKey = false;
            foreach (var tp in UnknownTowerPos) if ((new Vector2(x - tp.x, z - tp.z)).sqrMagnitude < 28f * 28f) nearKey = true;
            if ((new Vector2(x - UnknownWreckPos.x, z - UnknownWreckPos.z)).sqrMagnitude < 26f * 26f) nearKey = true;
            if ((new Vector2(x, z - 7f)).sqrMagnitude < 24f * 24f) nearKey = true;   // 착륙 지점과 처음 서는 곳
            if (nearKey) continue;
            float size = 6f + (float)rng.NextDouble() * 12f;
            Transform t = pylonTpl != null ? PlaceUnknownProp(pylonTpl, x, z, size, (float)rng.NextDouble() * 360f, 0.4f) : MakeFallbackCrystal(x, z, size, rng);
            if (t == null) continue;
            GlowUnknownProp(t, new Color(0.25f, 0.85f, 0.8f) * 0.6f);
            var cg = UnknownGround(x, z);
            unknownBlockers.Add(new Vector3(cg.x, cg.z, Mathf.Clamp(size * 0.2f, 1f, 3.5f)));
            if (lights < 7 && r < 200f)
            {
                var lgo = new GameObject("PylonLight");
                lgo.transform.SetParent(t, true);
                lgo.transform.position = cg + Vector3.up * (size * 0.5f);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.35f, 1f, 0.9f);
                l.range = size * 2.2f;
                l.intensity = 1.4f;
                l.shadows = LightShadows.None;
                lights++;
            }
        }

        // 걷는 길 둘레의 작은 수정 무리·잔해 조각: 큰 탑 사이 바닥이 밋밋한 청록 한 장으로 보였다 (7차 아트 점검).
        //   무릎~허리 높이라 길을 막지 않게 큰 것만 막는 원을 더한다. 신호탑·잔해·착륙 지점 곁은 비운다
        var rngS = new System.Random(7313);
        for (int i = 0; i < 90; i++)
        {
            float a = (float)rngS.NextDouble() * Mathf.PI * 2f;
            float r = 8f + (float)rngS.NextDouble() * 150f;
            float x = UnknownWalkCenter.x + Mathf.Sin(a) * r, z = UnknownWalkCenter.y + Mathf.Cos(a) * r;
            bool nearKey = false;
            foreach (var tp in UnknownTowerPos) if ((new Vector2(x - tp.x, z - tp.z)).sqrMagnitude < 9f * 9f) nearKey = true;
            if ((new Vector2(x - UnknownWreckPos.x, z - UnknownWreckPos.z)).sqrMagnitude < 14f * 14f) nearKey = true;
            if ((new Vector2(x - UnknownSpawnPos.x, z - UnknownSpawnPos.z)).sqrMagnitude < 7f * 7f) nearKey = true;
            if ((new Vector2(x, z - 7f)).sqrMagnitude < 12f * 12f) nearKey = true;
            if (nearKey) continue;
            bool debris = debrisTpl != null && rngS.NextDouble() < 0.18;
            float size = debris ? 0.8f + (float)rngS.NextDouble() * 1.2f : 0.6f + (float)rngS.NextDouble() * 1.8f;
            GameObject tpl = debris ? debrisTpl : pylonTpl;
            Transform t = tpl != null ? PlaceUnknownProp(tpl, x, z, size, (float)rngS.NextDouble() * 360f, 0.25f) : MakeFallbackCrystal(x, z, size, rngS);
            if (t == null) continue;
            if (!debris) GlowUnknownProp(t, new Color(0.25f, 0.85f, 0.8f) * 0.45f);
            if (size > 1.4f) { var cg = UnknownGround(x, z); unknownBlockers.Add(new Vector3(cg.x, cg.z, size * 0.3f)); }
        }

        // 떠다니는 빛 알갱이
        MakeUnknownMotes();
    }

    // 모델의 바닥 크기로 막는 원을 더한다. 반지름을 돌려준다
    float AddUnknownBlocker(Transform t, float mul, float min, float max)
    {
        if (t == null) return min;
        var b = RendererBounds(t.gameObject);
        float r = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z) * mul, min, max);
        unknownBlockers.Add(new Vector3(b.center.x, b.center.z, r));
        return r;
    }

    // 모델을 지면에 세운다 (바닥을 지면에 맞추고 조금 묻는다)
    Transform PlaceUnknownProp(GameObject tpl, float x, float z, float size, float yaw, float sink = 0.15f)
    {
        var go = Instantiate(tpl, unknownRoot);
        go.SetActive(true);
        go.transform.localScale = tpl.transform.localScale * (size / Mathf.Max(0.01f, TemplateSize(tpl)));
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.position = UnknownGround(x, z);
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length > 0)
        {
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            go.transform.position += Vector3.up * (UnknownGround(x, z).y - b.min.y - sink);
        }
        return go.transform;
    }

    // 템플릿은 LoadGlbTemplate가 가장 긴 변을 정해진 크기로 맞춰 두었다: 지금 크기를 다시 잰다
    static float TemplateSize(GameObject tpl)
    {
        bool was = tpl.activeSelf;
        var rs = tpl.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return 1f;
        tpl.SetActive(true);
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        tpl.SetActive(was);
        return Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
    }

    // 표면 그림을 그대로 빛으로도 써서 결정 무늬대로 은은하게 빛나게 한다 (재질은 무대 전용 복제본)
    void GlowUnknownProp(Transform t, Color c)
    {
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            var mats = r.materials;
            foreach (var m in mats)
            {
                unknownOwned.Add(m);
                if (m.HasProperty("_EmissionColor"))
                {
                    m.EnableKeyword("_EMISSION");
                    if (m.HasProperty("_EmissionMap") && m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null)
                        m.SetTexture("_EmissionMap", m.GetTexture("_MainTex"));
                    m.SetColor("_EmissionColor", c);
                }
                else if (m.HasProperty("emissiveFactor"))
                {
                    if (m.HasProperty("emissiveTexture") && m.HasProperty("baseColorTexture") && m.GetTexture("baseColorTexture") != null)
                        m.SetTexture("emissiveTexture", m.GetTexture("baseColorTexture"));
                    m.SetColor("emissiveFactor", c);
                }
            }
        }
    }

    void BuildUnknownGround()
    {
        const int N = UnknownGroundN;
        const float Size = UnknownGroundSize;
        float Center = UnknownWalkCenter.y;
        var v = new Vector3[(N + 1) * (N + 1)];
        var uv = new Vector2[v.Length];
        var tri = new int[N * N * 6];
        for (int j = 0, k = 0; j <= N; j++)
            for (int i = 0; i <= N; i++, k++)
            {
                float x = -Size / 2f + Size * i / N, z = Center - Size / 2f + Size * j / N;
                v[k] = new Vector3(x, UnknownHeight(x, z), z);
                uv[k] = new Vector2(x / 14f, z / 14f);
            }
        for (int j = 0, t = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int a = j * (N + 1) + i;
                tri[t++] = a; tri[t++] = a + N + 1; tri[t++] = a + 1;
                tri[t++] = a + 1; tri[t++] = a + N + 1; tri[t++] = a + N + 2;
            }
        var mesh = new Mesh { name = "UnknownGround", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = v; mesh.uv = uv; mesh.triangles = tri;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        unknownOwned.Add(mesh);

        var go = new GameObject("UnknownGround");
        go.transform.SetParent(unknownRoot, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var mat = new Material(Shader.Find("Standard")) { name = "UnknownGround" };
        var sp = LoadSpriteCached("Art/surface_unknown_v1.png");
        if (sp != null)
        {
            sp.texture.wrapMode = TextureWrapMode.Repeat;
            sp.texture.anisoLevel = 8;
            mat.mainTexture = sp.texture;
            mat.color = new Color(0.8f, 0.88f, 0.92f);   // 예전 (0.92, 0.98, 1): 밝은 청록 한 장이 눈부셔 결이 안 보였다
        }
        else mat.color = new Color(0.42f, 0.55f, 0.56f);
        mat.SetFloat("_Glossiness", 0.12f);
        mat.SetFloat("_Metallic", 0f);
        // 갈라진 틈의 청록 광맥이 어둠 속에서도 살짝 보이게
        if (sp != null)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", sp.texture);
            mat.SetColor("_EmissionColor", new Color(0.02f, 0.07f, 0.07f));
        }
        mr.sharedMaterial = mat;
        unknownOwned.Add(mat);
    }

    // 신호 줄기: 탑 꼭대기에서 하늘로 오르는 빛. 색·굵기는 UpdateUnknownFx가 켜짐 상태에 맞춰 바꾼다
    LineRenderer MakeSignalBeam(Vector3 top, float height)
    {
        var mat = SkyFxMat(true);
        if (mat == null) return null;
        var go = new GameObject("SignalBeam");
        go.transform.SetParent(unknownRoot, true);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.positionCount = 2;
        lr.SetPosition(0, top);
        lr.SetPosition(1, top + Vector3.up * height);
        lr.startWidth = 2.4f; lr.endWidth = 0.6f;
        lr.startColor = new Color(0.45f, 1f, 0.95f, 0.85f);
        lr.endColor = new Color(0.45f, 1f, 0.95f, 0f);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.textureMode = LineTextureMode.Stretch;
        lr.enabled = false;
        return lr;
    }

    // 모델 파일이 없을 때: 기둥 + 꼭대기 원판 (신호탑 크기에 맞춰 키운다)
    Transform MakeFallbackTower(float x, float z)
    {
        var root = new GameObject("FallbackTower").transform;
        root.SetParent(unknownRoot, true);
        root.position = UnknownGround(x, z);
        var col = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(col.GetComponent<Collider>());
        col.transform.SetParent(root, false);
        col.transform.localScale = new Vector3(0.8f, 4.5f, 0.8f);
        col.transform.localPosition = Vector3.up * 4.5f;
        var dish = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(dish.GetComponent<Collider>());
        dish.transform.SetParent(root, false);
        dish.transform.localScale = new Vector3(3f, 0.6f, 3f);
        dish.transform.localPosition = Vector3.up * 9f;
        root.localScale = Vector3.one * (UnknownTowerSize / 11f);
        return root;
    }

    Transform MakeFallbackCrystal(float x, float z, float size, System.Random rng)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(unknownRoot, true);
        go.transform.localScale = new Vector3(size * 0.25f, size, size * 0.25f);
        go.transform.rotation = Quaternion.Euler((float)rng.NextDouble() * 14f - 7f, (float)rng.NextDouble() * 360f, 45f * 0f);
        go.transform.position = UnknownGround(x, z) + Vector3.up * size * 0.45f;
        var m = go.GetComponent<Renderer>().material;
        m.color = new Color(0.35f, 0.9f, 0.85f);
        unknownOwned.Add(m);
        return go.transform;
    }

    // 우주인: 흰 우주복 + 청록 바이저 + 등짐 (발이 피벗, 키 약 2m)
    Transform MakeUnknownPlayer(Vector3 at)
    {
        var root = new GameObject("UnknownPlayer").transform;
        root.SetParent(unknownRoot, true);
        root.position = at;
        root.rotation = Quaternion.identity;
        var body = new GameObject("Body").transform;
        body.SetParent(root, false);
        unknownPlayerBody = body;
        var suit = UnknownMat(new Color(0.88f, 0.9f, 0.93f), Color.black);
        var dark = UnknownMat(new Color(0.24f, 0.27f, 0.31f), Color.black);
        var visor = UnknownMat(new Color(0.08f, 0.2f, 0.25f), new Color(0.2f, 0.9f, 1f) * 0.9f);
        UnknownPart(PrimitiveType.Capsule, body, new Vector3(0f, 1.0f, 0f), new Vector3(0.62f, 0.45f, 0.5f), suit);
        UnknownPart(PrimitiveType.Capsule, body, new Vector3(-0.15f, 0.32f, 0f), new Vector3(0.22f, 0.32f, 0.22f), suit);
        UnknownPart(PrimitiveType.Capsule, body, new Vector3(0.15f, 0.32f, 0f), new Vector3(0.22f, 0.32f, 0.22f), suit);
        UnknownPart(PrimitiveType.Capsule, body, new Vector3(-0.4f, 1.08f, 0f), new Vector3(0.18f, 0.32f, 0.18f), suit);
        UnknownPart(PrimitiveType.Capsule, body, new Vector3(0.4f, 1.08f, 0f), new Vector3(0.18f, 0.32f, 0.18f), suit);
        UnknownPart(PrimitiveType.Sphere, body, new Vector3(0f, 1.68f, 0f), new Vector3(0.56f, 0.56f, 0.56f), suit);
        UnknownPart(PrimitiveType.Sphere, body, new Vector3(0f, 1.69f, 0.16f), new Vector3(0.4f, 0.28f, 0.3f), visor);
        UnknownPart(PrimitiveType.Cube, body, new Vector3(0f, 1.08f, -0.3f), new Vector3(0.5f, 0.6f, 0.25f), dark);
        UnknownPart(PrimitiveType.Sphere, body, new Vector3(0f, 1.25f, 0.25f), new Vector3(0.09f, 0.09f, 0.09f), visor);
        // 어두운 곳에서도 보이게 작은 가슴 등
        var lgo = new GameObject("SuitLight");
        lgo.transform.SetParent(body, false);
        lgo.transform.localPosition = new Vector3(0f, 1.3f, 0.6f);
        var l = lgo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(0.6f, 1f, 1f);
        l.range = 7f;
        l.intensity = 0.8f;
        l.shadows = LightShadows.None;
        // 1인칭이라 몸은 그리지 않는다 (가슴 등만 앞을 비춘다). 기록을 여는 장면에서 카메라가 잔해 둘레를 돌 때도 보이지 않는다
        foreach (var r in body.GetComponentsInChildren<Renderer>()) r.enabled = false;
        return root;
    }

    Material UnknownMat(Color c, Color emission)
    {
        var m = new Material(Shader.Find("Standard")) { name = "UnknownSuit", color = c };
        m.SetFloat("_Glossiness", 0.45f);
        if (emission.maxColorComponent > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
        }
        unknownOwned.Add(m);
        return m;
    }

    void UnknownPart(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    ParticleSystem unknownMotes;

    void MakeUnknownMotes()
    {
        var mat = SkyFxMat(true);
        if (mat == null) return;
        var go = new GameObject("UnknownMotes");
        go.transform.SetParent(unknownRoot, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 9f;
        main.startSpeed = 0.3f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.4f, 1f, 0.95f, 0.7f), new Color(0.7f, 0.6f, 1f, 0.5f));
        main.maxParticles = 500;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.01f;
        var em = ps.emission;
        em.rateOverTime = 45f;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(70f, 14f, 70f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        ps.Play();
        unknownMotes = ps;
    }

    // 빛 알갱이가 카메라를 따라오고, 신호 줄기가 숨 쉰다 (꺼진 탑은 희미하게, 켜진 탑은 굵고 밝게)
    void UpdateUnknownFx()
    {
        float dt = Time.deltaTime;
        if (unknownMotes != null)
        {
            var p = cam.transform.position;
            unknownMotes.transform.position = new Vector3(p.x, p.y - 2f, p.z + 10f);
        }
        if (unknownHintBoost > 0f) unknownHintBoost -= dt;
        float breathe = 0.5f + 0.5f * Mathf.Sin(Time.time * 2f);
        foreach (var tw in unknownTowers)
        {
            if (tw.beam == null) continue;
            if (tw.lit)
            {
                if (tw.final && unknownFinalStartU >= 0f) tw.litT = UnknownFinalClock() - UnknownFinalPeak;   // 소리 시계를 따른다 (정점 = 0)
                else tw.litT += dt;
                float popT = tw.final ? UnknownFinalPopTime : 0.9f;
                float pop;
                if (tw.litT < 0f)
                {
                    float r = Mathf.Clamp01(1f + tw.litT / UnknownFinalPeak);   // 마지막 탑: 소리 정점까지 차오른다 (정점에서 한 번에 터진다)
                    pop = r * r * UnknownFinalChargeTop;
                }
                else
                {
                    pop = Mathf.Clamp01(1f - tw.litT / popT);   // 켜진 순간(마지막 탑은 소리 정점) 크게 번졌다가 가라앉는다 (마지막 탑은 더 크고 길게)
                    pop *= pop * (3f - 2f * pop);
                }
                tw.beam.startWidth = 4.5f + breathe * 0.8f + pop * (tw.final ? UnknownFinalPopWidth : 6f);
                tw.beam.endWidth = 1.4f;
                tw.beam.startColor = new Color(0.45f, 1f, 0.95f, 0.85f);
                tw.beam.endColor = new Color(0.45f, 1f, 0.95f, 0f);
                if (tw.light != null) tw.light.intensity = 2.6f + pop * 3.5f;
            }
            else
            {
                float a = unknownHintBoost > 0f ? 0.5f : 0.16f + breathe * 0.06f;
                tw.beam.startWidth = 1.6f;
                tw.beam.endWidth = 0.5f;
                tw.beam.startColor = new Color(0.55f, 0.75f, 1f, a);
                tw.beam.endColor = new Color(0.55f, 0.75f, 1f, 0f);
            }
        }
        if (unknownWreckBeam != null && unknownWreckBeam.enabled)
            unknownWreckBeam.startWidth = 4f + breathe * 0.8f;
    }

    // ---------- 크레딧 ----------

    static readonly string[] CreditLines =
    {
        "<size=64><b>HOMEBOUND</b></size>",
        "<size=26><color=#7ff3ff>집으로 가는 길</color></size>",
        "", "", "",
        "<size=22><color=#8aa4b8>탐사선 AI</color></size>",
        "NOVA",
        "", "",
        "<size=22><color=#8aa4b8>먼저 길을 낸 사람들</color></size>",
        "하모니 호 탐사대",
        "", "",
        "<size=22><color=#8aa4b8>그리고</color></size>",
        "이 성계의 모든 광물과 기지",
        "끝까지 함께한 당신",
        "", "", "",
        "<size=24><color=#ffd76a>지구는 오늘도 불이 켜져 있습니다.</color></size>",
    };

    // 크레딧 배경 한 장: 지나온 행성의 하늘 → 마지막은 지구로 가는 탐사선
    class CreditSlide
    {
        public RectTransform rt; public Image img; public float aspect; public string caption;
        public RawImage planetImg, planetHalo; public CreditOrbs.Orb orb;   // 하늘 위에 떠서 천천히 흐르며 자전하는 3D 행성 (없으면 null)
    }

    // 하늘 그림 위에 얹는 행성: 예전 그림(ui_planet_*.png)은 어두운 네모 배경이 보여 3D 모델로 바꿨다 (CreditOrbs.cs).
    // 암석·얼음·크리스탈·용암은 게임이 이미 읽어 둔 planetTemplates, 마지막 지구는 엔딩에 들어설 때 미리 읽은 모델
    const float CreditPlanetSize = 0.46f;     // 행성 그림 지름 (화면 높이 대비. 행성 자체는 그 중 CreditOrbs.FillRatio)
    const float CreditPlanetDrift = 0.07f;    // 한 장이 머무는 동안 옆으로 흐르는 거리 (화면 폭 대비)

    void AddCreditPlanet(CreditSlide slide, Transform parent, CreditOrbs owner, GameObject tpl, int colorIndex)
    {
        if (tpl == null || owner == null) return;   // 모델이 없으면 행성 없이 하늘만 (네모 그림으로 되돌아가지 않는다)
        var orb = owner.Add(tpl);
        if (orb == null) return;
        var img = MakeOrbImage(parent, "CreditsPlanet", out var halo, colorIndex);
        img.texture = orb.rt;
        slide.orb = orb;
        slide.planetImg = img;
        slide.planetHalo = halo;
    }

    // 마지막 장(지구로 가는 탐사선) 배경: loading_bg.png는 오른쪽 위에 2D 지구가 그려져 있어, 그 위에 3D 지구를 띄우면 지구가 둘로 보였다
    // (12-15 사용자 지적). 그림의 왼쪽 이 비율만 잘라 써서 2D 지구를 빼고, 탐사선은 오른쪽의 3D 지구를 향해 날아가게 둔다
    public static float CreditEarthBgCrop = 0.68f;   // 왼쪽에서 쓰는 폭 비율 (2D 지구는 0.72부터)
    readonly List<Sprite> creditCropSprites = new List<Sprite>();

    void AddCreditSlide(List<CreditSlide> list, Transform parent, string file, string caption, float cropW = 1f)
    {
        var sp = string.IsNullOrEmpty(file) ? null : LoadSpriteCached(file);
        if (sp == null) return;   // 그림이 없으면 그 장은 건너뛴다
        if (cropW < 0.999f)
        {
            var tex = sp.texture;
            sp = Sprite.Create(tex, new Rect(0f, 0f, Mathf.Floor(tex.width * Mathf.Clamp(cropW, 0.2f, 1f)), tex.height), new Vector2(0.5f, 0.5f), 100f);
            creditCropSprites.Add(sp);
        }
        var go = new GameObject("CreditsSlide", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = sp;
        img.raycastTarget = false;
        img.color = new Color(1f, 1f, 1f, 0f);
        var srt = img.rectTransform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0.5f);
        list.Add(new CreditSlide { rt = srt, img = img, aspect = sp.rect.width / Mathf.Max(1f, sp.rect.height), caption = caption });
    }

    // 글이 천천히 올라가고, 뒤로 지나온 행성의 하늘과 행성 사진이 차례로 겹쳐 흐른다 (약 24초, 아무 키나 1초 누르고 있으면 넘어간다)
    IEnumerator CreditsRoll()
    {
        var canvasGo = new GameObject("CreditsCanvas", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        var bg = new GameObject("CreditsBg", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(canvasGo.transform, false);
        var bgi = bg.GetComponent<Image>();
        bgi.color = Color.black;
        bgi.raycastTarget = false;
        Stretch(bgi.rectTransform);

        // 배경: 암석 → 얼음 → 크리스탈 → 용암 행성의 하늘, 마지막은 지구로 가는 탐사선. 천천히 확대·이동하며 다음 장이 위로 겹쳐 온다
        // 3D 행성은 이 캔버스와 함께 정리된다 (크레딧이 끝나거나 끊겨 캔버스가 사라지면 행성·카메라·RenderTexture도 지운다)
        var orbOwner = canvasGo.AddComponent<CreditOrbs>();
        PreloadCreditEarth();   // 엔딩에서는 이미 읽어 두었다. 검수 캡처처럼 바로 크레딧으로 온 경우만 여기서 기다린다
        for (float w = 0f; creditEarthTask != null && !creditEarthTask.IsCompleted && w < 8f; w += Time.unscaledDeltaTime) yield return null;
        var slides = new List<CreditSlide>();
        for (int i = 0; i < Balance.Planets.Length; i++)
        {
            int before = slides.Count;
            AddCreditSlide(slides, canvasGo.transform, Balance.Planets[i].sky, Balance.Planets[i].name);
            if (slides.Count > before && i < planetTemplates.Length) AddCreditPlanet(slides[slides.Count - 1], canvasGo.transform, orbOwner, planetTemplates[i], i);
        }
        {
            int before = slides.Count;
            AddCreditSlide(slides, canvasGo.transform, "Art/UI/loading_bg.png", "그리고, 지구", CreditEarthBgCrop);   // 그림 속 2D 지구는 잘라 낸다
            if (slides.Count > before) AddCreditPlanet(slides[slides.Count - 1], canvasGo.transform, orbOwner, CreditEarthReady(), 4);
        }
        var dim = new GameObject("CreditsDim", typeof(RectTransform), typeof(Image));   // 글이 잘 읽히게 어둡게 덮는다
        dim.transform.SetParent(canvasGo.transform, false);
        var dimImg = dim.GetComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.5f);
        dimImg.raycastTarget = false;
        Stretch(dimImg.rectTransform);
        var cap = MakeText(canvasGo.transform, 24, TextAnchor.LowerLeft);   // 왼쪽 아래: 지금 배경의 행성 이름
        cap.supportRichText = true;
        var capRt = cap.rectTransform;
        capRt.anchorMin = capRt.anchorMax = capRt.pivot = new Vector2(0f, 0f);
        capRt.anchoredPosition = new Vector2(64f, 52f);
        capRt.sizeDelta = new Vector2(700f, 40f);
        AddReadable(cap);

        var t = MakeText(canvasGo.transform, 32, TextAnchor.UpperCenter);
        UseHeadFont(t);
        t.supportRichText = true;
        t.color = new Color(0.92f, 0.96f, 1f);
        t.text = string.Join("\n", CreditLines);
        t.lineSpacing = 1.25f;
        AddReadable(t);   // 밝은 하늘 그림 위에서도 읽히게

        // 건너뛰기 안내: 아무 키나 길게(CreditsSkipHold초) 누르면 넘어간다. 누르는 동안 밑줄이 찬다 (한 번 눌러서 실수로 넘기지 않게)
        var skipText = MakeText(canvasGo.transform, 18, TextAnchor.LowerRight);
        skipText.text = "아무 키나 길게 눌러 건너뛰기";
        skipText.color = new Color(0.75f, 0.82f, 0.9f, 0f);
        var skRt = skipText.rectTransform;
        skRt.anchorMin = skRt.anchorMax = skRt.pivot = new Vector2(1f, 0f);
        skRt.anchoredPosition = new Vector2(-48f, 52f);
        skRt.sizeDelta = new Vector2(420f, 30f);
        AddReadable(skipText);
        var skipBar = new GameObject("CreditsSkipBar", typeof(RectTransform), typeof(Image));
        skipBar.transform.SetParent(canvasGo.transform, false);
        var skipImg = skipBar.GetComponent<Image>();
        skipImg.raycastTarget = false;
        skipImg.color = new Color(0.5f, 0.95f, 1f, 0.9f);
        var sbRt = skipImg.rectTransform;
        sbRt.anchorMin = sbRt.anchorMax = new Vector2(1f, 0f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.anchoredPosition = new Vector2(-48f, 46f);
        sbRt.sizeDelta = new Vector2(0f, 3f);
        float skipHeld = 0f, skipShow = 5f;   // 처음 몇 초는 안내를 보여 준다

        // 엔딩 곡: 미지의 행성 착륙 때 시작해 이어져 왔다. 크레딧과 함께 제 크기로 (안 틀어져 있으면 여기서 시작한다)
        Sfx.PlayScore("ending", 1f, CreditsMusicUp, false);
        var rt = t.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(1400, 1500);
        GameLog.Write("크레딧 시작 (배경 " + slides.Count + "장)");
        // 길이: 엔딩 곡의 숨 자리에 맞춘다 (CreditsFitToBreath). 건너뛰면 TitleMusic.cs의 규칙(다음 숨 자리 또는 짧은 페이드)이 맡는다
        float songT = Sfx.ScoreTime("ending");
        float Dur = CreditsFitToBreath(songT, out float fitBreath);
        GameLog.Write("크레딧 " + Dur.ToString("0.0") + "초 (엔딩 곡 " + (songT >= 0f ? songT.ToString("0.0") + "초" : "없음")
            + (fitBreath >= 0f ? " → 숨 자리 " + fitBreath.ToString("0.#") + "초)" : ", 숨 자리 못 맞춤)"));
        const float Travel = 1080f + 1100f, Cross = 1.4f;
        float seg = slides.Count > 0 ? (Dur - 1.5f) / slides.Count : Dur;   // 한 장이 머무는 시간 (마지막 1.5초는 다 함께 어두워진다)
        var canvasRt = (RectTransform)canvasGo.transform;
        for (float k = 0f; k < Dur; k += Time.unscaledDeltaTime)
        {
            rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(0f, Travel, k / Dur));
            float end = Mathf.Clamp01((Dur - k) / 1.5f);
            float a = Mathf.Clamp01(k / 1.2f) * end;
            t.color = new Color(0.92f, 0.96f, 1f, a);

            Vector2 cs = canvasRt.rect.size;
            if (cs.x < 1f || cs.y < 1f) cs = new Vector2(1920f, 1080f);
            string capText = null;
            float capA = 0f;
            for (int i = 0; i < slides.Count; i++)
            {
                var s = slides[i];
                float since = k - i * seg;
                float sa = since <= 0f ? 0f : Mathf.Clamp01(since / (i == 0 ? 2f : Cross));   // 첫 장은 검은 화면에서, 다음 장은 앞 장 위로 겹쳐 온다
                s.img.color = new Color(1f, 1f, 1f, sa * end);
                if (sa <= 0f) continue;
                // 화면을 덮는 크기에서 천천히 확대되며 옆으로 흐른다 (넓은 하늘 그림은 남는 폭만큼 옆으로)
                float life = Mathf.Clamp01(since / (seg + Cross));
                float zoom = 1.04f + 0.06f * life;
                Vector2 size = cs.x / cs.y > s.aspect ? new Vector2(cs.x, cs.x / s.aspect) : new Vector2(cs.y * s.aspect, cs.y);
                size *= zoom;
                float slack = Mathf.Max(0f, (size.x - cs.x) * 0.5f);
                s.rt.sizeDelta = size;
                s.rt.anchoredPosition = new Vector2(Mathf.Lerp(slack * 0.5f, -slack * 0.5f, life), 0f);
                float next = i + 1 < slides.Count ? Mathf.Clamp01((k - (i + 1) * seg) / Cross) : 0f;
                if (sa * (1f - next) > capA) { capA = sa * (1f - next); capText = s.caption; }
                // 3D 행성: 하늘 위에 떠서 천천히 옆으로 흐르며 자전한다. 짝수 장은 오른쪽, 홀수 장은 왼쪽 (가운데 크레딧 글과 겹치지 않게)
                if (s.planetImg != null)
                {
                    float side = i % 2 == 0 ? 1f : -1f;
                    float d = cs.y * CreditPlanetSize * (0.94f + 0.08f * life);
                    float x = side * cs.x * (0.31f - CreditPlanetDrift * life);
                    float y = cs.y * (0.04f + 0.03f * life);
                    float pa = sa * (1f - next) * end;
                    PlaceOrbImage(s.planetImg, s.planetHalo, new Vector2(x, y), d, pa);
                    if (pa > 0.002f) CreditOrbs.Render(s.orb, Time.unscaledDeltaTime);   // 보일 때만 그린다
                }
            }
            cap.text = capText ?? "";
            cap.color = new Color(0.62f, 0.91f, 1f, capA * 0.85f * end);   // 색 태그를 쓰면 투명도가 먹지 않아 글자색으로 준다

            // 길게 눌러 건너뛰기 (시작 직후에 눌려 있던 키는 1.5초 동안 무시한다)
            bool holding = k > 1.5f && Input.anyKey;
            if (holding && Input.anyKeyDown) skipShow = 3f;
            skipHeld = holding ? skipHeld + Time.unscaledDeltaTime : Mathf.Max(0f, skipHeld - Time.unscaledDeltaTime * 2f);
            skipShow = Mathf.Max(0f, skipShow - Time.unscaledDeltaTime);
            float showA = Mathf.Clamp01(Mathf.Max(skipShow, skipHeld > 0f ? 1f : 0f)) * end;
            skipText.color = new Color(0.75f, 0.82f, 0.9f, 0.85f * showA);
            sbRt.sizeDelta = new Vector2(300f * Mathf.Clamp01(skipHeld / CreditsSkipHold), 3f);
            skipImg.enabled = skipHeld > 0f;
            if (skipHeld >= CreditsSkipHold) { GameLog.Write("크레딧 건너뜀 (길게 누름)"); break; }
            yield return null;
        }
        Destroy(canvasGo);
        foreach (var cs in creditCropSprites) if (cs != null) Destroy(cs);   // 잘라 만든 스프라이트만 (텍스처는 캐시가 쓴다)
        creditCropSprites.Clear();
    }

    // 곡 위치 songT에서 크레딧을 시작할 때 크레딧 길이와 맞춘 숨 자리(-1 = 못 맞춤).
    // 곡은 EndingLoopEnd에서 EndingLoopStart로 돌아가므로(Sfx.cs) 반복 뒤의 숨 자리까지 앞으로 지나갈 순서대로 본다
    static float CreditsFitToBreath(float songT, out float breath)
    {
        breath = -1f;
        if (songT < 0f) return CreditsMinDur;
        float ahead = 0f, pos = songT;   // ahead: 지금부터 pos(곡 위치)까지 흐를 시간
        for (int lap = 0; lap < 3; lap++)
        {
            foreach (float b in EndingMusicBreaths)
            {
                if (b <= pos + 0.01f || b > Sfx.EndingLoopEnd + 0.01f) continue;
                float d = ahead + (b - pos) - CreditsBreathLead;
                if (d >= CreditsFitMinDur && d <= CreditsMaxDur) { breath = b; return d; }
            }
            ahead += Mathf.Max(0f, Sfx.EndingLoopEnd - pos);
            pos = Sfx.EndingLoopStart;
        }
        return CreditsMinDur;
    }

    void ClearUnknownStage()
    {
        if (unknownRoot != null) Destroy(unknownRoot.gameObject);
        unknownRoot = null;
        unknownGroundArrow = null;   // 땅 위 안내 화살표 (unknownRoot와 함께 지워졌다)
        unknownMotes = null;
        unknownTowers.Clear();
        unknownBlockers.Clear();
        unknownWreck = null;
        unknownWreckLight = null;
        unknownWreckBeam = null;
        unknownPlayer = null;
        unknownPlayerBody = null;
        unknownHintBoost = 0f;
        if (unknownGuideRoot != null) Destroy(unknownGuideRoot);
        unknownGuideRoot = null;
        unknownArrow = null;
        unknownGuideText = null;
        foreach (var o in unknownOwned) if (o != null) Destroy(o);
        unknownOwned.Clear();
        if (unknownPromptRoot != null) unknownPromptRoot.SetActive(false);
    }
}
