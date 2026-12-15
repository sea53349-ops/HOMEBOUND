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
}
