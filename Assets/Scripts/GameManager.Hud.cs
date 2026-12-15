using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager.cs에서 옮긴 부분 (2026-12-15, 동작 변경 없음): 강화 창 열기·구매, HUD 갱신(UpdateUI), 조준점, 단계 달성, 알림
public partial class GameManager
{
    void OpenUpgradePanel(bool open)
    {
        upPanelOpen = open;
        // 키트 강화 창은 키보드·휠로만 다룬다: 커서를 풀지 않고 시점을 잠근 채 둔다
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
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
            GameLog.Write("강화 구매: " + Balance.Upgrades[idx].name + " Lv" + state.Data.levels[idx] + " (" + state.Data.expedition + "회차)");   // balance_sim.py calibrate가 읽는다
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
                NovaOnEvolveBought(state.Level(Balance.Up.BaseEvolve));   // 강화 순간 노바 대사 (Reward.cs, 내러티브 담당)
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
        bool hudTextDue = hudTextTimer <= 0f;
        if (hudTextDue) hudTextTimer = HudTextInterval;

        // 목표·연료·알림 글자는 키트 HUD가 맡는다. 인벤토리(화물 게이지·광물 칸)는 I 키로 열 때만 보인다 (GameManager.UiBuild.cs).
        // 보이지 않는 글자는 만들지 않는다. 인벤토리가 막 열린 프레임에는 바로 새로 쓴다
        bool invShown = invRoot != null && invRoot.activeInHierarchy;
        bool invDue = hudTextDue || (invShown && !invShownLast);
        invShownLast = invShown;
        bool invLive = invShown;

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
            StageClearTick();   // 목표 글자는 꺼져 있다. 단계 달성 배너만 챙긴다 (HbStaging.cs)
        }
    }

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

    // 단계가 올라갔는지 확인하고 알린다 (StageText에서 떼어 냄: 새 UI는 목표 글자 없이 이것만 부른다). 지금 단계를 돌려준다
    int StageClearTick()
    {
        int cur = state.CurrentStage;
        // 단계 완료 메시지는 띄우지 않는다 (HUD의 목표 줄과 행성 이동 목록만 바뀐다). 대신 단계가 올라갈 때 짧은 소리만 낸다.
        if (lastStage >= 0 && cur > lastStage)
        {
            // 새 UI: 단계 달성 배너(배너 소리 포함)가 짧은 확인음을 대신한다 (HbStaging.cs)
            HbStageCleared(lastStage, cur);
        }
        lastStage = cur;
        return cur;
    }

    void ShowFeedback(string msg)
    {
        // 오른쪽 위 알림 카드로 보낸다. 타이머는 그대로 돌린다 (시추 설비 알림이 이 값을 보고 차례를 기다린다, Drill.cs)
        feedbackTimer = 2.5f;
        HbUiKit.HomeboundUiBridge.Feedback(msg);
    }

    // NovaSayFirst(Story.cs)가 줄 맨 앞에 넣은 대사 조각과 그 머무는 시간. 같은 문자열 객체인지로 알아본다
    // (맨 앞 조각이라 다음에 줄에서 꺼내지는 것이 이것이다. 그 사이 NovaSayNow가 같은 글을 띄워도 같은 대사라 해가 없다)
    string novaFirstRef;
    float novaFirstHold;

    // 매 프레임 (Update 맨 앞): 맡긴 조각이 화면에 올랐으면 머무는 시간을 부른 쪽이 준 값으로 바꾼다.
    // UpdateNova가 조각을 띄운 프레임의 다음 프레임 맨 앞에서 바뀌므로, 끝났는지 다시 보기 전에 바로잡힌다
    void NovaFirstHoldTick()
    {
        if (novaFirstRef == null) return;
        if (ReferenceEquals(novaCur, novaFirstRef)) { novaHold = novaFirstHold; novaFirstRef = null; }
        else if (novaCur == null && novaQueue.Count == 0) novaFirstRef = null;   // ClearNova·NovaSayNow로 줄이 비었다: 맡긴 조각은 나오지 않는다
    }
}
