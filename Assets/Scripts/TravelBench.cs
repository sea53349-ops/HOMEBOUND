using System;
using System.Collections;
using System.IO;
using UnityEngine;

// 행성 이동 멈춤 측정 (개발 빌드 전용). 실행 파일을 -travelbench 로 켜면 암석 → 얼음 → 크리스탈 → 용암 → 암석을 두 바퀴 돌고,
// 이동 장면 동안 100ms 넘는 프레임을 GameLog(Player.log)에 "[TRAVELBENCH]"로 적은 뒤 스스로 끈다. 세이브는 임시 폴더를 쓴다.
// -pathcheck를 더하면 도착한 행성마다 기지 귀환길 진단도 적는다 (ReturnPathCheck.cs)
//   Build\HOMEBOUND.exe -travelbench -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
public partial class GameManager
{
    static bool TravelBenchRequested() => Debug.isDebugBuild && !Application.isEditor && Array.IndexOf(Environment.GetCommandLineArgs(), "-travelbench") >= 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void TravelBenchPreBoot()
    {
        if (!TravelBenchRequested()) return;
        GameState.SaveDirOverride = Path.Combine(Application.temporaryCachePath, "travelbench_save");
        if (Directory.Exists(GameState.SaveDirOverride)) Directory.Delete(GameState.SaveDirOverride, true);
        Directory.CreateDirectory(GameState.SaveDirOverride);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void TravelBenchBoot()
    {
        if (!TravelBenchRequested() || Hb == null) return;
        Application.runInBackground = true;
        Hb.StartCoroutine(Hb.TravelBenchRun());
    }

    // 귀환 이륙·엔딩 시작 멈칫함 측정 (-travelbench -endbench): 1회차 귀환(지구 모델 읽기 → 이륙 → 지구 비행)과
    // 마지막 회차 엔딩 시작(미지의 행성 모델 읽기 → 이륙 → 비행 → 무대 시작 8초)을 돌리며 100ms 넘는 프레임과 메모리를 적는다
    IEnumerator EndBenchWatch(string tag, Func<bool> done, float maxTime)
    {
        int spikes = 0; float worst = 0f, t = 0f;
        yield return null;
        while (!done() && t < maxTime)
        {
            yield return null;
            float ms = Time.unscaledDeltaTime * 1000f;
            t += Time.unscaledDeltaTime;
            if (ms > 100f) { spikes++; GameLog.Write("[ENDBENCH] " + tag + " " + t.ToString("0.0") + "초 프레임 " + ms.ToString("0") + "ms"); }
            worst = Mathf.Max(worst, ms);
        }
        GameLog.Write("[ENDBENCH] " + tag + " 끝: " + t.ToString("0.0") + "초, 100ms 넘는 프레임 " + spikes + "개, 최악 " + worst.ToString("0") + "ms, 메모리 "
            + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20) + "MB");
    }
    IEnumerator EndBenchRun()
    {
        // 2회차 끝 상태: 강화는 회차 최대, 기지/탐사선 강화 6, 네 행성 모두 기지 (큰 기지·높은 단계 탐사선에서 재야 실제와 같다)
        var bd = state.Data;
        bd.expedition = 2;
        for (int i = 0; i < bd.levels.Length; i++)
            if (!Balance.IsRemoved(i) && i != (int)Balance.Up.BaseEvolve && i != (int)Balance.Up.Drone) bd.levels[i] = Balance.RunLevelCapFor(i, 2);
        bd.levels[(int)Balance.Up.BaseEvolve] = Balance.EvolveCapAt(2);
        for (int bp = 0; bp < Balance.Planets.Length; bp++) { state.AddCargo(0, Balance.BaseBuildCost * 1000); state.TryBuildBase(bp); }
        for (int i = 0; i < bd.cargo.Length; i++) bd.cargo[i] = 0;
        EnterPlanet(3);
        yield return new WaitForSeconds(4f);
        GameLog.Write("[ENDBENCH] 2회차 끝 상태: 탐사선 단계 " + state.ProbeTier + ", 기지 단계 " + state.VisualTier(3) + ", 시작 메모리 " + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20) + "MB");
        // 1) 1회차 귀환
        // 같은 귀환을 세 번 되풀이한다: 메모리가 번마다 늘면 새는 것이다
        bool fin = false;
        for (int rep = 1; rep <= 3; rep++)
        {
            ClearNova();
            fin = false;
            StartCoroutine(EndBenchWrap(EndingSequence(), () => fin = true));
            yield return EndBenchWatch("귀환 " + rep, () => fin, 90f);
            yield return new WaitForSeconds(1f);
            // 결과 창은 닫기만 한다 (CloseExpeditionScreen은 다음 회차로 넘겨 버린다: 같은 2회차 귀환을 되풀이해야 한다)
            expeditionOpen = false;
            if (expeditionPanel != null) expeditionPanel.SetActive(false);
            state.Data.expedition = 2;
            endingFlight = false; traveling = false;
            EnterPlanet(3); ClearFade();
            yield return new WaitForSeconds(3f);
            yield return Resources.UnloadUnusedAssets();
            System.GC.Collect();
            yield return null;
            GameLog.Write("[ENDBENCH] 귀환 " + rep + " 뒤 용암 행성으로 돌아와 정리한 메모리 " + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20) + "MB");
        }
        // 2) 마지막 회차 엔딩 시작
        state.Data.expedition = Balance.FinalExpedition; state.Data.finalSeen = false;
        if (expeditionOpen) CloseExpeditionScreen();
        state.Data.expedition = Balance.FinalExpedition; state.Data.finalSeen = false;
        endingFlight = false; traveling = false;
        EnterPlanet(3); ClearFade();
        yield return new WaitForSeconds(3f);
        ClearNova();
        StartCoroutine(EndingSequence());
        float until = -1f;
        yield return EndBenchWatch("엔딩", () =>
        {
            if (until < 0f && unknownRoot != null) until = Time.unscaledTime + 8f;
            return until > 0f && Time.unscaledTime > until;
        }, 120f);
    }
    IEnumerator EndBenchWrap(IEnumerator inner, Action after) { yield return inner; after(); }

    IEnumerator TravelBenchRun()
    {
        float waited = 0f;
        while (!worldReady && waited < 120f) { waited += Time.deltaTime; yield return null; }
        yield return new WaitForSeconds(3f);
        GameState.Slot = 1;
        state.ResetData();
        var d = state.Data;
        d.tutorialVer = 1; d.tutorialStep = TutorialDone;
        d.keyGuideShown = true; d.hopHintShown = true;
        ResetRunSession();
        EnterPlanet(0);
        StartGame();
        HbGameLoaded();
        UiShotsSettleForks();
        yield return new WaitForSeconds(3f);

        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-aimcheck") >= 0) { yield return AimCheckRun(); Application.Quit(); yield break; }
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-endbench") >= 0) { yield return EndBenchRun(); Application.Quit(); yield break; }

        int[] route = { 1, 2, 3, 0, 1, 2, 3, 0 };
        int spikes = 0;
        float worst = 0f;
        foreach (int p in route)
        {
            ClearNova();
            var run = StartCoroutine(TravelTo(p));
            yield return null;
            while (traveling)
            {
                yield return null;
                float ms = Time.unscaledDeltaTime * 1000f;
                if (ms > 100f) { spikes++; GameLog.Write("[TRAVELBENCH] → " + p + " 프레임 " + ms.ToString("0") + "ms"); }
                worst = Mathf.Max(worst, ms);
            }
            yield return new WaitForSeconds(2.5f);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-pathcheck") >= 0)
            {
                GameLog.Write("[PATHCHECK] " + ReturnPathReport(p));   // 기지 귀환길 진단 (ReturnPathCheck.cs)
                var dargs = Environment.GetCommandLineArgs();
                int di = Array.IndexOf(dargs, "-pathdump");
                if (di >= 0 && di + 1 < dargs.Length) ReturnPathDump(p, dargs[di + 1]);
                yield return null;   // 진단에 걸린 시간이 다음 이동의 첫 프레임으로 잡히지 않게
            }
        }
        GameLog.Write("[TRAVELBENCH] 끝: 이동 " + route.Length + "번, 100ms 넘는 프레임 " + spikes + "개, 최악 " + worst.ToString("0") + "ms");
        yield return new WaitForSeconds(0.5f);
        Application.Quit();
    }

    // 기지 조준 진단 (-travelbench -aimcheck, 7차 4번): 기지 단계 0~3을 세우고, 기지 둘레 8방향 × 제출 거리 안 여러 거리에서
    // 기지 가운데를 보는 수평 시선(봇처럼 기지 중심 + 2.2m를 보는 시선 포함)과 아래위 시선 중 기지에 맞는 비율을 적는다
    IEnumerator AimCheckRun()
    {
        var d = state.Data;
        d.baseBuilt[0] = true;
        Cursor.lockState = CursorLockMode.Locked;
        for (int tier = 0; tier <= 3; tier++)
        {
            d.levels[(int)Balance.Up.BaseEvolve] = tier;
            RefreshEvolveVisuals();
            yield return null; yield return null;
            var rs = baseRoot != null ? baseRoot.GetComponentsInChildren<Renderer>() : new Renderer[0];
            Bounds bb = rs.Length > 0 ? rs[0].bounds : new Bounds();
            foreach (var r in rs) bb.Encapsulate(r.bounds);
            int botHit = 0, botTotal = 0, pitchHit = 0, pitchTotal = 0, reachOk = 0, reachTotal = 0;
            var sb = new System.Text.StringBuilder();
            for (int a = 0; a < 8; a++)
            {
                float ang = a * 45f * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                for (float dist = BaseApproachR + 0.5f; dist <= BaseReach - 0.3f; dist += 1f)
                {
                    Vector3 pos = BaseOrigin + dir * dist;
                    if (Blocked(pos.x, pos.z)) continue;
                    probe.position = new Vector3(pos.x, SurfaceY(pos.x, pos.z) + 0.5f, pos.z);
                    Vector3 eye = probe.position + Vector3.up * EyeHeight;
                    Vector3 aimAt = BaseOrigin + Vector3.up * 2.2f;
                    yaw = Mathf.Atan2(BaseOrigin.x - eye.x, BaseOrigin.z - eye.z) * Mathf.Rad2Deg;
                    pitch = Mathf.Atan2(eye.y - aimAt.y, new Vector2(aimAt.x - eye.x, aimAt.z - eye.z).magnitude) * Mathf.Rad2Deg;
                    shakeT = 0f; camPunch = 0f;
                    UpdateCamera(); aimFrame = -1;
                    botTotal++; if (AimTarget() == 1) botHit++;
                    reachTotal++; if (BaseTargeted() && !AimingAtParked()) reachOk++;
                    for (float pt = -40f; pt <= 20f; pt += 5f)
                    {
                        pitch = pt; UpdateCamera(); aimFrame = -1;
                        pitchTotal++; if (AimTarget() == 1) pitchHit++;
                    }
                }
            }
            GameLog.Write("[AIMCHECK] 기지 단계 " + tier + ": 크기 " + bb.size.x.ToString("0.0") + "×" + bb.size.y.ToString("0.0") + "×" + bb.size.z.ToString("0.0")
                + "m, 제출 거리 " + BaseApproachR.ToString("0.0") + "~" + BaseReach.ToString("0.0") + "m, 봇 시선(중심+2.2m) 맞음 " + botHit + "/" + botTotal
                + ", 수직 시선 -40~+20도 맞음 " + pitchHit + "/" + pitchTotal + ", F로 기지 창이 열리는 자리 " + reachOk + "/" + reachTotal);
        }
    }
}
