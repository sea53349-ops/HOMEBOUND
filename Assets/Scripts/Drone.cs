using UnityEngine;

// 드론 (보라 광석으로 1레벨 해금): 기지 밖에서 F를 누르면 화물을 전부 기지 창고까지 날라 준다.
// 재사용 대기시간: Lv1 30초, Lv2 10초. 기지가 세워진 행성에서만 날고, 행성을 옮기면 못 간 화물은 창고에 넣는다.
// 드론 진행: 0~1 캐릭터 → 기지(도착 순간 창고에 들어간다), 1~2 기지 → 지금 캐릭터가 있는 곳 (몸으로 돌아와 사라진다).
// 머리 위 출발 지점으로 되돌아오면 그 사이 걸어간 경우 엉뚱한 곳에서 사라지므로,
// 가슴 앞에서 작게 나타나 떠올라 기지로 가고, 돌아올 때는 매 프레임 지금 캐릭터의 몸(가슴 앞)을 향해 날아와
// 작아지며 몸으로 들어간다. 나는 동안 아래로 뿜는 추진 불티 · 꼬리 빛줄기 · 배 밑 빛 번짐이 보이고,
// 출발·기지 도착·귀환 순간에 빛이 번쩍인다.
// 재해 경고가 뜬 순간부터 끝날 때까지 드론이 뜨지 못한다 (경고를 보고 F 한 번으로 피해를 0으로 만들던 것을 막는다):
// 화물이 쌓이면 경고 전에 미리 보내 두거나, 기지로 돌아가거나, 피해 가며 버텨야 한다. 이미 날고 있는 드론은 화물을 무사히 기지에 내리지만,
// 재해(경고~진행) 중에 기지에 닿으면 그대로 기지에 머물다가 재해가 끝난 뒤 돌아온다. 머무는 동안 재사용 시계가 멈추고,
// 대기가 끝나면 머문 시간만큼 재사용 대기가 늘어난다(Balance.DroneShelterExtra, 상한 30초):
// '경고 직전에 보낸다'는 화물을 지키는 대신 재해 뒤 한동안 드론을 못 쓰는 선택이 된다.
// 기지에 머무는 중에 이륙하면 그 자리에서 대기를 끝낸다 (대가를 매기고 드론을 치운다).
public partial class GameManager
{
    GameObject droneTemplate;     // 드론 모델 (scout_drone.glb, 가장 긴 변 2.5m)
    GameObject droneObj;          // 날고 있는 드론
    bool droneBusy;               // 운반 중
    bool droneDelivered;          // 기지에 도착해 광석을 내려놓았는지
    double[] droneLoad;           // 운반 중인 광석 (종류별)
    float droneTimer;             // 다음 운반까지 남은 시간
    float droneT;                 // 운반 진행도 (0~1 가는 길, 1~2 오는 길)
    Vector3 droneTo;              // 도착 지점 (기지 위)
    int droneForPlanet = -1;      // 드론이 날고 있는 행성
    float droneDockYaw;           // 귀환 지점(가슴 앞)을 정하는 시선 방향: 마우스를 휙 돌려도 드론이 튀지 않게 천천히 따라간다
    Vector3 droneBaseScale = Vector3.one;   // 모델 원래 배율 (템플릿이 2.5m에 맞춘 값)
    Vector3 droneLastPos;         // 지난 프레임 위치 (나는 방향으로 기울이는 데 쓴다)
    bool droneSheltered;          // 재해 중이라 기지 위에 머무는 중 (재해가 끝나면 돌아온다)
    float droneShelterT;          // 이번에 기지에 머문 시간 (대기가 끝나면 이만큼 재사용 대기가 늘어난다)

    // 나는 동안의 이펙트 (드론의 자식. 드론이 작아지면 함께 작아진다)
    Transform droneFx;
    ParticleSystem droneJet;      // 아래로 뿜는 추진 불티 (월드 공간: 지나온 자리에 남아 흩어진다)
    TrailRenderer droneTrail;     // 꼬리 빛줄기
    Transform droneGlow;          // 배 밑 빛 번짐 (카메라를 향한다)
    MaterialPropertyBlock droneGlowMpb;
    Material droneTrailMat;

    static readonly Color DroneCyan = new Color(0.5f, 0.9f, 1f, 0.9f);

    void UpdateDrone(float dt)
    {
        if (paused || inTitle) return;
        droneTimer = DroneTimerTick(droneTimer, droneSheltered, dt);   // 재사용 대기시간은 다른 행성에 있거나 비행 중에도 줄어든다 (재해로 기지에 머무는 동안은 멈춘다)
        if (droneSheltered) droneShelterT += dt;
        if (traveling)
        {
            // 기지에 머무는 중 이륙: 여기서 대기를 끝낸다 (예전에는 먼저 return해 대기가 풀리지 않고 비행 내내 시계가 멈췄다)
            if (DroneShelterShouldEnd(droneSheltered, DroneGrounded, true)) CancelDrone();
            return;
        }
        bool active = state.HasDrone && mode == Mode.Planet && probe != null && state.IsBaseBuilt(planetIndex);
        if (!active)
        {
            CancelDrone();
            droneForPlanet = -1;
            return;
        }
        if (droneForPlanet != planetIndex)
        {
            CancelDrone();
            droneForPlanet = planetIndex;
        }

        if (!droneBusy) return;   // 드론은 기지 밖에서 F를 눌렀을 때만 출발한다 (TrySendDrone)

        // 시선을 빠르게 따라가되(초당 10) 마우스를 휙 돌린 순간에만 부드럽게: 너무 느리면 빨리 돌 때 귀환 지점이 시야 밖 옆구리로 밀린다
        droneDockYaw = Mathf.LerpAngle(droneDockYaw, yaw, 1f - Mathf.Exp(-dt * 10f));
        Vector3 dock = DroneDockPoint();

        // 길: 2차 베지어 곡선 (시작 a · 조절점 c · 끝 b). 몸 쪽 끝은 매 프레임 지금 몸 위치로 다시 잡는다.
        bool outbound = droneT < 1f;
        Vector3 a, b, c;
        float speed;
        if (outbound)
        {
            // 가는 길: 가슴 앞에서 곧장 위로 떠오른 뒤 기지 쪽으로 휘어 간다 (떠오르는 동안 걸어도 몸에서 떨어져 나간다)
            a = dock;
            b = droneTo;
            c = Vector3.Lerp(a, b, 0.25f) + Vector3.up * Mathf.Clamp(4f + Vector3.Distance(a, b) * 0.06f, 4f, 9f);
            speed = Balance.DroneSpeed;
        }
        else
        {
            // 오는 길: 기지에서 출발해 시선 앞쪽 위에서 내려와 가슴 앞으로 들어온다.
            // 기지가 등 뒤에 있으면 머리 위를 넘어 앞으로 돌아온다 (카메라를 뚫고 지나가지 않게)
            a = droneTo;
            b = dock;
            c = b + DroneFlatFwd() * 5f + Vector3.up * 4.5f;
            // 빈 몸이라 조금 더 빠르고, 엔진을 강화해 빨리 달려도 따라잡는다
            speed = Mathf.Max(Balance.DroneSpeed * 1.3f, state.MoveSpeed * 1.5f);
        }
        float len = 0.5f * (Vector3.Distance(a, b) + Vector3.Distance(a, c) + Vector3.Distance(c, b));   // 곡선 길이 어림값
        // 재해 중 기지에 닿은 드론: 기지 위에 머문다 (돌아오는 길을 시작하지 않는다). 재해가 끝나면 이어서 돌아온다
        bool shelterNow = droneDelivered && droneT <= 1.0001f && DroneGrounded;
        if (shelterNow != droneSheltered)
        {
            if (shelterNow)
            {
                droneSheltered = true;
                droneShelterT = 0f;
                ShowFeedback("드론이 " + Balance.HazardNames[HazardKind] + " 동안 기지에 머뭅니다  ·  머문 만큼 재사용이 늦어집니다");
            }
            else EndDroneShelter(true);   // 재해가 끝났다: 이어서 돌아온다
        }
        if (droneSheltered) droneT = 1f;
        else droneT += dt / Mathf.Max(1f, len / speed);

        if (!droneDelivered && droneT >= 1f)
        {
            // 기지 도착: 광석을 창고에 내린다
            droneDelivered = true;
            double total = 0;
            foreach (var v in droneLoad) total += v;
            HbSubmitBegin();   // 새 UI: 광물별로 창고에 들어간 양을 알 수 있게 (HbStaging.cs)
            state.DroneDeliver(droneLoad);
            state.Save();
            HbSubmitEnd(false);   // 새 UI: 창고에 들어간 광물이 보유량 숫자로 날아간다 (번쩍임 없이)
            ShowFeedback("드론이 광석 " + Balance.Format(total) + "개를 기지 창고로 옮겼습니다");
            // 기지 위에서 빛이 번지고 광석 빛 방울이 떠오른다
            VfxPop(VfxWarpTex, droneTo, new Vector2(4f, 4f), 0.6f, DroneCyan);
            VfxPop(VfxOrbTex, droneTo, new Vector2(2.2f, 2.2f), 0.7f, new Color(0.75f, 1f, 0.9f, 1f), false, 1.2f);
            if (DroneGrounded) droneT = 1f;   // 재해 중: 다음 프레임부터 기지 위에 머문다
        }

        if (droneT >= 2f)
        {
            // 몸으로 돌아왔다: 가슴 앞에서 빛이 번쩍이고 사라진다 (다음 출발은 재사용 대기시간이 끝난 뒤 F로)
            VfxPop(VfxWarpTex, dock, new Vector2(0.5f, 0.5f), 0.45f, DroneCyan);
            Sfx.Play("ui_confirm", 0.5f);
            DroneDetachFx();
            CancelDrone();
            return;
        }

        if (droneObj == null) return;
        float u = outbound ? droneT : droneT - 1f;
        float e = u * u * (3f - 2f * u);   // 천천히 떠나 빨라졌다가 천천히 닿는다
        float ie = 1f - e;
        Vector3 pos = ie * ie * a + 2f * ie * e * c + e * e * b;
        var tf = droneObj.transform;
        tf.position = pos;

        // 크기: 2.5m 드론을 그대로 가슴 앞까지 데려오면 화면을 다 가린다. 가까울수록 작아진다 (12m 밖 1배 → 1.2m 0.16배).
        // 출발할 때는 가슴 앞에서 작게 나타나 커지고, 돌아올 때는 몸에 닿으며 작아져 사라진다
        float eyeD = cam != null ? Vector3.Distance(pos, cam.transform.position) : 10f;
        float s = Mathf.Lerp(0.16f, 1f, Mathf.InverseLerp(1.2f, 12f, eyeD));
        if (outbound) s *= Mathf.SmoothStep(0f, 1f, u / 0.12f);
        else s *= 1f - Mathf.SmoothStep(0f, 1f, (u - 0.86f) / 0.14f);
        s = Mathf.Max(s, 0.001f);
        tf.localScale = droneBaseScale * s;

        // 나는 방향으로 돌고, 빨리 날수록 앞으로 숙인다 (곧장 떠오를 때는 방향을 그대로 둔다)
        Vector3 vel = (pos - droneLastPos) / Mathf.Max(dt, 1e-4f);
        droneLastPos = pos;
        Vector3 flat = new Vector3(vel.x, 0f, vel.z);
        float hs = flat.magnitude;
        if (hs > 0.3f)
        {
            float tilt = 16f * Mathf.Clamp01(hs / 14f);
            var target = Quaternion.LookRotation(flat / hs, Vector3.up) * Quaternion.Euler(tilt, 0f, 0f);
            tf.rotation = Quaternion.Slerp(tf.rotation, target, 1f - Mathf.Exp(-dt * 6f));
        }
        UpdateDroneFx(s, vel.magnitude, eyeD);
    }

    // 출발·귀환 지점: 지금 캐릭터의 가슴 앞 (1인칭이라 몸 한가운데로 오면 카메라를 뚫고 지나가 화면을 가린다)
    Vector3 DroneDockPoint()
    {
        Vector3 eye = probe.position + Vector3.up * EyeHeight;
        return eye + DroneFlatFwd() * 0.85f + Vector3.down * 0.45f;
    }

    Vector3 DroneFlatFwd() => Quaternion.Euler(0f, droneDockYaw, 0f) * Vector3.forward;

    // 드론이 지금 출발할 수 있는지 (HUD 표시와 F 처리에 같이 쓴다)
    bool DroneCanUse() => state.HasDrone && mode == Mode.Planet && probe != null && state.IsBaseBuilt(planetIndex);
    bool DroneReady() => DroneCanUse() && !droneBusy && droneTimer <= 0f;

    // 새 UI 드론 표시(HomeboundUiBridge.PushDrone → HbDroneBadge)가 읽는 값. 규칙은 바꾸지 않고 읽기만 한다.
    //   0 숨김(드론 없음·이 행성에 기지 없음) · 1 준비 · 2 운반 중·재사용 대기 · 3 재해로 출격 금지 · 4 재해 중 기지 대기
    internal int HbDroneMode => !DroneCanUse() ? 0
                              : droneSheltered ? 4
                              : DroneGrounded && !droneBusy ? 3
                              : droneBusy || droneTimer > 0f ? 2 : 1;
    // ---------- 기지 대기 규칙 (순수 함수: TestsHazard가 같은 함수를 부른다) ----------
    // 재사용 시계: 기지 대기 중에는 멈춘다
    public static float DroneTimerTick(float timer, bool sheltered, float dt) => timer > 0f && !sheltered ? timer - dt : timer;
    // 대기를 끝낼 때: 재해가 끝났거나(경고·진행이 아님) 이륙·행성 이동 중
    public static bool DroneShelterShouldEnd(bool sheltered, bool grounded, bool traveling) => sheltered && (!grounded || traveling);
    // 대기가 끝난 뒤 재사용 대기: 남은 시간 + 머문 시간 × 배율 (상한 Balance.DroneShelterExtraMax)
    public static float DroneTimerAfterShelter(float timer, float shelteredSec) => Mathf.Max(0f, timer) + Balance.DroneShelterExtra(shelteredSec);

    // 기지 대기를 끝내고 대가를 매긴다 (재해 끝·이륙·행성 이동·드론 정리 모두 여기로)
    void EndDroneShelter(bool announce)
    {
        if (!droneSheltered) return;
        droneSheltered = false;
        float extra = Balance.DroneShelterExtra(droneShelterT);
        droneTimer = DroneTimerAfterShelter(droneTimer, droneShelterT);
        droneShelterT = 0f;
        if (announce && extra >= 1f)
            ShowFeedback("드론 점검: 기지에 머문 만큼 재사용 +" + Mathf.CeilToInt(extra) + "초");
    }

    internal float HbDroneLeft => Mathf.Max(0f, droneTimer);   // 남은 재사용 시간(초)
    internal float HbDroneCharge01 => 1f - Mathf.Clamp01(droneTimer / Mathf.Max(0.01f, state.DroneInterval));   // 0 막 출발 → 1 준비

    // 기지 밖에서 F: 드론이 화물을 전부 싣고 기지 창고로 옮긴다. 출발하면 재사용 대기시간(Lv1 30초, Lv2 10초)이 시작된다.
    // 출발했으면 true. 못 가면 이유를 알려 주고 false.
    bool TrySendDrone(bool quiet = false)
    {
        string why = null;
        if (!state.HasDrone) why = "탐사기지 근처에서 " + KeyWith(KeyInteract, "F", "로", "로") + " 제출할 수 있습니다 (드론을 강화하면 어디서나 " + KeyWith(KeyInteract, "F", "로", "로") + " 화물을 보낼 수 있습니다)";
        else if (!state.IsBaseBuilt(planetIndex)) why = "이 행성엔 기지가 없어 드론을 보낼 수 없습니다";
        else if (droneSheltered) why = DroneGroundedNote();
        else if (droneBusy) why = "드론이 화물을 나르는 중입니다";
        else if (DroneGrounded) why = DroneGroundedNote();
        else if (droneTimer > 0f) why = "드론 준비 중: " + Mathf.CeilToInt(droneTimer) + "초";
        else if (state.CargoTotal <= 0) why = "드론으로 보낼 화물이 없습니다";
        if (why != null)
        {
            if (!quiet) { ShowFeedback(why); Sfx.Play("fail"); }
            return false;
        }
        StartDroneTrip();
        if (!quiet) { ShowFeedback("드론 출발! 화물을 기지 창고로 옮깁니다"); Sfx.Play("takeoff", 0.6f); }
        return true;
    }

    // 화물 줄 오른쪽: 기지 밖에서 드론 상태 (준비됨 / 남은 초 / 운반 중)
    string DroneHudText()
    {
        if (!DroneCanUse()) return "";
        if (droneSheltered) return "   <color=#ff8a70>드론 기지 대기 (" + Balance.HazardNames[HazardKind] + ")</color>";
        if (droneBusy) return "   <color=#8a93a0>드론 운반 중</color>";
        if (DroneGrounded) return "   <color=#ff8a70>드론 대기 (" + Balance.HazardNames[HazardKind] + ")</color>";
        if (droneTimer > 0f) return "   <color=#8a93a0>드론 " + Mathf.CeilToInt(droneTimer) + "초</color>";
        return "   <color=#ffd76a>" + KeyLabel(KeyInteract, "F") + "</color> 드론";   // 키 글자는 다른 안내와 같은 금색
    }

    // 재해 경고·진행 중 드론을 부르면: "유성우 동안 드론이 뜨지 못합니다 (24초 남음) · 기지로 돌아가 F로 제출하세요"
    string DroneGroundedNote()
    {
        int sec = Mathf.CeilToInt(HazardLeftTotal);
        return Balance.HazardNames[HazardKind] + " 동안 드론이 뜨지 못합니다" + (sec > 0 ? " (" + sec + "초 남음)" : "")
               + "  ·  기지로 돌아가 " + KeyWith(KeyInteract, "F", "로", "로") + " 제출하세요";
    }

    // 이미 겪은 재해의 경고가 뜬 순간 (Hazard.cs, 처음 만난 재해에는 부르지 않는다):
    // 드론이 묶였고, 다음에는 경고 전에 미리 보내 두라고 짧게 알린다 (화물이 화물칸의 1/3 이상일 때만)
    void DroneHazardWarn()
    {
        if (!DroneCanUse() || droneBusy || state.CargoTotal < state.CargoCap / 3.0) return;
        ShowFeedback("재해가 끝날 때까지 드론이 묶였습니다  ·  화물이 쌓이면 경고 전에 미리 보내 두세요");
    }

    // 화물을 전부 싣는다
    void StartDroneTrip()
    {
        droneTimer = state.DroneInterval;
        HbUiKit.HbAchievements.Add(AchDrone);   // 도전 과제 '택배 기사'
        var load = new double[Balance.OreName.Length];
        double room = double.MaxValue;
        for (int k = Balance.OreName.Length - 1; k >= 0 && room > 0; k--)
        {
            double take = System.Math.Min(state.Data.cargo[k], room);
            if (take <= 0) continue;
            load[k] = take;
            state.Data.cargo[k] -= take;
            room -= take;
        }
        double total = 0;
        foreach (var v in load) total += v;
        if (total <= 0) return;   // 실을 화물이 없으면 다음 간격을 기다린다

        droneLoad = load;
        droneBusy = true;
        droneDelivered = false;
        droneT = 0f;
        droneDockYaw = yaw;
        Vector3 start = DroneDockPoint();
        droneTo = BaseOrigin + Vector3.up * 5f;
        if (droneTemplate != null)
        {
            droneObj = Instantiate(droneTemplate);
            droneObj.SetActive(true);
        }
        else
        {
            droneObj = MakePrim(PrimitiveType.Sphere, null, start, Vector3.one * 1.2f, new Color(0.9f, 0.6f, 1f), Quaternion.identity).gameObject;
        }
        droneBaseScale = droneObj.transform.localScale;
        droneObj.transform.position = start;
        droneObj.transform.rotation = Quaternion.Euler(0f, droneDockYaw, 0f);
        droneObj.transform.localScale = droneBaseScale * 0.001f;   // 가슴 앞에서 작게 나타나 커진다 (UpdateDrone)
        droneLastPos = start;
        BuildDroneFx();
        VfxPop(VfxWarpTex, start, new Vector2(0.45f, 0.45f), 0.4f, DroneCyan);   // 몸에서 떨어져 나오는 순간의 빛
    }

    // ---------- 나는 동안의 이펙트 ----------

    void BuildDroneFx()
    {
        if (droneObj == null) return;
        // 묶음 안은 드론 배율 1일 때의 미터 단위다 (템플릿 배율을 되돌린다). 드론이 작아지면 함께 작아진다
        var holder = new GameObject("DroneFx").transform;
        holder.SetParent(droneObj.transform, false);
        holder.localScale = Vector3.one / Mathf.Max(1e-4f, droneBaseScale.x);
        droneFx = holder;

        // 1) 아래로 뿜는 추진 불티: 월드 공간이라 지나온 자리에 남아 흩어지며 길을 그린다
        var jg = new GameObject("DroneJet");
        jg.transform.SetParent(holder, false);
        jg.transform.localPosition = new Vector3(0f, -0.5f, 0f);   // 드론 배 밑 (드론 높이 약 1.1m)
        jg.transform.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        var ps = jg.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.28f);
        main.maxParticles = 240;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;   // 크기·속도는 UpdateDroneFx가 드론 크기에 맞춘다
        main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.45f, 0.9f, 1f));
        var em = ps.emission;
        em.rateOverTime = 60f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 14f;
        shape.radius = 0.2f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.35f, 0.85f, 1f), 0.45f), new GradientColorKey(new Color(0.2f, 0.35f, 1f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.25f));
        var pr = jg.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Stretch;
        pr.velocityScale = 0.05f;
        pr.lengthScale = 1.6f;
        pr.sharedMaterial = VfxAdditiveMat(VfxWarpTex, SparkMat());   // 가운데 흰 · 둘레 파란 빛 (fx_spark.png는 주황이라 빨간 점으로 보였다)
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        ps.Play();
        droneJet = ps;

        // 2) 꼬리 빛줄기
        if (droneTrailMat == null) droneTrailMat = ConstructAdditive();   // 흰 바탕 Additive (BaseConstruction.cs)
        if (droneTrailMat != null)
        {
            var tg = new GameObject("DroneTrail");
            tg.transform.SetParent(holder, false);
            var tr = tg.AddComponent<TrailRenderer>();
            tr.sharedMaterial = droneTrailMat;
            tr.time = 0.55f;
            tr.minVertexDistance = 0.15f;
            tr.widthMultiplier = 0.001f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));   // 드론 쪽이 굵고 꼬리로 갈수록 가늘다
            var tgc = new Gradient();
            tgc.SetKeys(new[] { new GradientColorKey(new Color(0.7f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.3f, 0.6f, 1f), 1f) },
                        new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = tgc;
            tr.numCapVertices = 2;
            tr.alignment = LineAlignment.View;
            tr.textureMode = LineTextureMode.Stretch;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.Clear();
            droneTrail = tr;
        }

        // 3) 배 밑 빛 번짐 (카메라를 향하는 판)
        var gm = VfxAdditiveMat(VfxWarpTex, null);
        if (gm != null)
        {
            var gg = new GameObject("DroneGlow");
            gg.transform.SetParent(holder, false);
            gg.transform.localPosition = new Vector3(0f, -0.42f, 0f);
            gg.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            var mr = gg.AddComponent<MeshRenderer>();
            mr.sharedMaterial = gm;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            droneGlow = gg.transform;
            if (droneGlowMpb == null) droneGlowMpb = new MaterialPropertyBlock();
        }
    }

    // s: 드론 크기 배율(0~1), speed: 지금 속력(m/s), eyeD: 눈과의 거리(m). 빨리 날수록 불티가 세진다
    void UpdateDroneFx(float s, float speed, float eyeD)
    {
        if (droneFx == null) return;
        float pw = Mathf.Clamp01(0.35f + speed / 25f);
        if (droneJet != null)
        {
            // 두 값 사이 무작위 곡선은 ...Multiplier가 큰 값만 바꾸므로 곡선을 통째로 다시 준다
            var main = droneJet.main;
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f * s, 0.28f * s);
            float k = Mathf.Lerp(0.4f, 1f, s);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f * k, 7f * k);
            var em = droneJet.emission;
            em.rateOverTime = 70f * pw * Mathf.Clamp01(s * 1.5f);
        }
        if (droneTrail != null)
        {
            // 눈 가까이(2.5m 안)에서는 꼬리를 그리지 않는다: 지나온 자리가 카메라 코앞이라 화면을 가로지르는 넓은 띠가 됐다.
            // 6m부터 가늘어져 몸에 닿기 전에 사라진다 (출발할 때도 가슴 앞이 아니라 조금 떠오른 뒤부터 꼬리가 생긴다)
            droneTrail.emitting = eyeD > 2.5f;
            droneTrail.widthMultiplier = 0.6f * s * Mathf.InverseLerp(2.5f, 6f, eyeD);
        }
        if (droneGlow != null && cam != null)
        {
            droneGlow.rotation = cam.transform.rotation;
            float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 17f) + 0.06f * Mathf.Sin(Time.time * 31f);
            droneGlow.localScale = new Vector3(1.9f * pulse, 1.9f * pulse, 1f);
            droneGlowMpb.SetColor("_TintColor", new Color(0.45f, 0.85f, 1f, 0.5f * (0.6f + 0.4f * pw)));
            var r = droneGlow.GetComponent<MeshRenderer>();
            if (r != null) r.SetPropertyBlock(droneGlowMpb);
        }
    }

    // 몸에 닿아 사라질 때: 꼬리 빛줄기와 불티는 떼어 내 잠깐 남겼다가 스스로 지운다 (빛이 몸으로 빨려 드는 꼬리)
    void DroneDetachFx()
    {
        if (droneTrail != null)
        {
            droneTrail.transform.SetParent(null, true);
            droneTrail.emitting = false;
            droneTrail.autodestruct = true;
            Destroy(droneTrail.gameObject, droneTrail.time + 0.3f);
        }
        if (droneJet != null)
        {
            droneJet.transform.SetParent(null, true);
            droneJet.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(droneJet.gameObject, 0.8f);
        }
        droneTrail = null;
        droneJet = null;
    }

    // 드론을 치운다. 아직 기지에 내리지 못한 화물은 그대로 창고에 넣는다
    // (화물칸으로 되돌리면 F로 보낸 뒤 행성을 옮겼을 때 화물칸이 다시 가득 차서 막힌다)
    void CancelDrone()
    {
        if (droneObj != null) Destroy(droneObj);   // 이펙트는 드론의 자식이라 함께 지워진다
        droneObj = null;
        droneFx = null;
        droneJet = null;
        droneTrail = null;
        droneGlow = null;
        if (droneBusy && !droneDelivered && droneLoad != null)
        {
            state.DroneDeliver(droneLoad);
            state.Save();
        }
        EndDroneShelter(false);   // 머물던 중이면 대가를 매긴다 (이륙·종료 때라 알림은 띄우지 않는다. HUD 드론 배지가 남은 초를 보여 준다)
        droneBusy = false;
        droneDelivered = false;
        droneLoad = null;
    }
}
