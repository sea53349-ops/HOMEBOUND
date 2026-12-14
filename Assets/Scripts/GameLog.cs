using System;
using System.IO;
using UnityEngine;

// 종료·오류 기록: 예외, 종료 요청, 시작·종료 시각을 파일에 남긴다.
// 파일: %USERPROFILE%\AppData\LocalLow\DefaultCompany\HOMEBOUND\game_log.txt
// 30초마다 "살아 있음" 줄을 남긴다. 마지막 "살아 있음" 이후에 기록이 없으면, 그 무렵에 게임이 강제로 꺼진 것이다.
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
            Write("종료 요청 (wantsToQuit): " + reason + "\n" + Environment.StackTrace);
            return true;
        };
        Application.quitting += () => Write("종료 (Application.quitting)");
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Write("처리되지 않은 예외: " + e.ExceptionObject);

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

    static void OnLog(string msg, string stack, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
            Write("[" + type + "] " + msg + "\n" + stack);
    }

    public static void Write(string text)
    {
        if (path == null) return;
        try
        {
            // 동기 기록: 바로 파일에 써야 갑자기 꺼져도 마지막 줄이 남는다
            lock (gate)
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\n");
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
