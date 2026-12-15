using System;
using UnityEngine;
using HbUiKit;

// UI/UX 테스트 (알림 대기열 비우기 등). Tools/run_tests.ps1 → AutoPlayBuild.TestRules에서 부른다. 이 파일은 UI 분야 담당만 고친다.
public static partial class AutoPlayBuild
{
    static bool TestsUi()
    {
        bool ok = true;

        // 1) 숫자 표기 한 규칙: Balance.Format(= 게임 HbNum)과 키트 HbUI.Num이 모든 자릿수에서 같은 글자
        bool same = true;
        double[] samples = { 0, 7, 480, 999, 999.6, 1000, 1200, 2430, 9999, 12345, 99999, 123456, 1234567, 9.87e9, 4.2e13 };
        foreach (double v in samples)
            if (Balance.Format(v) != HbUI.Num(v) || Balance.Format(v) != HbUI.Num((long)Math.Round(v))) { same = false; Debug.Log("[테스트] 숫자 표기 다름: " + v + " → " + Balance.Format(v) + " / " + HbUI.Num(v)); }
        ok &= Check("숫자 표기: Balance.Format == HbUI.Num (0 ~ 4.2e13)", same);

        // 2) 배율 표기: 정수 반올림하지 않는다 (×6.5가 ×6으로, ×1.08이 ×1로 보이던 버그)
        ok &= Check("배율 표기: 6.5 / 1.1 / 1234.5→1.23K", Balance.Ratio(6.5) == "6.5" && Balance.Ratio(1.08) == "1.1" && Balance.Ratio(1234.5) == Balance.Format(1234.5));

        // 3) 알림 ClearAll이 기다리던 알림(ShowAfterQuiet 대기)까지 버린다 (화면을 만들지 않는 경로로 확인)
        HbToast.ClearAll();
        float savedAt = HbToast.LastShownAt;
        HbToast.LastShownAt = Time.unscaledTime + 1000f;   // '방금 알림이 떴다' → 새 알림은 대기열로 간다
        HbToast.ShowAfterQuiet("테스트", "대기 1", HbToastKind.Info);
        HbToast.ShowAfterQuiet("테스트", "대기 2", HbToastKind.Info);
        bool queued = HbToast.PendingCount == 2;
        HbToast.ClearAll();
        ok &= Check("알림 ClearAll: 대기 알림도 비움 (2 → 0)", queued && HbToast.PendingCount == 0);
        HbToast.LastShownAt = savedAt;

        // 4) 드론 남은 시간에 '초' 단위 (예전 "29"만 보였다). 0 이하는 운반 중
        ok &= Check("드론 남은 시간: 28.2 → 29초, 0 → 운반", HbDroneBadge.SecondsLabel(28.2f) == "29초" && HbDroneBadge.SecondsLabel(0f) == HbDroneBadge.CarryLabel);

        // 5) 연구 그림: 모든 연구에 research_*.png가 있다 (없으면 연구 창 줄이 색 칸만 보인다)
        bool art = true;
        for (int k = 0; k < Balance.Perks.Length; k++)
        {
            string p = GameManager.HbResearchArt(k);
            if (p == null || !System.IO.File.Exists(System.IO.Path.Combine(Application.streamingAssetsPath, p))) { art = false; Debug.Log("[테스트] 연구 그림 없음: " + Balance.Perks[k].name); }
        }
        ok &= Check("연구 그림: research_*.png " + Balance.Perks.Length + "장", art);

        return ok;
    }
}
