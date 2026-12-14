using UnityEngine;

// 드론 (보라 광석으로 1레벨 해금): 기지 밖에서 F를 누르면 화물을 전부 기지 창고까지 날라 준다.
// 재사용 대기시간: Lv1 30초, Lv2 10초. 기지가 세워진 행성에서만 날고, 행성을 옮기면 못 간 화물은 탐사선 화물칸으로 되돌린다.
// 드론 진행: 0~1 탐사선 → 기지(도착 순간 창고에 들어간다), 1~2 기지 → 탐사선 (돌아오면 사라진다).
public partial class GameManager
{
    GameObject droneTemplate;     // 드론 모델 (scout_drone.glb)
    GameObject droneObj;          // 날고 있는 드론
    bool droneBusy;               // 운반 중
    bool droneDelivered;          // 기지에 도착해 광석을 내려놓았는지
    double[] droneLoad;           // 운반 중인 광석 (종류별)
    float droneTimer;             // 다음 운반까지 남은 시간
    float droneT;                 // 운반 진행도 (0~2)
    Vector3 droneFrom, droneTo;   // 출발 지점(탐사선 위), 도착 지점(기지 위)
    int droneForPlanet = -1;      // 드론이 날고 있는 행성

    void UpdateDrone(float dt)
    {
        if (paused || inTitle) return;
        if (droneTimer > 0f) droneTimer -= dt;   // 재사용 대기시간은 다른 행성에 있거나 비행 중에도 줄어든다
        if (traveling) return;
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

        float travel = Mathf.Max(1f, Vector3.Distance(droneFrom, droneTo) / Balance.DroneSpeed);
        droneT += dt / travel;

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
        }

        if (droneT >= 2f)
        {
            // 돌아왔다: 드론을 치운다 (다음 출발은 재사용 대기시간이 끝난 뒤 F로)
            CancelDrone();
            return;
        }

        if (droneObj != null)
        {
            float p = droneT <= 1f ? droneT : 2f - droneT;
            Vector3 pos = Vector3.Lerp(droneFrom, droneTo, p);
            pos.y += Mathf.Sin(Mathf.PI * p) * 4f;   // 가운데를 살짝 띄워 포물선으로 난다
            droneObj.transform.position = pos;
            Vector3 dir = droneT <= 1f ? droneTo - droneFrom : droneFrom - droneTo;
            if (dir.sqrMagnitude > 0.01f) droneObj.transform.rotation = Quaternion.LookRotation(dir.normalized);
        }
    }

    // 드론이 지금 출발할 수 있는지 (HUD 표시와 F 처리에 같이 쓴다)
    bool DroneCanUse() => state.HasDrone && mode == Mode.Planet && probe != null && state.IsBaseBuilt(planetIndex);
    bool DroneReady() => DroneCanUse() && !droneBusy && droneTimer <= 0f;

    // 기지 밖에서 F: 드론이 화물을 전부 싣고 기지 창고로 옮긴다. 출발하면 재사용 대기시간(Lv1 30초, Lv2 10초)이 시작된다.
    // 출발했으면 true. 못 가면 이유를 알려 주고 false.
    bool TrySendDrone(bool quiet = false)
    {
        string why = null;
        if (!state.HasDrone) why = "탐사기지 근처에서 " + KeyWith(KeyInteract, "F", "로", "로") + " 제출할 수 있습니다 (드론을 강화하면 어디서나 " + KeyWith(KeyInteract, "F", "로", "로") + " 화물을 보낼 수 있습니다)";
        else if (!state.IsBaseBuilt(planetIndex)) why = "이 행성엔 기지가 없어 드론을 보낼 수 없습니다";
        else if (droneBusy) why = "드론이 화물을 나르는 중입니다";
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
        if (droneBusy) return "   <color=#8a93a0>드론 운반 중</color>";
        if (droneTimer > 0f) return "   <color=#8a93a0>드론 " + Mathf.CeilToInt(droneTimer) + "초</color>";
        return "   <color=#ffd76a>" + KeyLabel(KeyInteract, "F") + "</color> 드론";   // 키 글자는 다른 안내와 같은 금색
    }

    // 화물을 전부 싣는다
    void StartDroneTrip()
    {
        droneTimer = state.DroneInterval;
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
        droneFrom = probe.position + Vector3.up * 2.5f;
        droneTo = BaseOrigin + Vector3.up * 5f;
        if (droneTemplate != null)
        {
            droneObj = Instantiate(droneTemplate);
            droneObj.SetActive(true);
        }
        else
        {
            droneObj = MakePrim(PrimitiveType.Sphere, null, droneFrom, Vector3.one * 1.2f, new Color(0.9f, 0.6f, 1f), Quaternion.identity).gameObject;
        }
        droneObj.transform.position = droneFrom;
    }

    // 드론을 치운다. 아직 기지에 내리지 못한 화물은 그대로 창고에 넣는다
    // (예전에는 화물칸으로 되돌렸는데, F로 보낸 뒤 행성을 옮기면 화물칸이 다시 가득 차서 막혔다)
    void CancelDrone()
    {
        if (droneObj != null) Destroy(droneObj);
        droneObj = null;
        if (droneBusy && !droneDelivered && droneLoad != null)
        {
            state.DroneDeliver(droneLoad);
            state.Save();
        }
        droneBusy = false;
        droneDelivered = false;
        droneLoad = null;
    }
}
