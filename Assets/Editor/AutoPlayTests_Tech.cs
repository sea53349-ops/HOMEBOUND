using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

// 기술·QA 테스트. Tools/run_tests.ps1 → AutoPlayBuild.TestRules에서 부른다. 이 파일은 Tech 분야 담당만 고친다.
//  1) NovaSayFirst: 말하는 중에 줄로 들어가도 부른 쪽이 준 hold를 지킨다 (Story.cs, GameManager.Hud.cs NovaFirstHoldTick)
//  2) 떠난 행성의 지표 텍스처 캐시 해제 (GameManager.Terrain.cs ReleaseGroundTextures → GroundSurface.cs ReleaseGroundCache)
//  3) 회차 끝 재개 단계: 실제 저장 경로(GameState.Save)로 단계마다 저장·불러오기, .bak 복구 때 보상을 건너뛰지 않음,
//     runEndStep이 없는 옛 세이브·음수 값, 무한 모드 회차 끝은 '귀향'이 아님
// GameManager의 private 멤버는 리플렉션으로 부른다. 플레이 모드가 아니라 Awake·UI 생성은 돌지 않는다 (빈 GameManager 하나만 만든다)
public static partial class AutoPlayBuild
{
    static bool TestsTech()
    {
        bool ok = true;
        ok &= TechNovaFirstHold();
        ok &= TechGroundRelease();
        ok &= TechRunEndResume();
        return ok;
    }

    const BindingFlags TechInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    static FieldInfo TechField(string name)
    {
        var f = typeof(GameManager).GetField(name, TechInst);
        if (f == null) throw new MissingFieldException("GameManager." + name);
        return f;
    }

    static object TechCall(GameManager gm, string name, params object[] args)
    {
        var m = typeof(GameManager).GetMethod(name, TechInst);
        if (m == null) throw new MissingMethodException("GameManager." + name);
        return m.Invoke(gm, args);
    }

    static GameManager TechMakeGm(out GameObject go)
    {
        go = new GameObject("hb_tech_test") { hideFlags = HideFlags.HideAndDontSave };
        return go.AddComponent<GameManager>();
    }

    // UpdateNova가 줄에서 대사를 꺼내 띄우는 것처럼 흉내 낸다 (ShowNovaLine은 UI·소리를 만들어서 부르지 않는다: novaCur·novaHold만 같게 둔다)
    static string TechNovaShowNext(GameManager gm, Queue<string> q)
    {
        string line = q.Dequeue();
        TechField("novaCur").SetValue(gm, line);
        TechField("novaT").SetValue(gm, 0f);
        TechField("novaHold").SetValue(gm, 3.4f);   // UpdateNova가 줄에서 꺼낸 대사에 주는 값
        TechCall(gm, "NovaFirstHoldTick");          // 다음 프레임 Update 맨 앞
        return line;
    }

    static bool TechNovaFirstHold()
    {
        bool ok = true;
        GameObject go = null;
        try
        {
            var gm = TechMakeGm(out go);
            var q = (Queue<string>)TechField("novaQueue").GetValue(gm);
            var hold = TechField("novaHold");

            // 말하는 중: 갈림길 반응(3.5초)이 지금 대사 다음, 기다리던 대사 앞에 들어간다
            TechField("novaCur").SetValue(gm, "지금 말하는 대사");
            q.Enqueue("기다리던 대사");
            TechCall(gm, "NovaSayFirst", "갈림길 반응", 3.5f);
            ok &= Check("노바 먼저 말하기: 줄 순서 (반응 → 기다리던 대사)", q.Count == 2 && q.Peek() == "갈림길 반응");
            string a = TechNovaShowNext(gm, q);
            ok &= Check("노바 먼저 말하기: 줄로 들어가도 hold 3.5초를 지킴", a == "갈림길 반응" && Mathf.Approximately((float)hold.GetValue(gm), 3.5f));
            string b = TechNovaShowNext(gm, q);
            ok &= Check("노바 먼저 말하기: 뒤로 밀린 대사는 원래대로 3.4초", b == "기다리던 대사" && Mathf.Approximately((float)hold.GetValue(gm), 3.4f));

            // 나눈 대사: 첫 조각만 hold, 나머지 조각은 3.4초 (NovaSayNow와 같은 규칙)
            TechCall(gm, "NovaSayFirst", "첫 조각\u2029둘째 조각", 5f);
            string c = TechNovaShowNext(gm, q);
            bool firstOk = c == "첫 조각" && Mathf.Approximately((float)hold.GetValue(gm), 5f);
            string d = TechNovaShowNext(gm, q);
            ok &= Check("노바 먼저 말하기: 나눈 대사는 첫 조각만 hold", firstOk && d == "둘째 조각" && Mathf.Approximately((float)hold.GetValue(gm), 3.4f));

            // 줄을 비우면(ClearNova·컷신) 맡긴 hold는 버린다: 나중에 다른 대사에 붙지 않는다
            TechCall(gm, "NovaSayFirst", "사라질 대사", 9f);
            q.Clear();
            TechField("novaCur").SetValue(gm, null);
            TechCall(gm, "NovaFirstHoldTick");
            ok &= Check("노바 먼저 말하기: 줄이 비면 맡긴 hold를 버림", TechField("novaFirstRef").GetValue(gm) == null);
        }
        catch (Exception e)
        {
            ok &= Check("노바 먼저 말하기 테스트 중 예외: " + (e.InnerException ?? e).Message, false);
        }
        finally
        {
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }
        return ok;
    }

    // 지우는 일은 ReleaseGroundCache(GroundSurface.cs)가 Destroy로 한다. 에디터 테스트(플레이 모드 아님)에서는 Destroy를 부를 수 없어
    // 텍스처 자리를 비워(null) 넣고 캐시에서 어떤 행성이 빠지는지만 본다 (Destroy 자체는 플레이에서만 확인된다)
    static bool TechGroundRelease()
    {
        bool ok = true;
        GameObject go = null;
        try
        {
            var gm = TechMakeGm(out go);
            var tex = (Dictionary<string, (Texture2D, Texture2D)>)TechField("groundTex").GetValue(gm);
            var nrm = (Dictionary<string, Texture2D>)TechField("groundNormal").GetValue(gm);
            var keys = new List<string>();
            foreach (var def in Balance.Planets)
                if (!string.IsNullOrEmpty(def.mapFile) && !keys.Contains(def.mapFile)) keys.Add(def.mapFile);
            ok &= Check("지표 텍스처 해제 준비: 지표 그림이 다른 행성 2곳 이상", keys.Count >= 2);
            foreach (var k in keys) { tex[k] = (null, null); nrm[k] = null; }   // 행성을 모두 다녀온 상태

            string here = keys[1];
            TechCall(gm, "ReleaseGroundTextures", here);   // 두 번째 행성에 도착
            ok &= Check("지표 텍스처 해제: 떠난 행성 캐시는 모두 빠지고 지금 행성만 남음 (바탕·디테일·요철 지도)",
                tex.Count == 1 && tex.ContainsKey(here) && nrm.Count == 1 && nrm.ContainsKey(here));

            TechCall(gm, "ReleaseGroundTextures", here);   // 같은 행성을 다시 불러오기
            ok &= Check("지표 텍스처 해제: 같은 행성에 다시 들어가면 지금 캐시를 지우지 않음", tex.ContainsKey(here) && nrm.ContainsKey(here));
        }
        catch (Exception e)
        {
            ok &= Check("지표 텍스처 해제 테스트 중 예외: " + (e.InnerException ?? e).Message, false);
        }
        finally
        {
            if (go != null) UnityEngine.Object.DestroyImmediate(go);
        }
        return ok;
    }

    // 회차 끝 재개: 게임이 실제로 쓰는 저장(GameState.Save, 백그라운드 쓰기 + .bak)으로 단계를 넘기며 저장하고 새 GameState로 불러온다.
    // 단계를 넘기는 순서는 RunEnd.cs(기록 닫기 2 → 보상 고름 3)와 Prestige.cs(출발 0)와 같다. 임시 폴더만 쓴다
    static bool TechRunEndResume()
    {
        bool ok = true;
        string prevDir = GameState.SaveDirOverride;
        int prevSlot = GameState.Slot;
        string dir = Path.Combine(Path.GetTempPath(), "hb_techtest_" + System.Diagnostics.Process.GetCurrentProcess().Id + "_" + DateTime.Now.Ticks);
        try
        {
            Directory.CreateDirectory(dir);
            GameState.SaveDirOverride = dir;
            GameState.Slot = 1;
            string path = GameState.SlotPath(1);

            GameState Reload() { GameState.FlushSaves(); var s = new GameState(); s.LoadSlot(1); return s; }

            var g = new GameState();
            g.ResetData();
            g.Data.expedition = 1;
            g.Data.runSeconds = 777;
            g.CompleteExpedition();   // runEndStep 1
            var steps = new[] { 1, 2, 3, 0 };
            var want = new[] { GameState.RunEndResume.Summary, GameState.RunEndResume.Reward, GameState.RunEndResume.Research, GameState.RunEndResume.None };
            for (int i = 0; i < steps.Length; i++)
            {
                g.Data.runEndStep = steps[i];
                g.Save();
                var l = Reload();
                ok &= Check("회차 끝 재개(저장 경로): 단계 " + steps[i] + " 저장 → 이어하기 " + want[i],
                    GameState.RunEndResumeOf(l.Data) == want[i] && l.Data.expedition == 2 && l.Data.runEndRun == 1 && l.Data.runEndSeconds == 777);
            }

            // 보상 고른 뒤(3) 저장하다 본 파일이 깨지면 .bak(직전 저장 = 보상 카드 2)로 돌아간다: 보상을 건너뛰지 않는다
            g.Data.runEndStep = 2; g.Save();
            g.Data.runEndStep = 3; g.Save();
            GameState.FlushSaves();
            File.WriteAllText(path, "{ 깨진 세이브");
            var bk = Reload();
            ok &= Check("회차 끝 재개: 본 파일이 깨지면 .bak의 보상 카드부터 (건너뛰지 않음)", GameState.RunEndResumeOf(bk.Data) == GameState.RunEndResume.Reward && bk.Data.runEndRun == 1);

            // runEndStep이 없던 옛 세이브: 회차 끝 화면 없이 바로 탐사
            var old = new GameState();
            old.ResetData();
            old.Data.expedition = 2;
            string json = Regex.Replace(JsonUtility.ToJson(old.Data), "\"runEndStep\":-?\\d+,?", "");
            ok &= Check("옛 세이브 준비: runEndStep 칸을 뺌", !json.Contains("runEndStep"));
            File.WriteAllText(path, json);
            var ol = Reload();
            ok &= Check("옛 세이브(runEndStep 없음): 이어하기는 바로 탐사", GameState.RunEndResumeOf(ol.Data) == GameState.RunEndResume.None && ol.Data.expedition == 2);

            // 음수 값: 불러올 때 0(없음)으로
            old.Data.runEndStep = -2;
            File.WriteAllText(path, JsonUtility.ToJson(old.Data));
            var ng = Reload();
            ok &= Check("회차 끝 재개: 음수 단계는 없음으로", ng.Data.runEndStep == 0 && GameState.RunEndResumeOf(ng.Data) == GameState.RunEndResume.None);

            // 엔딩 뒤 무한 모드 회차를 끝냄: 기록 화면부터지만 '귀향'(마지막 엔딩) 제목이 아니다
            var fr = new GameState();
            fr.ResetData();
            fr.Data.finalSeen = true;
            fr.Data.expedition = Balance.FinalExpedition + 1;
            fr.Data.runStartLevels = (int[])fr.Data.levels.Clone();
            fr.CompleteExpedition();
            fr.Save();
            var frl = Reload();
            ok &= Check("무한 모드 회차 끝: 기록 화면부터 · '귀향' 아님 · 엔딩 기록 유지", GameState.RunEndResumeOf(frl.Data) == GameState.RunEndResume.Summary
                && !GameState.RunEndIsFinal(frl.Data) && frl.Data.finalSeen && frl.Data.runEndRun == Balance.FinalExpedition + 1);

            // 마지막 회차인데 엔딩을 아직 안 봤다(finalSeen 없음): '귀향' 아님
            var nf = new GameState();
            nf.ResetData();
            nf.Data.expedition = Balance.FinalExpedition;
            nf.CompleteExpedition();
            ok &= Check("마지막 회차라도 엔딩을 안 봤으면 '귀향' 아님", !GameState.RunEndIsFinal(nf.Data) && GameState.RunEndResumeOf(nf.Data) == GameState.RunEndResume.Summary);
        }
        catch (Exception e)
        {
            ok &= Check("회차 끝 재개 테스트 중 예외: " + e.Message, false);
        }
        finally
        {
            GameState.FlushSaves();
            GameState.SaveDirOverride = prevDir;
            GameState.Slot = prevSlot;
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }   // 이 테스트가 만든 임시 폴더만 지운다
        }
        return ok;
    }
}
