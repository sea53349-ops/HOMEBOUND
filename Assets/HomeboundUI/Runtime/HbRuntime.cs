using System;
using System.Collections.Generic;
using UnityEngine;

namespace HbUiKit
{
    /// <summary>
    /// 키트 전체의 프레임 갱신을 맡는 숨은 오브젝트입니다. 직접 다룰 일은 거의 없습니다.
    /// 애니메이션은 게임 일시정지(timeScale 0) 중에도 움직이도록 비스케일 시간을 씁니다.
    /// </summary>
    public sealed class HbRuntime : MonoBehaviour
    {
        static HbRuntime instance;
        static readonly List<Action<float>> tickers = new List<Action<float>>();

        /// <summary>키트 내부 시계(초).</summary>
        public static float Now { get; private set; }

        /// <summary>true 면 자동 갱신을 멈춥니다. 테스트에서 Tick 을 직접 불러 시간을 흘릴 때만 씁니다.</summary>
        public static bool ManualTick;

        public static void AddTicker(Action<float> ticker)
        {
            if (!tickers.Contains(ticker)) tickers.Add(ticker);
            Ensure();
        }

        public static void Ensure()
        {
            if (instance != null) return;
            var go = new GameObject("HbRuntime");
            instance = go.AddComponent<HbRuntime>();
            if (Application.isPlaying) DontDestroyOnLoad(go);
        }

        void Update()
        {
            if (!ManualTick) Tick(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
        }

        public static void Tick(float dt)
        {
            Now += dt;
            for (int i = 0; i < tickers.Count; i++)
            {
                try { tickers[i](dt); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        // "플레이 모드 진입 시 도메인 리로드 끄기" 설정에서도 정적 상태가 남지 않도록 초기화합니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            instance = null;
            tickers.Clear();
            Now = 0f;
            ManualTick = false;
            HbTheme.ResetStatics();
            HbTween.ResetStatics();
            HbSprites.ResetStatics();
            HbUI.ResetStatics();
            HbHud.ResetStatics();
            HbToast.ResetStatics();
            HbDialogue.ResetStatics();
            HbScreenFx.ResetStatics();
            HbTitleMenu.ResetStatics();
            HbSummary.ResetStatics();
            HbWorldFx.ResetStatics();
            HbTravelScene.ResetStatics();
            HbGltfLoader.ResetStatics();
            HbStage.ResetStatics();
            HbNova.ResetStatics();
            HbTitleFx.ResetStatics();
            HbSettings.ResetStatics();
            HbPause.ResetStatics();
            HbUpgradePanel.ResetStatics(); HbKeys.ResetStatics(); HbMineTiming.ResetStatics(); HbTutorial.ResetStatics(); HbChoice.ResetStatics(); HbForks.ResetStatics(); HbPerks.ResetStatics(); HbAchievements.ResetStatics(); HbIdle.ResetStatics(); HbHeat.ResetStatics(); HbFieldStatus.ResetStatics();
        }
    }
}
