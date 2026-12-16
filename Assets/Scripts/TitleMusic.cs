using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

// 타이틀 배경음악 (VARCO Sound로 만든 곡: StreamingAssets/Audio/music/title.mp3).
// 파일이 없거나 읽지 못하면 조용히 넘어간다. 게임을 시작하면 TitleFadeTime초에 걸쳐 줄어들다 멈춘다.
public partial class GameManager
{
    AudioSource titleSource;
    Coroutine titleLoad, titleFade;
    // 타이틀 곡 크기. 이 소스에는 Sfx.Master(0.8)가 걸리지 않는다. 0.35일 때 실효 -26.5dB로 엔딩 곡(크레딧 -29.7dB, Master 포함)보다 3dB 컸다:
    // 엔딩 곡이 줄어든 뒤 타이틀 곡이 더 크게 올라와 장면의 주인공이 뒤바뀌었다. 0.28 = -28.4dB (Docs/사운드_크기표.md)
    const float TitleMusicVolume = 0.28f;
    const float TitleFadeTime = 0.8f;   // 게임 시작 때 음악이 줄어드는 시간 (뚝 끊기지 않게)

    // 엔딩 곡(크레딧)이 타이틀로 넘어갈 때 줄어드는 규칙. 감사 카드·크레딧을 건너뛰어 곡이 아무 데나 있을 수 있다:
    //  1) 다음 숨 고르는 자리까지 EndingMusicMinOut~EndingMusicMaxOut초면 그 자리에서 소리가 다 줄어들게 맞춘다
    //  2) 지금 이미 숨 고르는 골짜기 안이면(자리 앞 EndingMusicValley초 ~ 뒤 1초) 조용한 곳이라 EndingMusicQuickOut초에 줄인다
    //  3) 둘 다 아니면 짧은 페이드 EndingMusicOutTime초 (곡 한가운데서 오래 끌지 않는다)
    public static float EndingMusicOutTime = 2.5f;
    public static float EndingMusicQuickOut = 1.5f;
    public static float EndingMusicMinOut = 2f;       // 숨 자리까지 이보다 가까우면 다음 자리(또는 규칙 2·3)
    public static float EndingMusicMaxOut = 9f;       // 숨 자리까지 이보다 멀면 기다리지 않는다
    public static float EndingMusicValley = 3f;
    // 엔딩 곡(ending.mp3, 153.7초, 2026-12-16 새 곡)이 숨을 고르는 자리(초): 1초 이동 평균 크기가 가장 낮은 곳. 곡 평균 -17dB에서
    //  13.25초 -28.4dB, 45.5초 -30.6dB, 77.0초 -22.2dB, 92.5초 -21.7dB, 110.0초 -28.5dB, 142.25초 -28.2dB.
    // 다음 마디가 커지기 조금 전에 다 줄어들게 골짜기 바닥보다 약간 앞을 쓴다. 곡을 바꾸면 Tools/sound_levels.py로 다시 잰다
    // 엔딩 곡은 미지의 행성부터 크레딧까지 이어지며 142초 → 45.25초로 반복한다 (Sfx.EndingLoopEnd/Start, 같은 숨 자리 두 곳). 크레딧 길이 맞춤은 UnknownPlanet.cs CreditsFitToBreath
    public static readonly float[] EndingMusicBreaths = { 13f, 45.25f, 76.75f, 92.25f, 109.75f, 142f };
    public static float TitleFadeInTime = 2.5f;       // 타이틀 곡이 커지는 시간 (장면 음악이 다 줄어든 뒤에 시작한다)

    // 곡 위치 songT에서 끝나는 줄임 시간과 맞춘 숨 자리(-1 = 못 맞춤)
    public static float EndingMusicOutFor(float songT, out float breath)
    {
        breath = -1f;
        if (songT < 0f) return EndingMusicOutTime;
        for (int i = 0; i < EndingMusicBreaths.Length; i++)
        {
            float b = EndingMusicBreaths[i];
            if (songT > b - EndingMusicValley && songT < b + 1f) { breath = b; return EndingMusicQuickOut; }   // 골짜기 안
            float d = b - songT;
            if (d >= EndingMusicMinOut && d <= EndingMusicMaxOut) { breath = b; return d; }
        }
        return EndingMusicOutTime;
    }

    void StartTitleMusic()
    {
        // 엔딩 곡·미지의 행성 소리가 남아 있으면 줄여서 끈다 (ReturnToTitle이 여기를 부른다).
        // 엔딩 곡은 곡의 숨 고르는 자리(EndingMusicBreaths)에서 끝나게 줄이는 시간을 맞춘다 (위 규칙)
        float outTime = EndingMusicOutTime;
        float songT = Sfx.ScoreTime("ending");
        if (songT >= 0f)
        {
            outTime = EndingMusicOutFor(songT, out float breath);
            GameLog.Write("엔딩 곡 → 타이틀: 곡 위치 " + songT.ToString("0.0") + "초, 줄임 " + outTime.ToString("0.0") + "초"
                + (breath >= 0f ? " (숨 자리 " + breath.ToString("0.#") + "초)" : " (짧은 페이드)"));
        }
        Sfx.StopScore(outTime);
        if (titleSource == null)
        {
            var go = new GameObject("TitleMusic");
            DontDestroyOnLoad(go);
            titleSource = go.AddComponent<AudioSource>();
            titleSource.loop = true;
            titleSource.playOnAwake = false;
            titleSource.spatialBlend = 0f;
        }
        // 줄어드는 중에 타이틀로 돌아왔다: 줄이기를 멈추고 원래 크기로 이어서 튼다
        if (titleFade != null) { StopCoroutine(titleFade); titleFade = null; }
        if (titleSource.isPlaying) { titleFade = StartCoroutine(FadeInTitleMusic()); return; }   // 줄어들던 중이면 지금 크기에서 다시 키운다
        if (titleSource.clip != null) { titleFade = StartCoroutine(FadeInTitleMusic()); return; }
        if (titleLoad == null) titleLoad = StartCoroutine(LoadTitleMusic());
    }

    void StopTitleMusic()
    {
        if (titleSource == null) return;
        if (titleFade != null) { StopCoroutine(titleFade); titleFade = null; }
        if (!titleSource.isPlaying || !isActiveAndEnabled) { titleSource.Stop(); titleSource.volume = TitleMusicVolume; return; }
        titleFade = StartCoroutine(FadeOutTitleMusic());
    }

    // 지금 크기에서 0까지 줄인 뒤 멈춘다 (멈춤 화면·시간 정지와 상관없이 실제 시간으로)
    IEnumerator FadeOutTitleMusic()
    {
        float v0 = titleSource.volume;
        for (float t = 0f; t < TitleFadeTime; t += Time.unscaledDeltaTime)
        {
            if (titleSource == null) { titleFade = null; yield break; }
            titleSource.volume = v0 * (1f - t / TitleFadeTime);
            yield return null;
        }
        if (titleSource != null) { titleSource.Stop(); titleSource.volume = TitleMusicVolume; }
        titleFade = null;
    }

    // 장면 음악(엔딩 곡 등)이 다 줄어들 때까지 기다린 뒤 0에서 TitleFadeInTime초에 걸쳐 키운다 (두 곡이 겹치지 않게)
    IEnumerator FadeInTitleMusic()
    {
        if (titleSource == null) { titleFade = null; yield break; }
        if (!titleSource.isPlaying)
        {
            for (float w = 0f; Sfx.ScoreAudible && w < 15f; w += Time.unscaledDeltaTime) yield return null;
            if (titleSource == null || !inTitle) { titleFade = null; yield break; }
            titleSource.volume = 0f;
            titleSource.Play();
        }
        float v0 = titleSource.volume;
        for (float t = 0f; t < TitleFadeInTime; t += Time.unscaledDeltaTime)
        {
            if (titleSource == null) { titleFade = null; yield break; }
            float k = t / TitleFadeInTime;
            titleSource.volume = Mathf.Lerp(v0, TitleMusicVolume, k * k * (3f - 2f * k));
            yield return null;
        }
        if (titleSource != null) titleSource.volume = TitleMusicVolume;
        titleFade = null;
    }

    IEnumerator LoadTitleMusic()
    {
        string url = System.IO.Path.Combine(Application.streamingAssetsPath, "Audio", "music", "title.mp3");
        if (!url.Contains("://")) url = "file:///" + url.Replace('\\', '/');
        using (var req = UnityWebRequestMultimedia.GetAudioClip(url, AudioType.MPEG))
        {
            yield return req.SendWebRequest();
            titleLoad = null;
            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("[TitleMusic] 타이틀 음악을 읽지 못했습니다: " + req.error);
                yield break;
            }
            titleSource.clip = DownloadHandlerAudioClip.GetContent(req);
            // 게임이 이미 시작됐다면 재생하지 않는다
            if (inTitle && titleFade == null) titleFade = StartCoroutine(FadeInTitleMusic());
        }
    }
}
