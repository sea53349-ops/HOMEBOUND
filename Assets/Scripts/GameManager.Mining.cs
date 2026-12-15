using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using GLTFast;
using UnityEngine;
using UnityEngine.UI;

// GameManager에서 떼어 낸 채굴 묶음 (함수는 옮기기만 했다): 채굴 대상 고르기, 캐기 진행(UpdateMining·MineStep), 캐기(Harvest).
// 스캔 파동은 GameManager.Scan.cs, 곡괭이·타격 빛은 GameManager.MiningTool.cs, 광물 빛·빛 기둥은 GameManager.OreGlow.cs.
public partial class GameManager
{
    // ---------- 스캔 / 채굴 (행성 모드) ----------

    bool MineHeld => !upPanelOpen && (HbMineKeyHeld() || uiShotForceMine);   // 채굴은 좌클릭 (스페이스바는 점프). 새 UI에서는 설정에서 바꾼 키 (HbInput.cs)

    bool IsMining()
    {
        return MineHeld && TargetDeposit() != null;
    }

    // 탐사선 가까이의 채굴 가능한 매장지 (스캔되고, 고갈되지 않은 것)
    Deposit TargetDeposit()
    {
        Deposit best = null;
        float bestD = MineReach * Mathf.Max(1f, Balance.OreSize(3, state.Data.expedition) / 1.8f);
        foreach (var d in deposits)
        {
            if (!d.scanned) continue;
            float dd = Dist(probe.position, d.pos);
            if (dd < bestD)
            {
                bestD = dd;
                best = d;
            }
        }
        return best;
    }



    // 가만히 서서 길게 누르면 채굴된다. 화물칸이 차면 멈춘다.
    void UpdateMining(float dt)
    {
        // 걸어 다니면서도 채굴된다. 자원 옆을 벗어나면 진행도가 천천히 줄어든다.
        var target = TargetDeposit();
        if (target == null || !MineHeld)
        {
            if (target != null) target.progress = Mathf.Max(0, target.progress - dt * 0.5f);
            return;
        }

        if (state.CargoTotal >= state.CargoCap)
        {
            if (!cargoFullWarned) { Sfx.Play("cargo_full"); HbUiKit.HbAchievements.Add(AchFullCargo); }   // 가득 찬 순간 한 번만
            cargoFullWarned = true;
            HbCargoBlocked();   // 새 UI: 화물 패널이 튕긴다 (HbStaging.cs)
            ShowFeedback(HbCargoFullMsg(state.IsBaseBuilt(planetIndex)));   // "화물칸이 가득 찼습니다. 기지로 돌아가 F로 제출하세요" (키 이름은 HbInput.cs)
            return;
        }
        cargoFullWarned = false;

        // 단계가 뒤로 갈수록 광석이 단단해서 같은 채굴 속도라도 오래 걸린다
        hbDirectTarget = target;   // 새 UI: 직접 캐던 광물이 깨지는 순간만 '마지막 타격'으로 친다 (광역 채굴로 함께 캐진 것은 조용히)
        MineStep(target, dt);
        hbDirectTarget = null;
        // 광역 채굴 버프: 범위 안의 다른 광물도 함께 캐진다
        if (AreaBuffActive)
        {
            areaTargets.Clear();
            foreach (var d in deposits)
                if (d != target && d.scanned && d.t != null && Dist(probe.position, d.pos) <= state.AreaRadius) areaTargets.Add(d);   // 스캔하지 않은(보이지 않는) 광물은 캐지 않는다
            foreach (var d in areaTargets)
            {
                if (state.CargoTotal >= state.CargoCap) break;
                MineStep(d, dt);
            }
        }
    }

    void MineStep(Deposit target, float dt)
    {
        target.progress += dt * HazardMineMul / (state.MineTime * OreHardness[Mathf.Clamp(target.ore, 0, OreHardness.Length - 1)]
                                 * Balance.RunHardnessAt(state.Data.expedition));
        // 캘수록 광물이 조금씩 줄어든다 (진행이 눈에 보이게)
        if (target.revealT < 0f && target.t != null && !HbSquashing(target))   // 새 UI: 타격으로 찌그러지는 0.12초 동안은 건드리지 않는다
            target.t.localScale = target.baseScale * (1f - 0.35f * Mathf.Clamp01(target.progress));
        if (target.progress >= 1f) Harvest(target);
    }

    void Harvest(Deposit d)
    {
        // 채굴량: 회차 기본 양 × (1 + 채굴 팔) × 채집 증폭 %. 화물칸이 차서 남겨 둔 광물이면 남은 양만
        double amount = d.remain > 0 ? d.remain : state.DepositAmount;
        // 화물칸에 다 들어가지 않으면 들어가는 만큼만 싣고 나머지는 광물에 남긴다.
        // 화물칸 용량이 실제 상한이라 HUD에 용량을 넘긴 숫자가 보이지 않는다.
        // (화물·용량·채굴량은 모두 정수라 빈자리가 있으면 1 이상이다)
        double room = System.Math.Floor(state.CargoCap - state.CargoTotal);
        if (room >= 1 && room < amount) { HarvestPart(d, room, amount); return; }
        state.AddCargo(d.ore, amount);
        state.AddMined(d.ore, amount);

        // 채굴한 매장지는 사라졌다가 Balance.DepositRegrowSeconds초 뒤 같은 자리에 다시 자란다 (인크리멘탈)
        state.MarkHarvested(d.index);
        ScheduleRegrow(d.index);
        deposits.Remove(d);
        // 광물이 채굴자 쪽으로 빨려 드는 빛줄기 (0.35초)
        if (probe != null)
        {
            var sg = new GameObject("Suck");
            var slr = sg.AddComponent<LineRenderer>();
            slr.useWorldSpace = true;
            slr.positionCount = 2;
            slr.sharedMaterial = BeamMat;   // Flow 빛줄기 텍스처 (없으면 LineMat)
            slr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            slr.SetPosition(0, d.pos + Vector3.up * 0.5f);
            slr.SetPosition(1, probe.position + Vector3.up * 0.6f);
            slr.startWidth = 0.14f;
            slr.endWidth = 0.02f;
            Color sc = OreGlow[Mathf.Clamp(d.ore, 0, OreGlow.Length - 1)];
            slr.startColor = new Color(sc.r, sc.g, sc.b, 0.9f);
            slr.endColor = new Color(sc.r, sc.g, sc.b, 0f);
            Destroy(sg, 0.35f);
        }
        SpawnOreShatter(d);   // 매장지가 부서지는 연출 (모델을 지우기 전에 재질과 크기를 읽는다)
        if (d.t != null) Destroy(d.t.gameObject);
        SaveSoon();
        Sfx.Harvest(d.ore);
        // 새 UI: 광물 위의 "+N"과 화물칸으로 날아가는 아이콘이 알림 카드를 대신한다 (수치를 올린 뒤에 부른다, HbStaging.cs)
        if (!HbHarvested(d, amount)) ShowFeedback("+" + Balance.Format(amount) + " " + Balance.OreName[d.ore] + " (화물)");
    }

    // 화물칸에 들어가는 만큼만 캔다 (Harvest). 광물은 남은 양만큼 작아져 그 자리에 남고, 다음에 캐면 남은 양만 나온다.
    // 채굴 기록(사라졌다 다시 자람)에는 남기지 않는다: 다 캐야 사라진다
    void HarvestPart(Deposit d, double take, double whole)
    {
        state.AddCargo(d.ore, take);
        state.AddMined(d.ore, take);
        d.remain = whole - take;
        d.progress = 0f;
        // MineStep이 baseScale을 기준으로 크기를 줄이므로 기준 크기를 줄여 둔다 (남은 양이 적을수록 작게)
        float left = Mathf.Clamp01((float)(d.remain / System.Math.Max(1.0, whole)));
        d.baseScale *= Mathf.Lerp(0.6f, 1f, left);
        if (d.t != null && d.revealT < 0f) d.t.localScale = d.baseScale;
        SaveSoon();
        Sfx.Harvest(d.ore);
        string note = "화물칸이 가득 차 " + Balance.OreName[d.ore] + " " + Balance.Format(d.remain) + "개는 광물에 남겨 두었습니다";
        if (!HbHarvested(d, take)) note = "+" + Balance.Format(take) + " " + Balance.OreName[d.ore] + " (화물)  ·  " + note;
        ShowFeedback(note);
        GameLog.Write("화물칸 가득: " + Balance.OreName[d.ore] + " " + take + " 싣고 " + d.remain + " 남김");
    }
}
