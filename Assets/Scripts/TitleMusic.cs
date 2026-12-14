using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

// 타이틀 배경음악 (VARCO Sound로 만든 곡: StreamingAssets/Audio/music/title.mp3).
// 파일이 없거나 읽지 못하면 조용히 넘어간다. 게임을 시작하면 멈춘다.
public partial class GameManager
{
    AudioSource titleSource;
    Coroutine titleLoad;
    const float TitleMusicVolume = 0.35f;

    void StartTitleMusic()
    {
        if (titleSource == null)
        {
            var go = new GameObject("TitleMusic");
            DontDestroyOnLoad(go);
            titleSource = go.AddComponent<AudioSource>();
            titleSource.loop = true;
            titleSource.playOnAwake = false;
            titleSource.spatialBlend = 0f;
        }
        if (titleSource.isPlaying) return;
        if (titleSource.clip != null) { titleSource.volume = TitleMusicVolume; titleSource.Play(); return; }
        if (titleLoad == null) titleLoad = StartCoroutine(LoadTitleMusic());
    }

    void StopTitleMusic()
    {
        if (titleSource != null) titleSource.Stop();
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
            if (inTitle) { titleSource.volume = TitleMusicVolume; titleSource.Play(); }
        }
    }
}
