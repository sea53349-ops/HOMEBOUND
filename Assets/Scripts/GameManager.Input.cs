using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager에서 떼어 낸 입력 처리 (함수는 옮기기만 했다): 시점, 기지 F/B, 행성 이동 숫자 키,
// 지구 귀환 5 키, 강화 창 선택·구매 키.
public partial class GameManager
{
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

    // 새 판의 첫 시선: 착륙 지점에서 기지·탐사선 쪽(yaw 180)을 수평(pitch 0)으로 본다 (SkyProcedural.cs '착륙 첫 시야')
    const float LookYawStart = 180f, LookPitchStart = 0f;

    // 새 게임·불러오기·다음 회차 출발·오프닝 끝·타이틀로 돌아가기에서 부른다.
    // 시선은 세이브에 없고 판을 바꿔도 이어졌다: 직전 판에서 하늘을 보고 있었으면 새 게임 첫 화면이 하늘만 보였다.
    // 돌아보기 연출·화면 흔들림·채굴 반동도 함께 비운다 (다음 UpdateCamera가 이 값으로 카메라를 맞춘다)
    void ResetLook()
    {
        HbLookCancel();
        yaw = LookYawStart;
        pitch = LookPitchStart;
        shakeT = 0f;
        camPunch = 0f;
        if (probe != null) probe.rotation = Quaternion.Euler(0, yaw, 0);
    }

    // F: 기지 근처에서 제출, B: 중앙(착륙 지점) 근처에서 탐사기지 건설
    void HandleBaseInput()
    {
        if (KeyDown(KeyInteract, KeyCode.F))   // 새 UI에서는 설정에서 바꾼 '상호작용' 키 (HbInput.cs)
        {
            // 하모니 호 잔해 곁: 신호를 잡았으면 조사, 아직이면 스캔하라고 알린다 (HarmonyLogs.cs). 잔해는 기지·탐사선에서 멀리 떨어져 있다
            if (TryHarmonyInteract()) { }
            // 탐사선 앞: 행성 목록 (기지를 조준하고 있으면 기지가 우선)
            else if (AimingAtParked()) ToggleTravelPanel();   // 실제로 탐사선 면을 조준했을 때만 (기지보다 가까운 쪽이 이긴다)
            // 기지가 없으면 무엇을 해야 하는지 알려 준다 (B 키를 모르면 2단계에서 막혔다)
            else if (!state.IsBaseBuilt(planetIndex))
                ShowFeedback("이 행성엔 아직 기지가 없습니다. 착륙 지점에서 " + KeyWith(KeyBuild, "B", "로", "로") + " 탐사기지를 세우세요 (" + Balance.OreName[Balance.Planets[planetIndex].ore] + " " + Balance.BaseBuildCost + "개)");
            else if (!AtBase()) TrySendDrone();   // 기지 밖: 드론으로 화물을 창고에 보낸다 (드론이 없으면 안내만)
            else if (upPanelOpen) OpenUpgradePanel(false);   // 강화 창이 열려 있으면 F는 창을 닫는다
            // 기지 제출 거리 안이면 어디를 보든 화물을 넣고 강화 창을 연다 (탐사선을 조준했을 때만 위에서 행성 목록).
            // 예전에는 기지에 커서를 맞춰야 했는데, 1단계 기지(높이 4.5m, 가운데가 빈 낮은 모델)는 제출 거리 안에서 기지 쪽을 봐도
            // 맞는 시선이 20~41%뿐이었다 (7차 4번, -travelbench -aimcheck)
            else { if (state.CargoTotal > 0) SubmitCargo(); OpenUpgradePanel(true); }
        }
        if (KeyDown(KeyBuild, KeyCode.B)) TryBuildBase();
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

    // 기지 근처: ↑↓로 업그레이드를 고르고 Enter로 강화한다 (마우스 커서가 잠긴 플레이 중에도 가능)
    void HandleUpgradeInput()
    {
        if (Time.frameCount == uiConsumedFrame) return;   // 메뉴를 Enter로 닫은 그 프레임 (원치 않는 구매 방지)
        if (upPanelOpen && !AtBase()) OpenUpgradePanel(false);   // 기지에서 멀어지면 강화 창을 닫고 시점을 다시 잠근다
        if (!UpgradePanelVisible()) return;
        HbUpgradeInput();   // 키트 강화 창의 선택·구매 (입력은 여기 한 곳에서만 읽는다, HbMenus.cs)
    }
}
