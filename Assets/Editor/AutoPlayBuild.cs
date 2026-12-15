using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

// 배치모드 빌드
//   개발 빌드(기본): Unity.exe -batchmode -quit -projectPath ... -executeMethod AutoPlayBuild.Build -buildTarget Win64 -logFile ...
//   출시 빌드(요청 시에만): -executeMethod AutoPlayBuild.BuildRelease
//   세이브 호환 테스트: -executeMethod AutoPlayBuild.TestLegacySave
//   게임 규칙 테스트: -executeMethod AutoPlayBuild.TestRules
//   불러오기 경로 테스트: -executeMethod AutoPlayBuild.TestLoadPaths (Tools\run_tests.ps1이 셋 다 돌린다)
// 씬은 런타임에 만들어지므로 빈 씬 하나만 넣는다.
public static partial class AutoPlayBuild
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string OutputExe = "Build/HOMEBOUND.exe";
    // Unity가 Windows 빌드마다 만드는 심볼 백업 폴더: 출시 패키지에 넣으면 안 된다
    const string SymbolBackupDir = "Build/HOMEBOUND_BackUpThisFolder_ButDontShipItWithYourGame";

    // 기본 빌드 = 개발 빌드 (F10 오토플레이·디버그 로그 사용 가능)
    [MenuItem("HOMEBOUND/Build Windows (Development)")]
    public static void Build() => DoBuild(development: true);

    // 출시 빌드: 사용자가 요청할 때만 만든다. 오토플레이·스크린샷·관리자 모드 코드는 소스에서 삭제했다.
    [MenuItem("HOMEBOUND/Build Windows (Release)")]
    public static void BuildRelease() => DoBuild(development: false);

    // 실행 파일 아이콘: 노바 로고 (Art/AppIcon/nova_app_icon.png). 빌드할 때마다 설정해 둔다
    static void ApplyAppIcon()
    {
        const string iconPath = "Assets/Art/AppIcon/nova_app_icon.png";
        if (!File.Exists(iconPath)) { Debug.LogWarning("[AutoPlayBuild] 아이콘 파일이 없어 기본 아이콘을 씁니다: " + iconPath); return; }
        var imp = AssetImporter.GetAtPath(iconPath) as TextureImporter;
        if (imp != null && !imp.isReadable) { imp.isReadable = true; imp.SaveAndReimport(); }
        var src = AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath);
        if (src == null) { Debug.LogWarning("[AutoPlayBuild] 아이콘을 불러오지 못해 기본 아이콘을 씁니다"); return; }
        // Unity가 요구하는 크기(보통 8개)마다 한 장씩 만든다
        int[] sizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Application);
        var icons = new Texture2D[sizes.Length];
        for (int i = 0; i < sizes.Length; i++) icons[i] = ResizeIcon(src, sizes[i]);
        PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons, IconKind.Application);
    }

    // 상자 평균으로 정사각형 크기를 맞춘다 (그래픽 장치 없이 CPU에서 처리)
    static Texture2D ResizeIcon(Texture2D src, int size)
    {
        Color32[] px = src.GetPixels32();
        int sw = src.width, sh = src.height;
        var outPx = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            int y0 = y * sh / size, y1 = Math.Max(y0 + 1, (y + 1) * sh / size);
            for (int x = 0; x < size; x++)
            {
                int x0 = x * sw / size, x1 = Math.Max(x0 + 1, (x + 1) * sw / size);
                long r = 0, g = 0, b = 0, a = 0; int n = 0;
                for (int yy = y0; yy < y1; yy++)
                    for (int xx = x0; xx < x1; xx++)
                    {
                        Color32 c = px[yy * sw + xx];
                        r += c.r; g += c.g; b += c.b; a += c.a; n++;
                    }
                outPx[y * size + x] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
            }
        }
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        t.SetPixels32(outPx);
        t.Apply();
        return t;
    }

    static void DoBuild(bool development)
    {
        if (!File.Exists(ScenePath))
        {
            Directory.CreateDirectory("Assets/Scenes");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        ApplyAppIcon();
        int missing = IncludeShaders("Standard", "Skybox/Panoramic", "Sprites/Default",
                       "glTF/PbrMetallicRoughness", "glTF/PbrSpecularGlossiness", "glTF/Unlit",
                       "Legacy Shaders/Particles/Additive");   // 스캔 고리·빛 기둥이 쓰는 셰이더 (빌드에서 빠지면 색이 깨진다)
        if (missing > 0)
        {
            Debug.LogError("[AutoPlayBuild] 필수 셰이더 " + missing + "개가 없어 빌드를 중단합니다");
            EditorApplication.Exit(1);
            return;
        }

        var opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = OutputExe,
            target = BuildTarget.StandaloneWindows64,
            options = development ? BuildOptions.Development : BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        string kind = development ? "개발 빌드" : "출시 빌드";
        Debug.Log("[AutoPlayBuild] " + kind + " 결과: " + report.summary.result + " (" + report.summary.totalErrors + " errors)");
        if (report.summary.result != BuildResult.Succeeded)
        {
            EditorApplication.Exit(1);
            return;
        }

        if (!development) RemoveSymbolBackup();
    }

    static void RemoveSymbolBackup()
    {
        try
        {
            if (Directory.Exists(SymbolBackupDir))
            {
                Directory.Delete(SymbolBackupDir, true);
                Debug.Log("[AutoPlayBuild] 출시 패키지에서 심볼 백업 폴더 제거");
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[AutoPlayBuild] 심볼 백업 폴더 제거 실패: " + e.Message);
        }
    }

    // 코드에서 Shader.Find로 찾는 셰이더는 빌드에서 빠지므로 "항상 포함" 목록에 넣는다. 없는 셰이더 개수를 돌려준다.
    static int IncludeShaders(params string[] names)
    {
        int missing = 0;
        var gs = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("ProjectSettings/GraphicsSettings.asset");
        var so = new SerializedObject(gs);
        var arr = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (var n in names)
        {
            var sh = Shader.Find(n);
            if (sh == null) { Debug.LogError("[AutoPlayBuild] 셰이더 없음: " + n); missing++; continue; }
            bool has = false;
            for (int i = 0; i < arr.arraySize; i++)
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) has = true;
            if (has) continue;
            arr.InsertArrayElementAtIndex(arr.arraySize);
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
            Debug.Log("[AutoPlayBuild] 셰이더 포함: " + n);
        }
        so.ApplyModifiedProperties();
        AssetDatabase.SaveAssets();
        return missing;
    }

    // 구 세이브 호환 테스트: 새 필드가 없는 예전 형식 JSON을 읽어도 기본값이 채워지는지 확인한다.
    // 실행: -executeMethod AutoPlayBuild.TestLegacySave (실패하면 exit=1)
    public static void TestLegacySave()
    {
        bool ok = true;
        // 예전 세이브: 창고 일부만 있고 나머지 필드(levels, baseBuilt, harvested, scanned, endingSeen)는 없다
        var d = JsonUtility.FromJson<SaveData>("{\"warehouse\":[5,6,7,8]}");
        ok &= Check("창고 길이", d.warehouse.Length == Balance.OreName.Length);
        ok &= Check("창고 값 보존", d.warehouse[0] == 5);
        ok &= Check("levels 기본 길이", d.levels.Length == Balance.Upgrades.Length);
        ok &= Check("엔진 기본 레벨 1", d.levels[(int)Balance.Up.Engine] == 1);
        ok &= Check("스캐너 기본 레벨 1", d.levels[(int)Balance.Up.Scanner] == 1);
        ok &= Check("baseBuilt 길이", d.baseBuilt.Length == Balance.Planets.Length);
        ok &= Check("harvested 길이", d.harvested.Length == Balance.TotalDeposits);
        ok &= Check("scanned 길이", d.scanned.Length == Balance.TotalDeposits);
        ok &= Check("endingSeen 기본 false", d.endingSeen == false);

        // saveVersion이 없는 옛 세이브를 실제 불러오기(GameState.Load)로 읽으면 현재 버전으로 올라가고 새 필드는 기본값이다.
        // 임시 폴더(GameState.SaveDirOverride)에만 쓴다
        string prevDir = GameState.SaveDirOverride;
        int prevSlot = GameState.Slot;
        string dir = Path.Combine(Path.GetTempPath(), "hb_legacytest_" + System.Diagnostics.Process.GetCurrentProcess().Id + "_" + DateTime.Now.Ticks);
        try
        {
            Directory.CreateDirectory(dir);
            GameState.SaveDirOverride = dir;
            File.WriteAllText(GameState.SlotPath(1), "{\"warehouse\":[5,6,7,8],\"expedition\":2}");
            var lg = new GameState();
            lg.LoadSlot(1);
            ok &= Check("옛 세이브 불러오기: saveVersion = 현재(" + SaveData.CurrentVersion + ")", lg.Data.saveVersion == SaveData.CurrentVersion);
            ok &= Check("옛 세이브 불러오기: 회차 끝 화면 없음", lg.Data.runEndStep == 0);
            ok &= Check("옛 세이브 불러오기: 연구 칸 " + Balance.Perks.Length + "개", lg.Data.perks.Length == Balance.Perks.Length && Balance.Perks.Length == 5);
            ok &= Check("옛 세이브 불러오기: 창고 값 보존", lg.Data.warehouse[0] == 5 && lg.Data.expedition == 2);

            // 세이브 이관: 정밀 착륙 칸이 '긴 정박'(최대 6)이던 세이브(형식 2 전)는 최대(5)를 넘은 레벨만큼 항성 데이터를 돌려받는다
            int land = Balance.PerkLanding, landMax = Balance.Perks[land].maxLevel;
            double refund6 = Balance.PerkCost(land, landMax);   // Lv5 → Lv6 한 레벨 값
            File.WriteAllText(GameState.SlotPath(1), "{\"saveVersion\":1,\"expedition\":2,\"starData\":10,\"starDataTotal\":40,\"perks\":[0,0,0,0," + (landMax + 1) + "]}");
            var mg = new GameState(); mg.LoadSlot(1);
            ok &= Check("이관: 형식 1 · 정밀 착륙 Lv" + (landMax + 1) + " → Lv" + landMax + " + 항성 데이터 " + refund6 + " 환급",
                mg.Data.perks[land] == landMax && Math.Abs(mg.Data.starData - (10 + refund6)) < 1e-9 && mg.Data.starDataTotal == 40 && mg.Data.saveVersion == SaveData.CurrentVersion);
            File.WriteAllText(GameState.SlotPath(1), "{\"expedition\":2,\"starData\":0,\"perks\":[0,0,0,0," + (landMax + 3) + "]}");
            var mg0 = new GameState(); mg0.LoadSlot(1);
            double refund3 = 0; for (int l = landMax; l < landMax + 3; l++) refund3 += Balance.PerkCost(land, l);
            ok &= Check("이관: 형식 0(필드 없음)도 넘친 세 레벨 모두 환급", mg0.Data.perks[land] == landMax && Math.Abs(mg0.Data.starData - refund3) < 1e-9);
            File.WriteAllText(GameState.SlotPath(1), "{\"saveVersion\":1,\"starData\":7,\"perks\":[0,0,0,0," + landMax + "]}");
            var mgOk = new GameState(); mgOk.LoadSlot(1);
            ok &= Check("이관: 최대를 넘지 않았으면 환급 없음", mgOk.Data.perks[land] == landMax && mgOk.Data.starData == 7);
            File.WriteAllText(GameState.SlotPath(1), "{\"saveVersion\":2,\"starData\":7,\"perks\":[0,0,0,0," + (landMax + 1) + "]}");
            var mg2 = new GameState(); mg2.LoadSlot(1);
            ok &= Check("이관: 형식 2 세이브는 환급 없이 최대로만 자름", mg2.Data.perks[land] == landMax && mg2.Data.starData == 7);
        }
        catch (Exception e)
        {
            ok &= Check("옛 세이브 불러오기 중 예외: " + e.Message, false);
        }
        finally
        {
            GameState.FlushSaves();
            GameState.SaveDirOverride = prevDir;
            GameState.Slot = prevSlot;
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }

        Debug.Log("[AutoPlayBuild] 구 세이브 호환 테스트: " + (ok ? "통과" : "실패"));
        if (!ok) EditorApplication.Exit(1);
    }

    // 불러오기 경로 테스트: 임시 폴더(GameState.SaveDirOverride)에 세이브를 써 놓고 GameState.LoadSlot으로 읽는다.
    // 실제 세이브 폴더는 건드리지 않는다. 확인: .bak 복구, 둘 다 깨진 JSON(.corrupt 보관 후 새로 시작),
    // 옛 매장지 길이(680/780 → RemapDeposits), 기지/탐사선 강화 상한 축소와 일반 강화 최대 맞추기.
    // 실행: -executeMethod AutoPlayBuild.TestLoadPaths (실패하면 exit=1)
    [MenuItem("HOMEBOUND/Run Load Path Tests")]
    public static void TestLoadPaths()
    {
        bool ok = true;
        string prevDir = GameState.SaveDirOverride;
        int prevSlot = GameState.Slot;
        string dir = Path.Combine(Path.GetTempPath(), "hb_loadtest_" + System.Diagnostics.Process.GetCurrentProcess().Id + "_" + DateTime.Now.Ticks);
        try
        {
            Directory.CreateDirectory(dir);
            GameState.SaveDirOverride = dir;
            GameState.Slot = 1;
            string path = GameState.SlotPath(1);
            int evolve = (int)Balance.Up.BaseEvolve;

            // 1) 본 파일이 깨지면 직전 저장본(.bak)으로 복구한다. 저장은 실제 저장 경로(Save → 백그라운드 쓰기 → .bak 교체)를 쓴다
            var w = new GameState();
            w.ResetData();
            w.Data.warehouse[0] = 111;
            w.Save();
            GameState.FlushSaves();
            w.Data.warehouse[0] = 222;
            w.Save();
            GameState.FlushSaves();
            ok &= Check(".bak: 두 번 저장하면 직전 저장본이 생김", File.Exists(path) && File.Exists(path + ".bak"));
            File.WriteAllText(path, "{\"warehouse\":[1,2");   // 쓰다 만 JSON
            ok &= Check(".bak: 본 파일이 깨져도 칸에 세이브가 있다고 봄", GameState.SlotHasData(1));
            var b = new GameState();
            b.LoadSlot(1);
            ok &= Check(".bak: 본 파일이 깨지면 직전 저장본(111)으로 복구", b.Data.warehouse[0] == 111);

            // 2) 본 파일과 .bak이 모두 깨지면 본 파일을 .corrupt로 남기고 새로 시작한다
            const string broken = "this is not json {";
            File.WriteAllText(path, broken);
            File.WriteAllText(path + ".bak", "{\"levels\":[");
            var c = new GameState();
            c.LoadSlot(1);
            ok &= Check("깨진 JSON: .corrupt로 보관", File.Exists(path + ".corrupt") && File.ReadAllText(path + ".corrupt") == broken);
            ok &= Check("깨진 JSON: 새 세이브로 시작 (창고 0, 1회차, 표 길이 정상)", c.Data.warehouse[0] == 0 && c.Data.expedition == 1
                        && c.Data.levels.Length == Balance.Upgrades.Length && c.Data.harvested.Length == Balance.TotalDeposits);

            // 3) 옛 매장지 길이: 행성마다 기록을 새 번호로 옮겨 담는다 (GameState.OldDepositLayouts와 같은 표)
            ok &= CheckDepositRemap(path, new[] { 120, 160, 200, 200 });   // 처음 판 (합 680)
            ok &= CheckDepositRemap(path, new[] { 220, 160, 200, 200 });   // 암석 행성만 늘린 판 (합 780)

            // 4) 강화 상한 축소: 예전 세이브(회차마다 강화 4번, 최대 Lv12)의 기지/탐사선 강화를 이번 회차 최대로 줄인다
            var old = new GameState();
            old.ResetData();
            old.Data.expedition = 1;
            old.Data.levels[evolve] = 12;
            old.Data.runStartLevels = (int[])old.Data.levels.Clone();
            int fixedIdx = -1;
            for (int i = 0; i < Balance.Upgrades.Length; i++)
                if (i != evolve && !Balance.Upgrades[i].infinite) { fixedIdx = i; break; }
            if (fixedIdx >= 0) old.Data.levels[fixedIdx] = Balance.Upgrades[fixedIdx].maxLevel + 5;
            File.WriteAllText(path, JsonUtility.ToJson(old.Data));
            var cap = new GameState();
            cap.LoadSlot(1);
            int capNow = Balance.EvolveCapAt(1);
            ok &= Check("상한 축소: 기지/탐사선 강화 Lv12 → 1회차 최대 Lv" + capNow, cap.Data.levels[evolve] == capNow && cap.EvolveCap == capNow);
            ok &= Check("상한 축소: 회차 시작 레벨도 함께 줄임", cap.Data.runStartLevels != null && cap.Data.runStartLevels[evolve] <= cap.Data.levels[evolve]);
            if (fixedIdx >= 0)
                ok &= Check("상한 축소: 일반 강화(" + Balance.Upgrades[fixedIdx].name + ")는 최대 레벨로", cap.Data.levels[fixedIdx] == Balance.Upgrades[fixedIdx].maxLevel);
            else
                Debug.Log("[AutoPlayBuild] 참고: 무한이 아닌 일반 강화가 없어 최대 레벨 맞추기는 확인하지 않음");

            // 5) 회차 끝 재개 흐름: 회차를 끝낸 세이브를 runEndStep 1·2·3과 엔딩 뒤(finalSeen)로 저장하고 불러와 어디부터 다시 띄우는지 본다
            var re = new GameState();
            re.ResetData();
            re.Data.expedition = 1;
            re.Data.runSeconds = 900;
            re.CompleteExpedition();   // runEndStep = 1, 2회차
            ok &= Check("회차 끝: 끝낸 직후 runEndStep 1 · 2회차", re.Data.runEndStep == 1 && re.Data.expedition == 2 && re.Data.runEndRun == 1);
            var want = new[] { GameState.RunEndResume.None, GameState.RunEndResume.Summary, GameState.RunEndResume.Reward, GameState.RunEndResume.Research };
            for (int step = 0; step <= 3; step++)
            {
                re.Data.runEndStep = step;
                File.WriteAllText(path, JsonUtility.ToJson(re.Data));
                var rl = new GameState();
                rl.LoadSlot(1);
                ok &= Check("회차 끝 재개: runEndStep " + step + " → " + want[step], rl.Data.runEndStep == step && GameState.RunEndResumeOf(rl.Data) == want[step]
                    && rl.Data.expedition == 2 && rl.Data.runEndSeconds == 900 && !GameState.RunEndIsFinal(rl.Data));
            }
            re.Data.runEndStep = 9;   // 범위 밖 값은 불러올 때 0(없음)으로
            File.WriteAllText(path, JsonUtility.ToJson(re.Data));
            var rbad = new GameState(); rbad.LoadSlot(1);
            ok &= Check("회차 끝 재개: 범위 밖 단계는 없음으로", rbad.Data.runEndStep == 0 && GameState.RunEndResumeOf(rbad.Data) == GameState.RunEndResume.None);

            // 엔딩 뒤: 마지막 회차(FinalEnding)는 결과 창 없이 finalSeen과 회차 넘기기를 한 번에 저장한다 → 이어하기 때 기록 화면('귀향')부터
            var fe = new GameState();
            fe.ResetData();
            fe.Data.expedition = Balance.FinalExpedition;
            fe.Data.finalSeen = true;
            fe.CompleteExpedition();
            File.WriteAllText(path, JsonUtility.ToJson(fe.Data));
            var fl = new GameState(); fl.LoadSlot(1);
            ok &= Check("엔딩 뒤 이어하기: 기록 화면부터 · '귀향' · 무한 모드 회차", GameState.RunEndResumeOf(fl.Data) == GameState.RunEndResume.Summary
                && GameState.RunEndIsFinal(fl.Data) && fl.Data.finalSeen && fl.Data.expedition == Balance.FinalExpedition + 1 && fl.IsFreeRun);
            fl.Data.runEndStep = 0;   // 회차 끝 화면을 다 거친 뒤 저장 → 다음 이어하기는 바로 탐사
            File.WriteAllText(path, JsonUtility.ToJson(fl.Data));
            var fl2 = new GameState(); fl2.LoadSlot(1);
            ok &= Check("엔딩 뒤 이어하기: 화면을 다 거친 뒤에는 바로 탐사, 엔딩 기록 유지", GameState.RunEndResumeOf(fl2.Data) == GameState.RunEndResume.None && fl2.Data.finalSeen);

            // 갈림길 대기(ForkDue): 회차 끝 화면을 다 거친 새 회차를 저장·불러온 뒤에도 강화 1번째에 '나르는 방식'이 열린다
            var fd = new GameState();
            fd.ResetData();
            fd.Data.expedition = 2;
            fd.Data.runStartLevels = (int[])fd.Data.levels.Clone();
            File.WriteAllText(path, JsonUtility.ToJson(fd.Data));
            var fdl = new GameState(); fdl.LoadSlot(1);
            ok &= Check("갈림길 대기: 불러온 직후 강화 전에는 없음", fdl.ForkDue < 0);
            fdl.Data.levels[evolve]++;
            File.WriteAllText(path, JsonUtility.ToJson(fdl.Data));
            var fdl2 = new GameState(); fdl2.LoadSlot(1);
            ok &= Check("갈림길 대기: 강화 1번 한 세이브를 불러오면 '나르는 방식'", fdl2.ForkDue == Balance.ForkHaul);

            // 회차 보상 유물: 보상 카드(runEndStep 2)에서 유물을 고르고 저장 → 불러와도 유물이 남고 다시 받을 수 없다
            var rr = new GameState();
            rr.ResetData();
            rr.Data.expedition = 2;
            rr.Data.runEndStep = 2;
            rr.Data.runStartLevels = (int[])rr.Data.levels.Clone();
            rr.ApplyRelic(Balance.RelicEarlyFork);
            rr.Data.runEndStep = 3;
            File.WriteAllText(path, JsonUtility.ToJson(rr.Data));
            var rrl = new GameState(); rrl.LoadSlot(1);
            ok &= Check("유물 선견: 저장·불러오기 뒤에도 남고, 출발하자마자 '나르는 방식'", rrl.Data.relicRun == Balance.RelicEarlyFork + 1 && rrl.ForkDue == Balance.ForkHaul
                && GameState.RunEndResumeOf(rrl.Data) == GameState.RunEndResume.Research);
            rrl.ApplyRelic(Balance.RelicCargo);
            ok &= Check("유물: 불러온 뒤에도 한 회차에 하나", rrl.Data.relicRun == Balance.RelicEarlyFork + 1);
            var rc = new GameState();
            rc.ResetData();
            int cargoIdx = (int)Balance.Up.Cargo;
            int cargoLv = rc.Data.levels[cargoIdx];
            rc.ApplyRelic(Balance.RelicCargo);
            File.WriteAllText(path, JsonUtility.ToJson(rc.Data));
            var rcl = new GameState(); rcl.LoadSlot(1);
            ok &= Check("유물 확장 모듈: 화물칸 강화 +1이 저장·불러오기 뒤에도 남음", rcl.Data.levels[cargoIdx] == cargoLv + 1 && rcl.Data.relicRun == Balance.RelicCargo + 1);
        }
        catch (Exception e)
        {
            ok &= Check("불러오기 경로 테스트 중 예외: " + e.Message, false);
        }
        finally
        {
            GameState.FlushSaves();
            GameState.SaveDirOverride = prevDir;
            GameState.Slot = prevSlot;
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }   // 이 테스트가 만든 임시 폴더만 지운다
        }

        Debug.Log("[AutoPlayBuild] 불러오기 경로 테스트: " + (ok ? "통과" : "실패"));
        if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
    }

    // 옛 매장지 배치(행성별 개수 layout)로 저장한 기록이 새 번호(Balance.DepositOffset)로 옮겨지는지
    static bool CheckDepositRemap(string path, int[] layout)
    {
        int sum = 0;
        foreach (var n in layout) sum += n;
        bool ok = Check("옛 매장지 길이 " + sum + "는 지금 길이와 다름 (같으면 옮길 일이 없어 이 확인은 뜻이 없다)", sum != Balance.TotalDeposits);
        var d = new GameState();
        d.ResetData();
        d.Data.harvested = new bool[sum];
        d.Data.scanned = new bool[sum];
        int oldOff = 0, marks = 0;
        for (int p = 0; p < layout.Length && p < Balance.Planets.Length; p++)
        {
            d.Data.harvested[oldOff] = true;                       // 행성마다 첫 매장지
            d.Data.scanned[oldOff + layout[p] - 1] = true;         // 행성마다 마지막 매장지
            marks++;
            oldOff += layout[p];
        }
        File.WriteAllText(path, JsonUtility.ToJson(d.Data));
        var l = new GameState();
        l.LoadSlot(1);
        ok &= Check("옛 매장지 " + sum + ": 길이가 지금 매장지 수로", l.Data.harvested.Length == Balance.TotalDeposits && l.Data.scanned.Length == Balance.TotalDeposits);
        int hv = 0, sc = 0;
        foreach (var x in l.Data.harvested) if (x) hv++;
        foreach (var x in l.Data.scanned) if (x) sc++;
        bool placed = true;
        for (int p = 0; p < layout.Length && p < Balance.Planets.Length; p++)
        {
            placed &= l.Data.harvested[Balance.DepositOffset(p)];
            int last = layout[p] - 1;
            if (last < Balance.Planets[p].deposits) placed &= l.Data.scanned[Balance.DepositOffset(p) + last];
        }
        ok &= Check("옛 매장지 " + sum + ": 행성마다 첫·마지막 기록이 새 번호로 옮겨짐", placed && hv == marks && sc <= marks);
        return ok;
    }

    // 게임 규칙 테스트: Unity 오브젝트 없이 GameState만으로 핵심 규칙을 확인한다 (세이브 파일은 건드리지 않는다).
    // 실행: Tools/run_tests.ps1  또는  -executeMethod AutoPlayBuild.TestRules (실패하면 exit=1)
    [MenuItem("HOMEBOUND/Run Rule Tests")]
    public static void TestRules()
    {
        bool ok = true;
        int evolve = (int)Balance.Up.BaseEvolve, engine = (int)Balance.Up.Engine, scanner = (int)Balance.Up.Scanner;

        // 새 게임
        var g = new GameState();
        g.ResetData();
        ok &= Check("새 게임: 1단계에서 시작", g.CurrentStage == 0);
        ok &= Check("새 게임: 암석 행성만 열림", g.IsPlanetUnlocked(0) && !g.IsPlanetUnlocked(1));
        ok &= Check("새 게임: 연료 5% 미만", g.FuelProgress >= 0 && g.FuelProgress < 0.05);
        ok &= Check("새 게임: 귀환 조건 미달", !g.AllGoalsMet);

        // 기지 건설: 그 행성 광물이 화물에 BaseBuildCost개 있어야 한다
        ok &= Check("기지: 화물이 없으면 못 세움", !g.TryBuildBase(0));
        g.AddCargo(0, Balance.BaseBuildCost);
        ok &= Check("기지: 화물이 있으면 세움", g.TryBuildBase(0) && g.IsBaseBuilt(0) && g.Data.cargo[0] == 0);
        ok &= Check("기지: 두 번은 못 세움", !g.TryBuildBase(0));

        // 제출: 화물이 창고로 (정제 Lv0이면 그대로)
        g.AddCargo(0, 40);
        double got = g.Submit();
        ok &= Check("제출: 화물 40 → 창고 40", got == 40 && g.Data.warehouse[0] == 40 && g.CargoTotal == 0);

        // 구매: 광물이 모자라면 실패, 충분하면 비용만큼 줄고 레벨이 오른다
        g.Data.warehouse[0] = 0;
        ok &= Check("구매: 광물이 없으면 실패", !g.Buy(engine));
        double cost = g.Cost(engine);
        g.Data.warehouse[g.CostOre(engine)] = cost + 7;
        int before = g.Level(Balance.Up.Engine);
        ok &= Check("구매: 비용만큼 차감하고 레벨 +1", g.Buy(engine) && g.Level(Balance.Up.Engine) == before + 1 && g.Data.warehouse[0] == 7);
        for (int i = 0; i < Balance.Upgrades.Length; i++)
            for (int lv = 0; lv < 30; lv++)
                if (!(g.CostAt(i, lv) >= 1)) { ok &= Check("비용이 1 이상: " + Balance.Upgrades[i].name + " Lv" + lv, false); break; }

        // 강화 비용 광물 (Balance.CostOreFor, 2026-12-15 사용자 지정): 기지/탐사선 강화 1·4·7단계 파랑, 2·5·8단계 노랑, 3·6·9단계 보라 (10단계부터 같은 순환)
        {
            bool cyc = true;
            for (int step = 1; step <= 12; step++) cyc &= Balance.CostOreFor(evolve, step - 1) == (step - 1) % 3;
            ok &= Check("비용 광물: 기지 강화 1·4·7 파랑, 2·5·8 노랑, 3·6·9 보라", cyc
                        && Balance.CostOreFor(evolve, 0) == 0 && Balance.CostOreFor(evolve, 3) == 0 && Balance.CostOreFor(evolve, 6) == 0
                        && Balance.CostOreFor(evolve, 1) == 1 && Balance.CostOreFor(evolve, 4) == 1 && Balance.CostOreFor(evolve, 7) == 1
                        && Balance.CostOreFor(evolve, 2) == 2 && Balance.CostOreFor(evolve, 5) == 2 && Balance.CostOreFor(evolve, 8) == 2);
            // 일반 강화: 회차 구간(Lv9, Lv17)이 시작되면 다시 파랑, 구간 안에서는 광물 번호가 내려가지 않는다
            bool stair = true;
            for (int i = 0; i < Balance.Upgrades.Length; i++)
            {
                if (i == evolve || Balance.IsRemoved(i)) continue;
                for (int lv = 1; lv < 8; lv++) stair &= Balance.CostOreFor(i, lv) >= Balance.CostOreFor(i, lv - 1);
                for (int lv = 9; lv < 16; lv++) stair &= Balance.CostOreFor(i, lv) >= Balance.CostOreFor(i, lv - 1);
                stair &= Balance.CostOreFor(i, 8) == 0 && Balance.CostOreFor(i, 16) == 0 && Balance.CostOreFor(i, 7) == 3;
            }
            ok &= Check("비용 광물: 일반 강화는 구간마다 파랑 → 용암 계단, Lv9·Lv17에서 다시 파랑", stair);
            // 아직 못 가는 행성의 광물은 요구하지 않는다 (1회차 새 게임: 암석 행성만 열림 → 모두 파랑)
            var lk = new GameState();
            lk.ResetData();
            bool open = true;
            for (int i = 0; i < Balance.Upgrades.Length; i++)
            {
                for (int lv = 0; lv < 8; lv++) { lk.Data.levels[i] = lv; open &= lk.IsOreAvailable(lk.CostOre(i)); }
                lk.Data.levels[i] = 0;   // 기지 강화 레벨이 남아 행성이 열린 채로 다음 강화를 보지 않게
            }
            ok &= Check("비용 광물: 못 가는 행성의 광물을 요구하지 않음", open);
            // 대신 내는 아래 광물은 변환 비율만큼 비싸다 (엔진 Lv3 = 노랑 몫 → 파랑 ×3)
            var lk2 = new GameState();
            lk2.ResetData();
            lk2.Data.levels[engine] = 2;
            double blueCost = lk2.Cost(engine);
            lk2.Data.levels[evolve] = 1;   // 얼음 행성이 열리면 노랑으로
            ok &= Check("비용 광물: 잠긴 광물 대신 파랑이면 변환 비율만큼", lk2.CostOre(engine) == 1
                        && Math.Abs(blueCost - lk2.Cost(engine) * Balance.ConvertRatio) <= Balance.ConvertRatio);
        }

        // 채굴 도구: 채굴 팔 6레벨마다 다음 도구 (6·12·18·24)
        {
            bool tools = Balance.MiningTools.Length == 5;
            for (int k = 0; k < Balance.MiningTools.Length; k++)
                tools &= Balance.MiningTools[k].minLevel == 6 * k && Balance.MiningToolAt(6 * k) == k && (k == 0 || Balance.MiningToolAt(6 * k - 1) == k - 1);
            ok &= Check("채굴 도구: 6레벨마다 다음 단계, 마지막 Lv24", tools && Balance.MiningToolAt(99) == Balance.MiningTools.Length - 1
                        && Balance.Upgrades[(int)Balance.Up.Mining].maxLevel == Balance.MiningTools[Balance.MiningTools.Length - 1].minLevel);
        }

        // 시추 설비: 지금 서 있는 행성의 기지만, 그 행성 광물만 쌓는다
        {
            var d = new GameState();
            d.ResetData();
            d.Data.levels[(int)Balance.Up.Drill] = 1;
            for (int p = 0; p < Balance.Planets.Length; p++) d.Data.baseBuilt[p] = true;
            int ore = d.DrillTick(1, out double amt);
            bool only = ore == Balance.Planets[1].ore && amt > 0 && d.Data.warehouse[ore] == amt;
            for (int k = 0; k < d.Data.warehouse.Length; k++) if (k != ore) only &= d.Data.warehouse[k] == 0;
            int none = d.DrillTick(-1, out double amt2);   // 비행 중
            d.Data.baseBuilt[2] = false;
            int noBase = d.DrillTick(2, out double amt3);  // 기지 없는 행성
            ok &= Check("시추: 지금 행성 광물만 (다른 행성 기지는 쌓지 않음)", only && none < 0 && amt2 == 0 && noBase < 0 && amt3 == 0);
        }

        // 다음 기지/탐사선 강화: 다음 행성 해금 + 보상 1개
        g.Data.warehouse[g.CostOre(evolve)] = g.Cost(evolve);
        g.Data.forks = new int[Balance.ForkCount];
        ok &= Check("강화 Lv1: 얼음 행성 해금 + 보상 고르기 없음", g.Buy(evolve) && g.IsPlanetUnlocked(1) && !g.IsPlanetUnlocked(2) && g.Data.rewardPending == 0);
        ok &= Check("강화 1번째: 갈림길 '나르는 방식'이 열린다", g.ForkDue == Balance.ForkHaul);
        g.ChooseFork(Balance.ForkHaul, 1);
        ok &= Check("강화 1번째: 이어서 '스캔 방식'", g.ForkDue == Balance.ForkScan);
        g.ChooseFork(Balance.ForkScan, 1);
        ok &= Check("갈림길 고른 뒤: 강화 2번째 전에는 다음 갈림길 없음", g.ForkDue < 0 && g.ForksChosen == 2);

        // 갈림길 트리거는 하나: 이번 회차 기지/탐사선 강화 1·2·3번째 (단계 달성·재해로는 열리지 않는다. 무한 모드도 같다)
        {
            var fk = new GameState();
            fk.ResetData();
            int evo = (int)Balance.Up.BaseEvolve;
            fk.Data.runHazards = 3;
            fk.AddMined(0, fk.StageGoal(0));
            ok &= Check("갈림길 트리거: 강화 전에는 재해·단계 달성으로 열리지 않음", fk.ForkDue < 0);
            int[] want = { Balance.ForkHaul, Balance.ForkScan, Balance.ForkDig, Balance.ForkHazard, Balance.ForkEarn };
            int[] atLv = { 1, 1, 2, 2, 3 };
            bool seq = true;
            for (int i = 0; i < want.Length; i++)
            {
                fk.Data.levels[evo] = atLv[i];
                if (i > 0 && atLv[i] != atLv[i - 1]) seq &= fk.ForkDue == want[i];
                seq &= fk.ForkDue == want[i] && fk.ForkEvolveLevel(want[i]) == atLv[i];
                fk.ChooseFork(want[i], 1);
                if (i + 1 < want.Length && atLv[i + 1] != atLv[i]) seq &= fk.ForkDue < 0;   // 같은 강화 순번의 갈림길을 다 고르면 다음 강화까지 없다
            }
            ok &= Check("갈림길 트리거: 강화 1번째 나르는·스캔 → 2번째 캐는·재해 → 3번째 버는", seq && fk.ForksChosen == Balance.ForkCount && fk.ForkDue < 0);
            // 무한 모드: 회차 시작 레벨 + 1·2·3번째
            fk.Data.expedition = Balance.FinalExpedition + 1;
            fk.Data.levels[evo] = Balance.EvolveCapAt(fk.Data.expedition - 1);
            fk.Data.runStartLevels = (int[])fk.Data.levels.Clone();
            fk.Data.forks = new int[Balance.ForkCount];
            bool none = fk.ForkDue < 0;
            fk.Data.levels[evo]++;
            ok &= Check("갈림길 트리거: 무한 모드도 회차의 강화 1번째에 '나르는 방식'", none && fk.ForkDue == Balance.ForkHaul
                        && fk.ForkEvolveLevel(Balance.ForkHaul) == fk.Data.levels[evo]);
        }

        // 스캐너: 최대 레벨에서 대기시간이 정확히 최소에 닿는다 (그 위 레벨은 효과가 없으므로 없어야 한다)
        g.Data.forks = new int[Balance.ForkCount];   // 앞 테스트가 고른 '집중 스캔'이 대기시간을 줄이지 않게
        g.Data.levels[scanner] = Balance.Upgrades[scanner].maxLevel;
        ok &= Check("스캐너: 최대 레벨 = 대기시간 최소", Mathf.Approximately(g.ScanCooldown, 0.8f) && g.IsMaxed(scanner));
        g.Data.levels[scanner] = Balance.Upgrades[scanner].maxLevel - 1;
        ok &= Check("스캐너: 최대 바로 아래 레벨은 아직 효과가 남음", g.ScanCooldown > 0.8f);

        // 1단계 완료 조건: 기지 + 청색 결정 목표
        g.AddMined(0, g.StageGoal(0));
        ok &= Check("1단계: 기지 + 채굴 목표를 채우면 2단계", g.CurrentStage == 1);

        // 회차별 강화 최대: 강화 광물이 용암에 닿는 레벨까지 (1회차 Lv8)
        int collect = (int)Balance.Up.Collect;
        ok &= Check("강화 최대: 1회차 Lv8 (무한 강화 포함)", g.MaxLevelNow(collect) == 8 && g.MaxLevelNow(scanner) == 8 && g.EvolveCap == 3);
        g.Data.levels[collect] = 8;
        ok &= Check("강화 최대: Lv8이면 더 못 삼", g.IsMaxed(collect) && !g.CanBuy(collect));
        g.Data.levels[collect] = 0;

        // 귀환 조건: 강화 레벨 없이 광물(마지막은 용암 결정)과 기지 4곳만으로 끝난다
        var r = new GameState();
        r.ResetData();
        r.Data.levels[evolve] = 3;
        for (int p = 0; p < Balance.Planets.Length; p++) r.Data.baseBuilt[p] = true;
        for (int s = 0; s < Balance.Stages.Length; s++) if (Balance.Stages[s].ore >= 0) r.AddMined(Balance.Stages[s].ore, r.StageGoal(s));
        ok &= Check("귀환 조건: 강화 목표 없이 채굴로 끝", r.CurrentStage == Balance.Stages.Length && r.FuelProgress >= 0.999);

        // 귀환(프레스티지): 강화·기지·안내 기록은 남고 창고·채굴량은 초기화
        g.Data.droneHintShown = true;
        g.Data.tutorialStep = 6;
        g.Data.warehouse[1] = 123;
        int engLv = g.Level(Balance.Up.Engine);
        double gain = g.CompleteExpedition();
        ok &= Check("귀환: 2회차가 되고 항성 데이터 1 이상", g.Data.expedition == 2 && gain >= 1);
        ok &= Check("귀환: 강화 레벨 유지", g.Level(Balance.Up.Engine) == engLv);
        ok &= Check("귀환: 창고·채굴량 초기화", g.Data.warehouse[1] == 0 && g.Mined(0) == 0);
        ok &= Check("귀환: 기지 4곳 유지", g.BasesBuilt == Balance.Planets.Length);
        ok &= Check("귀환: 한 번 본 안내는 다시 띄우지 않음", g.Data.droneHintShown && g.Data.tutorialStep == 6);
        ok &= Check("귀환: 2회차 강화 최대가 늘어남", g.EvolveCap == Balance.EvolveCapByRun[1] && g.MaxLevelNow(collect) == 16);

        // 엔딩 뒤 자유 탐사: 엔딩 기록이 남고, 표를 넘은 회차는 목표·비용 배율이 계속 커진다
        g.Data.expedition = Balance.FinalExpedition;
        double goal4 = g.ExpScale, cost4 = g.CostExpScale;
        // 마지막 회차(FinalExpedition)는 표에서 자기 회차 칸의 배율을 쓴다 (회차 표가 더 길어도 된다: 남는 칸은 자유 탐사 초반이 쓴다)
        ok &= Check("마지막 회차: 표의 자기 회차 배율 그대로", goal4 == Balance.ExpeditionGoalMul[Mathf.Min(Balance.FinalExpedition, Balance.ExpeditionGoalMul.Length) - 1]);
        g.Data.finalSeen = true;
        g.CompleteExpedition();
        ok &= Check("자유 탐사: 5회차가 되고 엔딩 기록 유지", g.Data.expedition == Balance.FinalExpedition + 1 && g.Data.finalSeen && g.IsFreeRun);
        ok &= Check("자유 탐사: 목표·비용 배율이 마지막 회차보다 커짐", g.ExpScale > goal4 && g.CostExpScale > cost4);
        // 무한 모드에서도 기지/탐사선 강화를 회차마다 3번 더 살 수 있어야 갈림길 셋이 다시 뜬다 (예전에는 Lv9에서 멈췄다)
        ok &= Check("자유 탐사: 기지/탐사선 강화 최대 +3", g.EvolveCap == Balance.EvolveCapByRun[Balance.EvolveCapByRun.Length - 1] + Balance.EvolveFreeStep);
        double goalF = g.ExpScale, costF = g.CostExpScale;
        g.Data.expedition++;
        ok &= Check("자유 탐사: 다음 회차 목표·비용은 성장률만큼", Math.Abs(g.ExpScale / goalF - Balance.FreeRunGoalGrowth) < 1e-6
                    && Math.Abs(g.CostExpScale / costF - Balance.FreeRunCostGrowth) < 1e-6 && g.EvolveCap == Balance.EvolveCapAt(g.Data.expedition));
        g.Data.expedition--;

        // 환경 재해: 화물 손실은 비율만큼(올림), 빈 화물은 0. 출발 자동 보관은 정제 없이 그대로
        var h = new GameState();
        h.ResetData();
        h.AddCargo(0, 100); h.AddCargo(1, 5);
        ok &= Check("재해: 화물 10% 손실 (100 → 90, 5 → 4)", h.LoseCargo(Balance.MeteorCargoLoss) == 11 && h.Data.cargo[0] == 90 && h.Data.cargo[1] == 4);
        ok &= Check("재해: 화물 20% 손실 (90 → 72)", h.LoseCargo(Balance.EruptCargoLoss) == 19 && h.Data.cargo[0] == 72 && h.Data.cargo[1] == 3);
        h.Data.levels[(int)Balance.Up.Refine] = 3;
        double raw = h.BankCargoRaw();
        ok &= Check("자동 보관: 정제 없이 그대로 창고로", raw == 75 && h.Data.warehouse[0] == 72 && h.Data.warehouse[1] == 3 && h.CargoTotal == 0);
        ok &= Check("재해: 화물이 없으면 잃는 것도 없음", h.LoseCargo(0.2) == 0);
        h.AddCargo(0, 100);
        ok &= Check("제출: 기지에서는 정제 배율 적용", h.Submit() > 100);
        int nHaz = Balance.Planets.Length;
        ok &= Check("표: 재해 표 길이 = 행성 수", Balance.HazardNames.Length == nHaz && Balance.HazardTips.Length == nHaz
                                               && Balance.HazardWarnLines.Length == nHaz && Balance.HazardDuration.Length == nHaz);

        // 재해 회차 변주·안내 표 (재해 담당 요청)
        ok &= Check("재해 회차표 길이", Balance.HazardRunIntervalMul.Length == Balance.HazardRunRadiusMul.Length && Balance.HazardRunRadiusMul.Length == Balance.HazardRunRareDeposits.Length);
        ok &= Check("재해 회차 인덱스", Balance.HazardRunIndex(1) == 0 && Balance.HazardRunIndex(2) == 1 && Balance.HazardRunIndex(9) == Balance.HazardRunIntervalMul.Length - 1);
        ok &= Check("재해 안내 표 길이", Balance.HazardAvoid.Length == nHaz && Balance.HazardEffects.Length == nHaz);
        ok &= Check("번개 손실 < 유성 손실", Balance.BoltCargoLoss < Balance.MeteorCargoLoss);
        ok &= Check("회피 가장자리 > 1", Balance.ForkDodgeEdgeMul > 1f);

        // 세이브 버전·회차 끝 화면·갈림길 세 번째 카드·자동 전송·정밀 착륙 (메타 담당 요청)
        var m = new GameState();
        m.ResetData();
        ok &= Check("버전: 새 게임", m.Data.saveVersion == SaveData.CurrentVersion);
        ok &= Check("갈림길: 1회차 3번 불가", !TryFork(m, Balance.ForkHaul, 3));
        m.Data.forks[Balance.ForkHaul] = 1; m.Data.runSeconds = 90; m.Data.harmonyRunMask = 5;
        m.CompleteExpedition();
        ok &= Check("회차 끝: 미뤄 둔 화면", m.Data.runEndStep == 1 && m.Data.runEndRun == 1 && m.Data.runEndSeconds == 90 && m.Data.runEndForks[Balance.ForkHaul] == 1);
        ok &= Check("회차 끝: 조각 마스크 비움", m.Data.harmonyRunMask == 0);
        ok &= Check("갈림길: 2회차 3번 가능", TryFork(m, Balance.ForkHaul, 3));
        m.Data.forks[Balance.ForkHaul] = 3;   // 자동 전송은 '나르는 방식' 3번을 골랐을 때만 (GameState.AddCargo)
        m.Data.levels[(int)Balance.Up.Cargo] = 0;
        double mcap = m.CargoCap;
        m.AddCargo(0, mcap);
        ok &= Check("자동 전송: 가득 차면 일부(ForkAutoSendShare)가 창고로", m.CargoTotal < mcap && m.Data.warehouse[0] >= Math.Floor(mcap * Balance.ForkAutoSendShare));
        m.Data.forks[Balance.ForkHaul] = 0;
        ok &= Check("오프라인 보상 꺼짐", !Balance.OfflineRewardEnabled && m.OfflineSeconds == 0);
        ok &= Check("정밀 착륙: 기본 0곳", m.LandingReveal == 0);
        m.Data.perks[Balance.PerkLanding] = 5;
        ok &= Check("정밀 착륙: 최대 10곳, 더 못 삼", m.LandingReveal == 10 && !m.CanBuyPerk(Balance.PerkLanding));
        var j = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(m.Data));
        ok &= Check("세이브: 회차 끝 필드 왕복", j.runEndStep == 1 && j.runEndForks.Length == Balance.ForkCount);

        // 메타 재채점: 세 번째 카드·무한 모드 카드 돌리기·유물·회차 기록·만선 정제·폭풍 채굴
        {
            bool third = true;
            for (int k = 0; k < Balance.ForkCount; k++) third &= GameState.ForkOfferedAt(k, 1).Length == 2 && GameState.ForkOfferedAt(k, 2).Length == 3;
            ok &= Check("갈림길: 1회차 두 장, 2회차부터 다섯 갈림길 모두 세 장", third);
            int fr = Balance.FinalExpedition + 1;
            var a1 = GameState.ForkOfferedAt(Balance.ForkHaul, fr); var a2 = GameState.ForkOfferedAt(Balance.ForkHaul, fr + 1);
            ok &= Check("갈림길: 무한 모드는 두 장, 회차마다 세트가 바뀜", a1.Length == 2 && a2.Length == 2 && (a1[0] != a2[0] || a1[1] != a2[1]));
            var rr = new GameState();
            rr.ResetData();
            rr.Data.expedition = fr;
            int dropped = 6 - a1[0] - a1[1];
            ok &= Check("갈림길: 무한 모드에서 빠진 카드는 고를 수 없음", !TryFork(rr, Balance.ForkHaul, dropped) && TryFork(rr, Balance.ForkHaul, a1[0]));
            rr.ChooseFork(Balance.ForkHaul, a1[0]);
            ok &= Check("갈림길: 골라 본 카드가 남음", rr.ForkCardsSeenCount == 1);
            rr.Data.forks = new int[Balance.ForkCount];
            rr.Data.runStartLevels = (int[])rr.Data.levels.Clone();
            ok &= Check("유물 선견: 고르기 전에는 강화 전 갈림길 없음", rr.ForkDue < 0);
            rr.ApplyRelic(Balance.RelicEarlyFork);
            ok &= Check("유물 선견: 출발하자마자 나르는 방식", rr.ForkDue == Balance.ForkHaul && rr.ForkEvolveLevel(Balance.ForkHaul) == rr.RunStartEvolveLevel);
            int evo = (int)Balance.Up.BaseEvolve;
            var q = new GameState(); q.ResetData();
            double evoCost = q.Cost(evo);
            q.ApplyRelic(Balance.RelicFreeEvolve);
            ok &= Check("유물 보급 상자: 첫 강화 비용만큼 창고에", q.Data.warehouse[q.CostOre(evo)] >= evoCost && q.Buy(evo));
            q.ApplyRelic(Balance.RelicCargo);
            ok &= Check("유물: 한 회차에 하나", q.Data.relicRun == Balance.RelicFreeEvolve + 1);
            // 회차 기록: 이번 회차 조각 수, 지난 탐사 비교, 무한 모드 최단
            var w = new GameState(); w.ResetData();
            w.Data.runSeconds = 600; w.Data.harmonyRunMask = 0b1011;
            w.CompleteExpedition();
            w.Data.runSeconds = 500;
            w.CompleteExpedition();
            ok &= Check("기록: 이번 회차 조각 수·지난 탐사 시간", w.Data.runEndHarmony == 0 && w.Data.runEndPrevSeconds == 600 && w.Data.runEndSeconds == 500);
            w.Data.expedition = fr; w.Data.runSeconds = 400; w.CompleteExpedition();
            w.Data.runSeconds = 450; w.CompleteExpedition();
            ok &= Check("기록: 무한 모드 최단·횟수", w.Data.freeRuns == 2 && w.Data.freeBestSeconds == 400 && !w.Data.runEndFreeBest && w.Data.relicRun == 0);
            var h3 = new GameState(); h3.ResetData(); h3.Data.harmonyRunMask = 0b0110; h3.CompleteExpedition();
            ok &= Check("기록: 조각 수는 그 회차 몫", h3.Data.runEndHarmony == 2);
            // 만선 정제: 덜 찼으면 정제만, 가득이면 ×ForkFullSubmitMul
            var f = new GameState(); f.ResetData(); f.Data.expedition = 2;
            f.ChooseFork(Balance.ForkEarn, 3);
            double cap2 = f.CargoCap;
            f.Data.cargo[0] = Math.Floor(cap2 * 0.5);
            double half = f.Submit();
            f.Data.cargo[0] = cap2;
            double full = f.Submit();
            ok &= Check("만선 정제: 가득 찬 제출만 배율", Math.Abs(half - Math.Round(Math.Floor(cap2 * 0.5) * f.RefineMultiplier)) < 1.5 && full >= Math.Round(cap2 * f.RefineMultiplier * Balance.ForkFullSubmitMul) - 1);
            // 폭풍 채굴: 재해 중에만 채굴량이 늘고, 잃는 화물은 늘어난다
            var st = new GameState(); st.ResetData(); st.Data.expedition = 2;
            st.ChooseFork(Balance.ForkHazard, 3);
            double calm = st.DepositAmount; st.HazardActive = true; double storm = st.DepositAmount;
            st.Data.cargo[0] = 100;
            ok &= Check("폭풍 채굴: 재해 중 채굴량 증가, 손실 증가", storm > calm && st.LoseCargo(0.10) == Math.Ceiling(100 * 0.10 * Balance.ForkStormLossMul - 1e-9));
        }

        // 표 길이가 서로 맞는지 (하나만 고치면 실행 중에 범위 오류가 난다)
        ok &= Check("표: 광물 수 = 행성 수 = 광물 모델 수", Balance.OreName.Length == Balance.Planets.Length && Balance.OreModel.Length == Balance.OreName.Length);
        ok &= Check("표: 기지·탐사선 단계 수가 같음", Balance.BaseTiers.Length == Balance.ProbeTiers.Length);
        ok &= Check("표: 보상 번호 상수가 범위 안", Balance.RewardStarData < Balance.Rewards.Length && Balance.RewardMineSpeed < Balance.Rewards.Length);
        ok &= Check("표: 업그레이드 수 = Up 열거형 수", Balance.Upgrades.Length == System.Enum.GetValues(typeof(Balance.Up)).Length);
        ok &= Check("숫자 표기: 480 / 1.2K / 12.3K (한 규칙)", Balance.Format(480) == "480" && Balance.Format(1200) == "1.2K" && Balance.Format(12345) == "12.3K" && Balance.Format(2430) == HbUiKit.HbUI.Num(2430));
        ok &= Check("비율 표기: ×6.5 / ×1.3 / ×2", Balance.Ratio(130.0 / 20.0) == "6.5" && Balance.Ratio(1.3) == "1.3" && Balance.Ratio(2.0) == "2");

        // 분야별 테스트 (각 분야 담당이 자기 파일에 채운다: Assets/Editor/AutoPlayTests_*.cs)
        ok &= TestsNarrative();
        ok &= TestsMeta();
        ok &= TestsTech();
        ok &= TestsHazard();
        ok &= TestsUi();
        ok &= TestsBalance();

        Debug.Log("[AutoPlayBuild] 게임 규칙 테스트: " + (ok ? "통과" : "실패"));
        if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
    }

    // 갈림길을 골라 보고 그대로 들어갔는지 본 뒤 되돌린다
    static bool TryFork(GameState g, int k, int c)
    {
        g.ChooseFork(k, c);
        bool r = g.Fork(k) == c;
        g.Data.forks[k] = 0;
        return r;
    }

    static bool Check(string what, bool pass)
    {
        Debug.Log("[AutoPlayBuild]   " + (pass ? "OK   " : "FAIL ") + what);
        return pass;
    }
}
