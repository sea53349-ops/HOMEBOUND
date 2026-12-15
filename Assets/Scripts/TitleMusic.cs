using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

// 타이틀 배경음악 (VARCO Sound로 만든 곡: StreamingAssets/Audio/music/title.mp3).
// 파일이 없거나 읽지 못하면 조용히 넘어간다. 게임을 시작하면 TitleFadeTime초에 걸쳐 줄어들다 멈춘다.
public partial class GameManager
{
    AudioSource titleSource;
    Coroutine titleLoad, titleFade;
    const float TitleMusicVolume = 0.35f;
    const float TitleFadeTime = 0.8f;   // 게임 시작 때 음악이 줄어드는 시간 (뚝 끊기지 않게)

    const float EndingMusicOutTime = 2.5f;   // 엔딩 곡(크레딧)이 타이틀로 넘어갈 때 줄어드는 시간 (곡의 숨 고르는 자리를 못 맞출 때)
    // 엔딩 곡(ending.mp3)은 약 64.0~66.9초에 한 번 숨을 고른다 (다음 마디가 67초에 다시 커진다). 이 자리에 줄어듦이 끝나게 맞춘다.
    // 곡을 바꾸면 이 값을 다시 잰다 (mp3 프레임의 global_gain 흐름으로 쟀다)
    public static float EndingMusicBreathAt = 66.5f;
    public static float EndingMusicMaxOut = 9f;       // 숨 고르는 자리까지 이보다 멀면 기본 시간으로 줄인다
    public static float TitleFadeInTime = 2.5f;       // 타이틀 곡이 커지는 시간 (장면 음악이 다 줄어든 뒤에 시작한다)

    void StartTitleMusic()
    {
        // 엔딩 곡·미지의 행성 소리가 남아 있으면 줄여서 끈다 (ReturnToTitle이 여기를 부른다).
        // 엔딩 곡은 곡의 숨 고르는 자리(EndingMusicBreathAt)에서 끝나게 줄이는 시간을 맞춘다
        float outTime = EndingMusicOutTime;
        float songT = Sfx.ScoreTime("ending");
        if (songT >= 0f && songT < EndingMusicBreathAt && EndingMusicBreathAt - songT <= EndingMusicMaxOut)
            outTime = Mathf.Max(EndingMusicOutTime, EndingMusicBreathAt - songT);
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
