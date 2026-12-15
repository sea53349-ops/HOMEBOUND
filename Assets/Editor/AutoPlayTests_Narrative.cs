using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

// 내러티브·온보딩: 두 문장 규칙, 로딩 팁 배열 길이, 기록 조각 순서 테스트. Tools/run_tests.ps1 → AutoPlayBuild.TestRules에서 부른다. 이 파일은 Narrative 분야 담당만 고친다.
//  - 두 문장 규칙: 노바·기록·튜토리얼·로딩 팁 글은 NovaNext로 나눈 조각마다 두 문장 이하 (문장 = .!? 로 끝나는 덩어리)
//  - 화면 글에 '회차'를 적지 않는다
//  - 로딩 팁 배열 = 최소·최대 회차 배열 길이, 같은 회차에 서로 어긋나는 팁(0번·11번)이 함께 나오지 않음
//  - 하모니 호 기록 조각은 찾은 순서대로 (NextHarmonyLog)
public static partial class AutoPlayBuild
{
    const BindingFlags NarrFlags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
    static readonly Regex NarrSentenceEnd = new Regex(@"[.!?]+(?=\s|$|<)");

    static object NarrStatic(string name)
    {
        var f = typeof(GameManager).GetField(name, NarrFlags);
        if (f == null) throw new MissingFieldException("GameManager." + name);
        return f.GetValue(null);
    }

    static object NarrCall(object target, string name, params object[] args)
    {
        var m = typeof(GameManager).GetMethod(name, NarrFlags);
        if (m == null) throw new MissingMethodException("GameManager." + name);
        return m.Invoke(target, args);
    }

    // 글 한 덩어리를 NovaNext로 나눠 조각마다 문장 수를 센다. 어긋난 글은 bad에 적는다
    static void NarrCheckLine(string what, string line, List<string> bad)
    {
        if (string.IsNullOrEmpty(line)) return;
        string next = (string)NarrStatic("NovaNext");   // internal이라 에디터 어셈블리에서는 리플렉션으로 읽는다
        foreach (var raw in line.Split(next[0]))
        {
            string part = Regex.Replace(raw, "<[^>]+>", "").Trim();   // 굵은 글씨·색 태그는 세지 않는다
            if (part.Length == 0) { bad.Add(what + ": 빈 조각"); continue; }
            int n = NarrSentenceEnd.Matches(part).Count;
            if (!NarrSentenceEnd.IsMatch(part.Substring(part.Length - 1))) n++;   // 마침표 없이 끝난 꼬리도 한 문장
            if (n > 2) bad.Add(what + " (" + n + "문장): " + part);
        }
        if (line.Contains("회차")) bad.Add(what + ": 화면 글에 '회차'");
    }

    static void NarrCheckAll(string what, IEnumerable<string> lines, List<string> bad)
    {
        int i = 0;
        foreach (var l in lines) NarrCheckLine(what + "[" + i++ + "]", l, bad);
    }

    static bool TestsNarrative()
    {
        bool ok = true;
        try
        {
            // ---- 두 문장 규칙 ----
            var bad = new List<string>();
            NarrCheckAll("NovaLines", (string[])NarrStatic("NovaLines"), bad);
            NarrCheckAll("TutorialNova", (string[])NarrStatic("TutorialNova"), bad);
            NarrCheckAll("TutorialTexts", (string[])NarrStatic("TutorialTexts"), bad);
            NarrCheckLine("TutorialEndNova", (string)NarrStatic("TutorialEndNova"), bad);
            NarrCheckLine("TutorialFarNova", (string)NarrStatic("TutorialFarNova"), bad);
            NarrCheckLine("HopNova", (string)NarrStatic("HopNova"), bad);
            foreach (var run in (string[][])NarrStatic("FuelLines")) NarrCheckAll("FuelLines", run, bad);
            NarrCheckAll("RunStartLines", (string[])NarrStatic("RunStartLines"), bad);
            NarrCheckAll("EarthLines", (string[])NarrStatic("EarthLines"), bad);
            for (int e = Balance.FinalExpedition + 1; e <= Balance.FinalExpedition + 2; e++) NarrCheckLine("FreeRunLine", (string)NarrCall(null, "FreeRunLine", e), bad);
            var evolve = (string[])NarrStatic("EvolveLines");
            NarrCheckAll("EvolveLines", evolve, bad);
            NarrCheckAll("EvolveEndlessLines", (string[])NarrStatic("EvolveEndlessLines"), bad);
            NarrCheckAll("HarmonyLogLines", (string[])NarrStatic("HarmonyLogLines"), bad);
            NarrCheckAll("HarmonyNovaLines", (string[])NarrStatic("HarmonyNovaLines"), bad);
            NarrCheckAll("ForkNovaLines", ((Dictionary<string, string>)NarrStatic("ForkNovaLines")).Values, bad);
            var tips = (string[])NarrStatic("LoadingTips");
            NarrCheckAll("LoadingTips", tips, bad);

            // 새 UI 쪽 글 (키 이름을 바꾼 키로 적는 함수): 상태를 쓰지 않는 함수만 빈 객체로 부른다
            var gm = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(GameManager));
            for (int s = 0; s < 6; s++)
            {
                NarrCheckLine("HbTutorialNova[" + s + "]", (string)NarrCall(gm, "HbTutorialNova", s), bad);
                NarrCheckLine("HbTutorialText[" + s + "]", (string)NarrCall(gm, "HbTutorialText", s), bad);
            }
            typeof(GameManager).GetField("hbKeysReady", NarrFlags)?.SetValue(gm, true);
            for (int t = 0; t < tips.Length; t++) NarrCheckLine("HbLoadingTip[" + t + "]", (string)NarrCall(gm, "HbLoadingTip", t), bad);
            foreach (var b in bad) Debug.Log("[AutoPlayBuild]        " + b);
            ok &= Check("내러티브: 노바·기록·튜토리얼·팁 글은 조각마다 두 문장 이하, '회차' 없음", bad.Count == 0);

            // ---- 강화 순간 대사 ----
            bool evo = evolve.Length == Balance.EvolveMaxLevel + 1;
            for (int lv = 1; lv <= Balance.EvolveMaxLevel + 6; lv++) evo &= !string.IsNullOrEmpty((string)NarrCall(null, "EvolveLineFor", lv));
            ok &= Check("내러티브: 강화 대사가 Lv1~최대, 무한 모드까지 있음", evo);

            // ---- 로딩 팁 배열 ----
            var minRun = (int[])NarrStatic("LoadingTipMinRun");
            var maxRun = (int[])NarrStatic("LoadingTipMaxRun");
            ok &= Check("내러티브: 로딩 팁 수 = 최소 회차 수 = 최대 회차 수", tips.Length == minRun.Length && tips.Length == maxRun.Length);
            bool anyEach = true, noClash = true;
            for (int r = 1; r <= Balance.FinalExpedition + 3; r++)
            {
                int n = 0;
                for (int t = 0; t < tips.Length; t++) if ((bool)NarrCall(null, "LoadingTipFits", t, r)) n++;
                anyEach &= n > 0;
                noClash &= !((bool)NarrCall(null, "LoadingTipFits", 0, r) && (bool)NarrCall(null, "LoadingTipFits", 11, r));
            }
            ok &= Check("내러티브: 회차마다 보여 줄 팁이 있음", anyEach);
            ok &= Check("내러티브: '계속 보여요' 팁은 크리스탈 숨김 전에만, 뒤 판과 함께 나오지 않음",
                noClash && (bool)NarrCall(null, "LoadingTipFits", 0, 1) && !(bool)NarrCall(null, "LoadingTipFits", 0, Balance.CrystalHideFromRun)
                && (bool)NarrCall(null, "LoadingTipFits", 11, Balance.CrystalHideFromRun));

            // ---- 기록 조각 순서 (NextHarmonyLog) ----
            var st = new GameState();
            st.ResetData();
            typeof(GameManager).GetField("state", NarrFlags).SetValue(gm, st);
            Func<int, int> next = run => (int)NarrCall(gm, "NextHarmonyLog", run);
            bool order = next(1) == -1;
            var got = new List<int>();
            for (int k = 0; k < 6; k++) { int i = next(2); if (i < 0) break; got.Add(i); st.Data.harmonyLogs |= 1 << i; }
            order &= string.Join(",", got) == "0,1,2,3";
            got.Clear();
            for (int k = 0; k < 6; k++) { int i = next(3); if (i < 0) break; got.Add(i); st.Data.harmonyLogs |= 1 << i; }
            order &= string.Join(",", got) == "4,5,6,7";
            st.Data.harmonyLogs = 0b1101;   // 앞 회차에 2번 조각을 놓쳤다: 다음 탐사에서 그것부터
            order &= next(3) == 1 && next(2) == 1;
            st.Data.harmonyLogs = 0xFF;
            order &= next(3) == -1 && next(Balance.FinalExpedition + 1) == -1;
            ok &= Check("내러티브: 기록 조각은 찾은 순서대로 (2회차 1~4, 3회차 놓친 앞 조각 → 5~8)", order);
        }
        catch (Exception e)
        {
            Debug.Log("[AutoPlayBuild]        " + e);
            ok &= Check("내러티브: 테스트 실행 (예외 없음)", false);
        }
        return ok;
    }
}
