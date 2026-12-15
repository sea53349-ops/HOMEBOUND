using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// 종료·오류 기록: 예외, 종료 요청, 시작·종료 시각을 파일에 남긴다.
// 파일: %USERPROFILE%\AppData\LocalLow\DefaultCompany\HOMEBOUND\game_log.txt
// 30초마다 "살아 있음" 줄을 남긴다. 마지막 "살아 있음" 이후에 기록이 없으면, 그 무렵에 게임이 강제로 꺼진 것이다.
// 같은 오류는 RepeatFull번까지만 전체(스택 포함)를 남기고, 그 뒤로는 RepeatSummaryEvery번마다 한 줄 요약만 남긴다.
// 1초에 MaxWritesPerSec줄을 넘는 기록은 버리고, 다음에 쓸 때 버린 줄 수를 함께 적는다 (매 프레임 오류가 나도 디스크가 막히지 않게).
public static class GameLog
{
    // 게임 안에서 종료를 요청할 때 미리 적는 사유 (없으면 외부 종료 요청으로 기록)
    public static string QuitReason;
    static string path;
    static readonly object gate = new object();
    const long MaxBytes = 1024 * 1024;   // 1MB를 넘으면 이전 기록을 game_log.old.txt로 넘긴다

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        path = Path.Combine(Application.persistentDataPath, "game_log.txt");
        RotateIfLarge();
        Write("=== 게임 시작 (Unity " + Application.unityVersion + ") ===");

        Application.logMessageReceived += OnLog;
        Application.wantsToQuit += () =>
        {
            // 게임 안의 종료 경로(버튼, 오토플레이)는 사유를 미리 남긴다. 비어 있으면 게임 밖(창 닫기·Alt+F4·외부 종료 명령)에서 온 요청이다.
            string reason = QuitReason ?? "게임 밖 종료 요청 (창 닫기 X, Alt+F4, 외부 프로그램의 종료 명령)";
            WriteForced("종료 요청 (wantsToQuit): " + reason + "\n" + Environment.StackTrace);
            return true;
        };
        Application.quitting += () => { WriteRepeatTotals(); WriteForced("종료 (Application.quitting)"); };
        AppDomain.CurrentDomain.UnhandledException += (s, e) => WriteForced("처리되지 않은 예외: " + e.ExceptionObject);

        // '살아 있음' 줄은 강제 종료 시점을 찾는 진단용이라 개발 빌드에서만 남긴다 (출시 빌드는 30초마다 디스크에 쓰지 않는다)
        if (!Debug.isDebugBuild && !Application.isEditor) return;
        var go = new GameObject("GameLogHeartbeat");
        go.hideFlags = HideFlags.HideAndDontSave;
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<Heartbeat>();
    }

    class Heartbeat : MonoBehaviour
    {
        float t;
        void Update()
        {
            t += Time.unscaledDeltaTime;
            if (t >= 30f)
            {
                t = 0f;
                Write("살아 있음 (30초 간격)");
            }
        }
    }

    // 같은 오류 반복 줄이기
    const int RepeatFull = 5;              // 같은 오류는 이 횟수까지 전체(스택 포함)를 남긴다
    const int RepeatSummaryEvery = 100;    // 그 뒤로는 이 횟수마다 한 줄 요약만 남긴다
    const int RepeatKeysMax = 256;         // 기억해 둘 서로 다른 오류 수 (넘으면 비우고 다시 센다)
    static readonly Dictionary<string, int> repeatCount = new Dictionary<string, int>();

    // 초당 쓰기 제한
    const int MaxWritesPerSec = 20;
    static int rateWindowStart;            // 지금 1초 구간이 시작된 시각 (Environment.TickCount, ms)
    static int rateWritten;                // 이번 구간에 쓴 줄 수
    static int rateDropped;                // 제한에 걸려 버린 줄 수 (다음에 쓸 때 함께 적는다)

    static void OnLog(string msg, string stack, LogType type)
    {
        if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
        string key = type + ":" + (msg != null && msg.Length > 300 ? msg.Substring(0, 300) : msg);   // 아주 긴 오류문은 앞부분으로만 센다
        int n;
        lock (gate)
        {
            if (!repeatCount.TryGetValue(key, out n) && repeatCount.Count >= RepeatKeysMax) repeatCount.Clear();
            n++;
            repeatCount[key] = n;
        }
        if (n <= RepeatFull) Write("[" + type + "] " + msg + "\n" + stack);
        else if (n == RepeatFull + 1) Write("[" + type + "] (같은 오류 " + RepeatFull + "번 넘음: 이제 " + RepeatSummaryEvery + "번마다 요약만 남김) " + msg);
        else if (n % RepeatSummaryEvery == 0) Write("[" + type + "] (같은 오류 " + n + "번째) " + msg);
    }

    // 끝날 때: 요약만 남긴 오류가 모두 몇 번 났는지 적는다
    static void WriteRepeatTotals()
    {
        var lines = new List<string>();
        lock (gate)
            foreach (var kv in repeatCount)
                if (kv.Value > RepeatFull) lines.Add("반복된 오류 합계 " + kv.Value + "번: " + kv.Key);
        foreach (var l in lines) WriteForced(l);
    }

    public static void Write(string text) => Append(text, false);

    // 종료·처리되지 않은 예외처럼 꼭 남겨야 하는 줄: 초당 제한을 받지 않는다
    static void WriteForced(string text) => Append(text, true);

    static void Append(string text, bool force)
    {
        if (path == null) return;
        try
        {
            lock (gate)
            {
                int now = Environment.TickCount;
                if (unchecked(now - rateWindowStart) >= 1000 || unchecked(now - rateWindowStart) < 0) { rateWindowStart = now; rateWritten = 0; }
                if (!force && rateWritten >= MaxWritesPerSec) { rateDropped++; return; }
                rateWritten++;
                string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                if (rateDropped > 0)
                {
                    text = "(기록이 몰려 " + rateDropped + "줄을 건너뜀) " + text;
                    rateDropped = 0;
                }
                // 동기 기록: 바로 파일에 써야 갑자기 꺼져도 마지막 줄이 남는다
                File.AppendAllText(path, stamp + "  " + text + "\n");
            }
        }
        catch { }
    }

    static void RotateIfLarge()
    {
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
            {
                File.Copy(path, Path.Combine(Path.GetDirectoryName(path), "game_log.old.txt"), true);
                File.Delete(path);
            }
        }
        catch { }
    }
}
