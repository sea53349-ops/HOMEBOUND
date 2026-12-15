using System;
using System.Collections;
using System.IO;
using UnityEngine;

// 이펙트 검수용 짧은 영상 (개발 빌드 전용). -uishots -fxclip 으로 켜면 스캔 → 빛 기둥 → 채굴 타격·깨짐 → 운석 경고·낙하 → 피격 → 강화 빛기둥을
// 차례로 일으키며 매 프레임을 Screenshots\fxclip\f0000.png …로 찍고 스스로 끝낸다. 시간은 Time.captureFramerate로 고정해 찍는 속도와 무관하게 고르게 흐른다.
//   Build\HOMEBOUND.exe -uishots -fxclip -screen-width 1280 -screen-height 720 -screen-fullscreen 0
//   그 뒤 Tools/make_fx_clip.py 가 프레임을 mp4로 묶는다.
public partial class GameManager
{
    const int FxClipFps = 24;
    int fxFrame;

    static bool FxClipRequested() => Array.IndexOf(Environment.GetCommandLineArgs(), "-fxclip") >= 0;

    // seconds초 동안 매 프레임을 찍는다
    IEnumerator FxRec(float seconds)
    {
        int n = Mathf.RoundToInt(seconds * FxClipFps);
        for (int i = 0; i < n; i++)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(uiShotDir, "f" + fxFrame.ToString("0000") + ".png"));
            fxFrame++;
            yield return null;
        }
    }

    IEnumerator FxClipRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(2f);
        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = 6;
        d.keyGuideShown = true; d.hopHintShown = true;
        for (int k = 0; k < d.hazardSeen.Length; k++) d.hazardSeen[k] = true;   // 첫 재해 소개 띠는 빼고 이펙트만 본다
        state.AddCargo(0, Balance.BaseBuildCost);
        state.TryBuildBase(0);
        for (int i = 0; i < d.cargo.Length; i++) d.cargo[i] = 0;
        d.levels[(int)Balance.Up.Mining] = 4;
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        yield return new WaitForSeconds(3f);
        ClearNova();
        hazardPhase = HazardPhase.Idle; hazardWait = 9999f;

        // 기지에서 조금 떨어진 곳, 광물이 모인 쪽을 본다
        Deposit near = null;
        float best = float.MaxValue;
        foreach (var dep in deposits)
        {
            if (dep.t == null) continue;
            float dist = Dist(dep.pos, probe.position);
            if (dist > 6f && dist < best) { best = dist; near = dep; }
        }
        if (near != null)
        {
            Vector3 side = probe.position - near.pos; side.y = 0f;
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
            Vector3 stand = near.pos + side * 5f;
            probe.position = new Vector3(stand.x, SurfaceY(stand.x, stand.z) + 0.5f, stand.z);
            UiShotsFace(near.pos + Vector3.up * 0.4f);
        }
        yield return new WaitForSeconds(0.5f);
        Time.captureFramerate = FxClipFps;

        // 1) 스캔 파동 → 광물이 솟고 빛 기둥이 선다 (약 3초)
        float r = state.ScanRadius;
        scanActive = true; scanT = 0f; scanOrigin = probe.position; scanRadiusMax = r; scanFound = 0;
        SpawnPing(probe.position, r);
        Sfx.Play("scan_fire");
        if (UseNewUi) HbUiKit.HomeboundUiBridge.OnScanFired();
        yield return FxRec(3.2f);

        // 2) 가까이 다가가 채굴: 타격 불꽃 → 깨짐·빛 조각 → 수집 빛 (약 3초)
        if (near != null)
        {
            if (!near.scanned) { near.scanned = true; state.MarkScanned(near.index); ShowDeposit(near, true); }
            near.revealT = -1f;
            Vector3 side = probe.position - near.pos; side.y = 0f;
            side = side.sqrMagnitude > 0.01f ? side.normalized : Vector3.right;
            Vector3 stand = near.pos + side * 2.2f;
            probe.position = new Vector3(stand.x, SurfaceY(stand.x, stand.z) + 0.5f, stand.z);
            UiShotsFace(near.pos + Vector3.up * 0.4f);
            uiShotForceMine = true;
        }
        yield return FxRec(3.0f);
        uiShotForceMine = false;

        // 3) 운석 경고 고리 → 낙하·폭발 → 맞은 순간 붉은 테두리 (약 5초)
        Vector3 fwd = cam != null ? cam.transform.forward : Vector3.forward; fwd.y = 0f; fwd.Normalize();
        hazardPhase = HazardPhase.Active; hazardT = 6f;
        for (int i = 0; i < 3; i++)
        {
            Vector3 at = probe.position + fwd * (7f + 4f * i) + Vector3.Cross(Vector3.up, fwd) * (i - 1) * 4f;
            at.y = SurfaceY(at.x, at.z);
            SpawnStrike(at, false);
        }
        yield return FxRec(2.6f);
        HazardHitFx(true);
        yield return FxRec(1.6f);
        ResetHazard();
        hazardWait = 9999f;

        // 4) 기지/탐사선 강화: 빛 폭발·빛 기둥 (약 2.5초)
        probe.position = new Vector3(LandingX + 10f, SurfaceY(LandingX + 10f, 4f) + 0.5f, 4f);
        UiShotsFace(BaseOrigin + Vector3.up * 2f);
        yield return null;
        EvolveBurst(14);
        SpawnPing(BaseOrigin, BaseMaxR(planetIndex) * 0.8f);
        EvolvePillarFx();
        yield return FxRec(2.5f);

        Time.captureFramerate = 0;
        GameLog.Write("이펙트 영상 프레임: " + fxFrame);
        yield return new WaitForSeconds(1f);
        Application.Quit();
    }
}
