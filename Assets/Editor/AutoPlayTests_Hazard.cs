using System;
using UnityEngine;

// 재해: 드론 대기, 기지 대기 대가 등 테스트. Tools/run_tests.ps1 → AutoPlayBuild.TestRules에서 부른다. 이 파일은 Hazard 분야 담당만 고친다.
public static partial class AutoPlayBuild
{
    static bool TestsHazard()
    {
        bool ok = true;

        // 1) 기지 대기 중 이륙: 대기가 풀려야 한다 (예전에는 traveling에서 먼저 return해 비행 내내 재사용 시계가 멈췄다)
        ok &= Check("재해: 기지 대기 중 이륙하면 대기 해제", GameManager.DroneShelterShouldEnd(true, true, true));
        ok &= Check("재해: 재해가 끝나면 대기 해제", GameManager.DroneShelterShouldEnd(true, false, false));
        ok &= Check("재해: 재해 중 지상에서는 대기 유지", !GameManager.DroneShelterShouldEnd(true, true, false));
        ok &= Check("재해: 대기 중이 아니면 해제할 것 없음", !GameManager.DroneShelterShouldEnd(false, false, true));
        ok &= Check("재해: 대기 중에는 재사용 시계 멈춤", GameManager.DroneTimerTick(5f, true, 1f) == 5f);
        ok &= Check("재해: 대기가 풀리면 시계가 다시 줄어듦", Mathf.Approximately(GameManager.DroneTimerTick(5f, false, 1f), 4f));

        // 2) 기지 대기의 대가: 머문 시간만큼 재사용 대기가 늘어난다 (상한)
        ok &= Check("재해: 대가 0초 머묾 = 0", Balance.DroneShelterExtra(0f) == 0f);
        ok &= Check("재해: 대가 20초 머묾 = 20초 × 배율", Mathf.Approximately(Balance.DroneShelterExtra(20f), Mathf.Min(20f * Balance.DroneShelterCooldownMul, Balance.DroneShelterExtraMax)));
        ok &= Check("재해: 대가 상한", Balance.DroneShelterExtra(1000f) == Balance.DroneShelterExtraMax);
        ok &= Check("재해: 대기 뒤 재사용 = 남은 시간 + 대가", Mathf.Approximately(GameManager.DroneTimerAfterShelter(3f, 20f), 3f + Balance.DroneShelterExtra(20f)));
        ok &= Check("재해: 남은 시간이 음수여도 대가만", Mathf.Approximately(GameManager.DroneTimerAfterShelter(-0.5f, 10f), Balance.DroneShelterExtra(10f)));
        // 대가가 Lv2 재사용(가장 짧은 대기)보다 커야 '경고 직전에 보내면 공짜'가 아니다 (재해 한 번 = 경고 10초 + 진행 20초 이상)
        float minShelter = Balance.HazardDuration[0];
        ok &= Check("재해: 재해 한 번 머문 대가 > 가장 짧은 드론 재사용", Balance.DroneShelterExtra(minShelter) > Balance.DroneCooldowns[Balance.DroneCooldowns.Length - 1]);

        // 3) 회차별 겹침 확률 표: 1회차 없음, 2회차 가끔, 3회차 자주. 연달아 안 겹치면 보장
        int n = Balance.HazardRunIntervalMul.Length;
        ok &= Check("재해: 겹침·보장·연쇄 표 길이 = 회차 칸 수", Balance.HazardRunOverlapChance.Length == n && Balance.HazardRunOverlapPity.Length == n
                                                       && Balance.HazardRunChainChance.Length == n && Balance.HazardRunGapMul.Length == n && Balance.HazardRunDurationMul.Length == n);
        ok &= Check("재해: 1회차는 겹침·연쇄 없음", Balance.HazardRunOverlapChance[0] == 0f && Balance.HazardRunChainChance[0] == 0f
                                               && !Balance.HazardOverlapRoll(0, 99, 0f));
        ok &= Check("재해: 2회차 겹침 > 0, 3회차가 더 잦음", Balance.HazardRunOverlapChance[1] > 0f && Balance.HazardRunOverlapChance[2] > Balance.HazardRunOverlapChance[1]);
        ok &= Check("재해: 2회차부터 연쇄 원", Balance.HazardRunChainChance[1] > 0f && Balance.HazardChainDistMul > 1f);
        ok &= Check("재해: 확률 안이면 겹침, 밖이면 보장 전까지 안 겹침", Balance.HazardOverlapRoll(2, 0, 0f) && !Balance.HazardOverlapRoll(2, 0, 0.99f));
        ok &= Check("재해: 보장 횟수에 닿으면 반드시 겹침", Balance.HazardOverlapRoll(1, Balance.HazardRunOverlapPity[1], 0.99f)
                                                    && Balance.HazardOverlapRoll(2, Balance.HazardRunOverlapPity[2], 0.99f));
        ok &= Check("재해: 3회차 보장이 2회차보다 빠름", Balance.HazardRunOverlapPity[2] > 0 && Balance.HazardRunOverlapPity[2] < Balance.HazardRunOverlapPity[1]);
        // 한 판에 체감되는가: 같은 난수로 재해 12번을 굴려 겹친 수를 센다 (3회차 3번 이상, 2회차 1번 이상)
        var rng = new System.Random(1208);
        int[] got = new int[n];
        for (int run = 0; run < n; run++)
        {
            int since = 0;
            for (int i = 0; i < 12; i++)
            {
                if (Balance.HazardOverlapRoll(run, since, (float)rng.NextDouble())) { got[run]++; since = 0; }
                else since++;
            }
        }
        ok &= Check("재해: 재해 12번에 겹침 수 (1회차 0 · 2회차 1+ · 3회차 3+): " + got[0] + " · " + got[1] + " · " + got[2],
                    got[0] == 0 && got[1] >= 1 && got[2] >= 3);

        // 4) 눈보라 채굴 감속: 안전 구역 밖 ×0.6, 안전 구역·평시는 그대로, '회피 반응'은 절반(×0.8). 안내 글에 "채굴 속도 40%"가 보인다
        ok &= Check("재해: 눈보라 채굴 배율 0.6", Mathf.Approximately(Balance.BlizzardMineMul, 0.6f)
                                               && Mathf.Approximately(Balance.BlizzardMineMulFor(true, false, false), 0.6f));
        ok &= Check("재해: 눈보라라도 안전 구역·평시는 채굴 그대로", Balance.BlizzardMineMulFor(true, true, false) == 1f && Balance.BlizzardMineMulFor(false, false, false) == 1f);
        ok &= Check("재해: '회피 반응'은 채굴 감속 절반", Mathf.Approximately(Balance.BlizzardMineMulFor(true, false, true), 0.8f));
        ok &= Check("재해: 눈보라 안내에 채굴 감속 % 표시", Balance.HazardEffectLine(1).Contains("채굴") && Balance.HazardEffectLine(1).Contains(Balance.SlowPct(Balance.BlizzardMineMul) + "%"));
        ok &= Check("재해: 다른 재해 안내는 그대로", Balance.HazardEffectLine(0) == Balance.HazardEffects[0]);
        // 갈림길 '회피 반응'이면 띠·카드 문구도 작은 줄과 같은 줄어든 값 (after5 B1: 작은 줄 -20%, 띠 40%가 함께 나왔다)
        string eff = Balance.HazardEffectLine(1, true), shortTip = Balance.BlizzardSlowShort(true);
        int forkPct = Balance.SlowPct(Balance.BlizzardMineMulFor(true, false, true));
        ok &= Check("재해: '회피 반응' 눈보라 문구가 작은 줄과 같은 % (" + forkPct + "%)", eff.Contains(forkPct + "%") && !eff.Contains(Balance.SlowPct(Balance.BlizzardMineMul) + "%")
                                                                       && shortTip.Contains(forkPct + "%"));
        // 안개 껍질: 겹 투명도가 0~1이고, 가시거리(15m) 뒤에 남는 빛이 약 5% (셰이더가 안개를 받든 말든 같은 시야)
        float left = 1f;
        for (int i = 0; i < 9; i++) { float a = GameManager.FogShellAlpha(i); ok &= Check("재해: 안개 껍질 " + i + " 투명도 0~1", a >= 0f && a <= 1f); left *= 1f - a; }
        ok &= Check("재해: 안개 껍질 가시거리 앞까지 남는 빛 3~10% (" + (left * 100f).ToString("0.0") + "%)", left > 0.03f && left < 0.10f);
        ok &= Check("재해: 안개 껍질은 눈발·서리 기둥·겹친 원보다 먼저 그린다", GameManager.FogShellQueue < 3000);
        // 눈보라 안개: 가시거리(5% 남는 거리) 15m, 짙어지고 걷히는 데 몇 초
        float vis = 1.73f / Balance.BlizzardFogDensityFull;
        ok &= Check("재해: 눈보라 가시거리 12~18m (" + vis.ToString("0") + "m)", vis >= 12f && vis <= 18f && Mathf.Approximately(vis, Balance.BlizzardVisibility) && Balance.BlizzardFogInSec >= 2f && Balance.BlizzardFogOutSec >= Balance.BlizzardFogInSec);

        // 5) 버그 재발 방지 ('얼음 행성에서 알람이 계속'): 정상 주기의 재해 경고는 사이렌 간격 제한에 걸리지 않고(가장 짧은 3회차 간격 + 경고 + 진행 > 간격),
        //    로그 줄에는 행성 이름과 캡처 표시가 붙어 다른 프로세스(-uishots 캡처)의 기록과 섞여도 구분된다
        float shortest = Balance.HazardMinGap * Balance.HazardRunGapMul[n - 1] + Balance.HazardWarnSeconds + Balance.HazardDuration[1];
        ok &= Check("재해: 사이렌 간격 제한 < 가장 짧은 정상 주기 (" + shortest.ToString("0") + "초)", Balance.HazardWarnSirenGap > 2f * Balance.HazardOverlapStagger && Balance.HazardWarnSirenGap < shortest);
        string line = GameManager.HazardLogLine("재해 경고: 눈보라", Balance.Planets[1].name, false);
        ok &= Check("재해: 경고 로그에 행성 이름", line.Contains(Balance.Planets[1].name) && !line.StartsWith("[캡처]"));
        ok &= Check("재해: 캡처 실행 로그는 [캡처] 표시", GameManager.HazardLogLine("재해 경고: 유성우", Balance.Planets[0].name, true).StartsWith("[캡처]"));
        ok &= Check("재해: 작은 경고 반짝임 주기 0.8초 이상 (광과민 배려)", Balance.HazardLinePulsePeriod >= 0.8f);

        // 6) 재해 매장지: 모든 행성에 같은 규칙 (2곳 ×2), 이름·색만 행성 테마. 설명은 무엇·언제까지·얼마나를 모두 말한다
        int nh = Balance.HazardNames.Length;
        ok &= Check("재해: 재해 매장지 표 길이 = 재해 수", Balance.HazardBonusNames.Length == nh && Balance.HazardBonusColors.Length == nh
                                                   && Balance.HazardBonusWhat.Length == nh && Balance.HazardBonusColorName.Length == nh);
        ok &= Check("재해: 재해 매장지 2곳 ×2", Balance.HazardBonusCount == 2 && Balance.HazardBonusYieldMul == 2.0 && Balance.HazardRareYieldMul > Balance.HazardBonusYieldMul);
        for (int k = 0; k < nh; k++)
        {
            string nm = Balance.HazardBonusNames[k], intro = Balance.HazardBonusIntro(k);
            ok &= Check("재해: " + nm + " 첫 카드 설명 (이름·2곳·끝나면 사라짐·2배)", intro.Contains(nm) && intro.Contains("2곳") && intro.Contains("사라") && intro.Contains("2배"));
            ok &= Check("재해: " + nm + " 이름표 (가까우면 자세히)", Balance.HazardBonusLabel(k, false, true, 5).Contains("×2") && Balance.HazardBonusLabel(k, false, true, 5).Contains("사라짐")
                                                           && Balance.HazardBonusLabel(k, false, false, 24).Contains("24m"));
            ok &= Check("재해: " + nm + " 남은 개수 글", Balance.HazardBonusCountText(k, 1, 2).Contains(nm + " 1/2"));
            ok &= Check("재해: " + nm + " 사라짐 안내", Balance.HazardBonusGone(k).StartsWith(nm));
            ok &= Check("재해: 경고 안내에 " + nm, Balance.HazardTips[k].Contains(nm) && Balance.HazardWarnLines[k].Contains(nm) && Balance.HazardAvoid[k].Contains(nm));
            // 노바 대사 규칙: 한 조각 두 문장 이하
            ok &= Check("재해: 노바 경고 두 문장 이하 (" + nm + ")", HazardSentences(Balance.HazardWarnLines[k]) <= 2 && HazardSentences(Balance.HazardBonusNova(k)) <= 2);
        }
        ok &= Check("재해: 희귀 매장지 이름표는 ×3", Balance.HazardBonusLabel(0, true, true, 5).Contains(Balance.HazardRareName) && Balance.HazardBonusLabel(0, true, true, 5).Contains("×3"));
        return ok;
    }

    static int HazardSentences(string line)
    {
        int n = 0;
        foreach (char c in line) if (c == '.' || c == '!' || c == '?') n++;
        return n;
    }
}
