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
}
