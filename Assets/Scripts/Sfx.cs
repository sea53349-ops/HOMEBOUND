using System.Collections.Generic;
using UnityEngine;

// 절차적 합성 사운드 시스템. 외부 음원 없이 런타임에 AudioClip을 만들고 캐시한다.
// 배치 모드/오디오 장치 없음/초기화 전에는 모든 호출이 조용히 무시된다.
public static class Sfx
{
    public static float Master = 0.8f;

    const int SR = 44100;
    const int PoolSize = 12;        // 동시에 나는 효과음 수 (재해·타격·광물 깨짐·UI가 겹쳐도 중요한 소리가 잘리지 않게)
    const float AmbLevel = 0.22f;   // 앰비언스는 낮게
    const float AmbFade = 0.5f;     // 크로스페이드 시간
    const float TAU = Mathf.PI * 2f;

    static bool disabled;
    static GameObject root;
    static AudioSource[] pool;
    static int[] poolPrio;          // 각 소스에서 지금 나는 소리의 우선순위 (클수록 중요: 덜 중요한 소리에 빼앗기지 않는다)
    static AudioSource[] amb;       // 크로스페이드용 2개
    static readonly float[] ambGain = new float[2];
    static readonly float[] ambTarget = new float[2];
    static int ambCur = -1, ambPlanet = -1;
    static AudioClip[] ambClips = new AudioClip[4];
    static AudioSource travel;
    static AudioLowPassFilter travelLpf;
    static AudioClip travelClip;
    static bool travelOn;
    static float travelGain, travelK, travelKTarget;
    static bool paused;
    static float pauseMul = 1f;
    static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
    static readonly Dictionary<string, float> lastPlay = new Dictionary<string, float>();
    static SfxRunner runner;        // 음악 파일을 비동기로 읽는 코루틴용

    // ---- 행성 배경음악: VARCO 곡 (StreamingAssets/Audio/music/planet{행성}_{a|b}.mp3) ----
    // 행성마다 두 곡을 번갈아 한 번씩 틀고, 곡이 끝나면 30~60초 쉬었다가 다음 곡을 튼다 (계속 반복되면 귀가 피곤하다).
    // 착륙하면 2.5초 뒤 4초에 걸쳐 커지고, 이륙·컷신·타이틀처럼 앰비언스가 꺼지면 2초에 걸쳐 줄어든다.
    const float MusicLevel = 0.16f;
    const float MusicFadeIn = 4f, MusicFadeOut = 2f;
    static AudioSource music;
    static readonly AudioClip[] musicClips = new AudioClip[8];   // [행성 * 2 + 곡]
    static readonly bool[] musicLoading = new bool[8];
    static readonly sbyte[] musicExists = new sbyte[8];          // 0: 아직 모름, 1: 있음, -1: 없음
    static int musicWant = -1, musicPlaying = -1, musicVariant;
    static float musicGain, musicWait;
    // 곡별 음량 보정 (dB). 개발 빌드를 -envshots로 돌리면 곡마다 RMS를 재서 Screenshots/env/music_probe.txt에 남긴다.
    // 그 값을 -17dB에 맞춘 차이다 (planet0_a, planet0_b, planet1_a, ...). 잰 값은 -15.6 ~ -17.8dB
    static readonly float[] MusicTrimDb = { -1.2f, -0.1f, -0.6f, -1.4f, 0.8f, 0.7f, -1.0f, -0.1f };

    // ---- 먼 환경음: 행성마다 4개 (암석: 낙석·삐걱이는 기계 / 얼음: 얼음 갈라짐·돌풍 / 크리스탈: 결정 울림 / 용암: 용암 거품·화산 울림) ----
    // 앰비언스가 켜져 있는 동안 9~20초마다 하나를 좌우 아무 쪽에서 작게 튼다. 같은 소리가 연달아 나지 않는다.
    const float SpotLevel = 0.45f;
    static AudioSource[] spot;
    static readonly float[] spotVol = new float[2];
    static readonly AudioClip[] spotClips = new AudioClip[16];
    static readonly bool[] spotTried = new bool[16];
    static float spotTimer, spotFade;
    static int spotLast = -1;

    // ---- 기지 기계음: 기지 자리에서 나는 3D 소리 (가까이 가면 들리고 45m 밖에서는 사라진다) ----
    const float HumLevel = 0.5f;
    static AudioSource hum;
    static float humGain;

    // ---- 발걸음 (행성마다 VARCO 파일 4개) / 채굴 완료 (2개) ----
    static readonly AudioClip[] stepClips = new AudioClip[16];
    static readonly bool[] stepTried = new bool[16];
    static int stepLast = -1;
    static AudioClip[] harvestClips;

    static bool Ready => !disabled && root != null && pool != null;

    // 도메인 리로드가 꺼져 있어도 정적 상태 초기화
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        disabled = false; root = null; pool = null; poolPrio = null; amb = null; travel = null; travelLpf = null;
        travelClip = null; ambClips = new AudioClip[4]; ambCur = -1; ambPlanet = -1;
        ambGain[0] = ambGain[1] = ambTarget[0] = ambTarget[1] = 0f;
        travelOn = false; travelGain = travelK = travelKTarget = 0f; paused = false; pauseMul = 1f;
        cache.Clear(); lastPlay.Clear();
        runner = null; music = null; musicWant = musicPlaying = -1; musicVariant = 0; musicGain = musicWait = 0f;
        for (int i = 0; i < 8; i++) { musicClips[i] = null; musicLoading[i] = false; musicExists[i] = 0; }
        spot = null; spotTimer = spotFade = 0f; spotLast = -1; spotVol[0] = spotVol[1] = 0f;
        for (int i = 0; i < 16; i++) { spotClips[i] = null; spotTried[i] = false; stepClips[i] = null; stepTried[i] = false; }
        hum = null; humGain = 0f; stepLast = -1; harvestClips = null;
        loggedErrors.Clear();
        score = null; scoreClip = null; scoreFile = scoreWant = null; scoreLoading = false; scoreGain = scoreTarget = 0f; scoreLoop = false; scoreJumpAge = 99f;
        loopSrc = null; loopId = null; loopGain = loopTarget = 0f; loopVol = 1f;
    }

    // ---------------- 공개 API ----------------

    public static void Init(Camera cam)
    {
        try
        {
            if (Application.isBatchMode || AudioSettings.outputSampleRate <= 0) { disabled = true; return; }
            if (root != null) { EnsureListener(cam); return; }

            root = new GameObject("[Sfx]");
            root.hideFlags = HideFlags.HideInHierarchy;
            if (Application.isPlaying) Object.DontDestroyOnLoad(root);

            pool = new AudioSource[PoolSize];
            poolPrio = new int[PoolSize];
            for (int i = 0; i < PoolSize; i++) pool[i] = NewSource(root, false);

            // 필터는 같은 GameObject의 모든 소스에 걸리므로 루프 소스는 자식으로 분리
            var ambGo = new GameObject("Ambience"); ambGo.transform.SetParent(root.transform, false);
            amb = new[] { NewSource(ambGo, true), NewSource(ambGo, true) };

            var trGo = new GameObject("Travel"); trGo.transform.SetParent(root.transform, false);
            travel = NewSource(trGo, true);
            travelLpf = trGo.AddComponent<AudioLowPassFilter>();
            travelLpf.cutoffFrequency = 1200f;

            var muGo = new GameObject("Music"); muGo.transform.SetParent(root.transform, false);
            music = NewSource(muGo, false);
            music.volume = 0f;
            var spGo = new GameObject("Spots"); spGo.transform.SetParent(root.transform, false);
            spot = new[] { NewSource(spGo, false), NewSource(spGo, false) };

            runner = root.AddComponent<SfxRunner>();
            EnsureListener(cam);
        }
        catch (System.Exception e)
        {
            disabled = true;
            Debug.LogWarning("[Sfx] 초기화 실패, 사운드 끔: " + e.Message);
        }
    }

    public static void Play(string id, float vol = 1f, float pitchJitter = 0.05f)
    {
        if (!Ready || string.IsNullOrEmpty(id)) return;
        try
        {
            if (!Gate(id)) return;
            var clip = GetClip(id);
            if (clip == null) return;
            PlayClip(clip, vol * BaseVol(id), pitchJitter, 1f, Prio(id));
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    // 지금 나고 있는 id 소리의 재생 위치(파일 기준 초). 나고 있지 않으면 -1.
    // 연출을 소리의 정점에 맞출 때 쓴다 (마지막 신호탑): 게임 시간·실제 시간이 아니라 소리 자체의 시계를 따른다
    public static float ClipTime(string id)
    {
        if (!Ready || pool == null || string.IsNullOrEmpty(id)) return -1f;
        if (!cache.TryGetValue(id, out var clip) || clip == null) return -1f;
        float best = -1f;
        for (int i = 0; i < pool.Length; i++)
        {
            var s = pool[i];
            if (s != null && s.clip == clip && s.isPlaying && s.time > best) best = s.time;
        }
        return best;
    }

    // 음높이를 정해 재생한다 (새 UI 키트의 HbStage.PlayPitched가 부른다: 연달아 칠 때 반음씩 올라가는 소리).
    // 믹스 레벨(BaseVol)과 최소 간격(Gate)은 Play와 같고, 음높이 흔들림은 넣지 않는다 (부르는 쪽이 정한 음높이 그대로)
    public static void PlayPitched(string id, float pitch, float vol = 1f)
    {
        if (!Ready || string.IsNullOrEmpty(id)) return;
        try
        {
            if (!Gate(id)) return;
            var clip = GetClip(id);
            if (clip == null) return;
            PlayClip(clip, vol * BaseVol(id), 0f, Mathf.Clamp(pitch, 0.25f, 3f), Prio(id));
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    // 광석별 음높이: 같은 '부서지며 반짝이는' 소리를 광석마다 조금씩 다르게 (파랑 기준, 노랑·보라는 높게, 용암은 낮고 묵직하게)
    static readonly float[] HarvestPitch = { 1f, 1.06f, 1.12f, 0.93f };

    // 매장지를 다 캤을 때: 광석 덩어리가 쪼개지는 소리 위에 짧은 반짝임 (VARCO 파일 2개 중 하나). 파일이 없으면 합성음
    public static void Harvest(int ore)
    {
        if (!Ready) return;
        try
        {
            ore = Mathf.Clamp(ore, 0, 3);
            if (!Gate("harvest")) return;
            if (harvestClips == null)
            {
                harvestClips = new AudioClip[2];
                SfxFile.TryLoad("harvest_0", out harvestClips[0]);
                SfxFile.TryLoad("harvest_1", out harvestClips[1]);
            }
            var file = harvestClips[Random.Range(0, 2)];
            if (file == null) file = harvestClips[0] != null ? harvestClips[0] : harvestClips[1];
            if (file != null) { PlayClip(file, 0.8f, 0.03f, HarvestPitch[ore], PrioHit); return; }
            int o = Mathf.Min(ore, 2);
            var clip = GetCached("harvest" + o, () => SynthHarvest(o));
            PlayClip(clip, 0.6f, 0.03f, 1f, PrioHit); // 음정감이 있어 흔들림은 작게
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    // 행성별 발걸음 크기. 파일은 모두 같은 크기(RMS -20dB)로 맞춰 두었고, 밝은 소리(눈·유리 자갈)만 조금 줄인다.
    const float StepFileVol = 0.42f;
    static readonly float[] StepVol = { 1f, 0.9f, 0.75f, 1f };
    static readonly float[] StepVolSynth = { 1f, 1f, 0.4f, 1f };   // 파일이 없을 때 쓰는 합성음용 (크리스탈은 높은 음이라 크게 줄였다)

    public static void Step(int planet)
    {
        if (!Ready) return;
        try
        {
            planet = Mathf.Clamp(planet, 0, 3);
            string id = "step" + planet;
            if (!Gate(id)) return;
            int k = PickStep(planet);
            if (k >= 0) { PlayClip(stepClips[k], StepFileVol * StepVol[planet], 0.06f, 1f, PrioLow); return; }
            var clip = GetCached(id, () => SynthStep(planet));
            PlayClip(clip, 0.28f * StepVolSynth[planet], 0.08f, 1f, PrioLow);
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    // 이 행성의 발걸음 파일 4개 중 하나 (바로 앞과 같은 것은 피한다). 하나도 없으면 -1
    static int PickStep(int planet)
    {
        int b = planet * 4, count = 0;
        for (int i = 0; i < 4; i++)
        {
            if (!stepTried[b + i]) { stepTried[b + i] = true; SfxFile.TryLoad("step_" + planet + "_" + i, out stepClips[b + i]); }
            if (stepClips[b + i] != null) count++;
        }
        if (count == 0) return -1;
        for (int t = 0; t < 8; t++)
        {
            int k = b + Random.Range(0, 4);
            if (stepClips[k] != null && (k != stepLast || count == 1)) { stepLast = k; return k; }
        }
        for (int i = 0; i < 4; i++) if (stepClips[b + i] != null) { stepLast = b + i; return stepLast; }
        return -1;
    }

    // 기지 자리에 기계음 소스를 단다 (한 번만 만든다). 기지가 없는 행성에서는 기지 오브젝트가 꺼져 있어 소리도 나지 않는다.
    public static void AttachBaseHum(Transform baseRoot)
    {
        if (!Ready || baseRoot == null || hum != null) return;
        try
        {
            if (!SfxFile.TryLoad("base_hum", out var clip)) return;
            var go = new GameObject("BaseHum");
            go.transform.SetParent(baseRoot, false);
            hum = go.AddComponent<AudioSource>();
            hum.clip = clip;
            hum.loop = true;
            hum.playOnAwake = true;    // 기지가 다시 켜지면 저절로 다시 돈다
            hum.spatialBlend = 1f;
            hum.rolloffMode = AudioRolloffMode.Linear;
            hum.minDistance = 6f;
            hum.maxDistance = 45f;
            hum.dopplerLevel = 0f;
            hum.volume = 0f;
            if (hum.isActiveAndEnabled) { hum.Play(); hum.time = Random.Range(0f, clip.length * 0.9f); }
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    public static void PlayAmbience(int planet)
    {
        if (!Ready || amb == null) return;
        try
        {
            planet = Mathf.Clamp(planet, 0, 3);
            if (planet == ambPlanet && ambCur >= 0 && amb[ambCur].isPlaying && ambTarget[ambCur] > 0f) return;
            if (ambClips[planet] == null)   // 첫 요청 때만 불러온다: 바르코 사운드 루프 파일 (없을 때만 합성음)
            {
                if (!SfxFile.TryLoad("amb_" + planet, out var ambFile)) ambFile = SynthAmbience(planet);
                ambClips[planet] = ambFile;
            }
            if (planet != ambPlanet) spotTimer = Random.Range(5f, 10f);   // 착륙 직후에는 조금 기다렸다가 첫 환경음
            MusicFor(planet);
            var clip = ambClips[planet];
            int next = ambCur < 0 ? 0 : 1 - ambCur;
            if (ambCur >= 0) ambTarget[ambCur] = 0f;
            var s = amb[next];
            s.Stop();
            s.clip = clip;
            s.volume = 0f;
            ambGain[next] = 0f;
            ambTarget[next] = 1f;
            s.Play();
            s.time = Random.Range(0f, clip.length * 0.9f); // 매번 다른 지점에서 시작
            ambCur = next;
            ambPlanet = planet;
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    public static void StopAmbience()
    {
        if (!Ready) return;
        ambTarget[0] = ambTarget[1] = 0f;
        ambPlanet = -1;
        musicWant = -1;   // 음악·환경음·기지 기계음도 함께 줄어든다 (Tick)
    }

    // ---------------- 내부: 배경음악 ----------------

    static string MusicPath(int idx) =>
        System.IO.Path.Combine(Application.streamingAssetsPath, "Audio", "music", "planet" + (idx / 2) + (idx % 2 == 0 ? "_a" : "_b") + ".mp3");

    static bool MusicExists(int idx)
    {
        if (musicExists[idx] == 0) musicExists[idx] = (sbyte)(System.IO.File.Exists(MusicPath(idx)) ? 1 : -1);
        return musicExists[idx] > 0;
    }

    static void MusicFor(int planet)
    {
        if (music == null || planet == musicWant) return;
        musicWant = planet;
        musicWait = 2.5f;   // 착륙음이 먼저 들리게 조금 늦게 시작
        // 다른 행성의 곡은 메모리에서 내린다 (지금 줄어들고 있는 곡은 다음 번에)
        for (int i = 0; i < musicClips.Length; i++)
            if (musicClips[i] != null && i / 2 != planet && i != musicPlaying) { Object.Destroy(musicClips[i]); musicClips[i] = null; }
    }

    static void LoadMusic(int idx)
    {
        if (musicLoading[idx] || runner == null) return;
        musicLoading[idx] = true;
        runner.StartCoroutine(LoadMusicCo(idx));
    }

    static System.Collections.IEnumerator LoadMusicCo(int idx)
    {
        string url = MusicPath(idx);
        if (!url.Contains("://")) url = "file:///" + url.Replace('\\', '/');
        using (var req = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip(url, AudioType.MPEG))
        {
            // 압축된 채로 메모리에 두고 재생하면서 푼다 (곡당 약 6MB. 풀어 두면 40MB가 넘는다)
            if (req.downloadHandler is UnityEngine.Networking.DownloadHandlerAudioClip dh) dh.compressed = true;
            yield return req.SendWebRequest();
            musicLoading[idx] = false;
            if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
            {
                musicExists[idx] = -1;
                Debug.LogWarning("[Sfx] 배경음악을 읽지 못했습니다: " + url + " (" + req.error + ")");
                yield break;
            }
            var clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(req);
            if (clip == null) { musicExists[idx] = -1; yield break; }
            clip.name = "music_" + idx;
            if (musicClips[idx] != null) Object.Destroy(musicClips[idx]);
            musicClips[idx] = clip;
        }
    }

    static void TickMusic(float dt, float m)
    {
        if (music == null) return;
        bool wrongPlanet = musicPlaying >= 0 && musicPlaying / 2 != musicWant;
        if (wrongPlanet)
        {
            // 행성이 바뀌었거나 음악을 꺼야 한다: 줄인 뒤 멈춘다
            musicGain = Mathf.MoveTowards(musicGain, 0f, dt / MusicFadeOut);
            if (musicGain <= 0f) { music.Stop(); musicPlaying = -1; }
        }
        else if (musicPlaying < 0 && musicWant >= 0)
        {
            // 기다리는 중: 때가 되면 곡을 불러 튼다
            if (!paused && musicWait > 0f) musicWait -= dt;
            if (musicWait <= 0f)
            {
                int idx = musicWant * 2 + musicVariant;
                if (!MusicExists(idx)) idx = musicWant * 2 + (1 - musicVariant);
                if (!MusicExists(idx)) musicWait = float.MaxValue;   // 이 행성에는 곡이 없다 (다른 행성에 가면 다시 찾는다)
                else
                {
                    var c = musicClips[idx];
                    if (c == null) LoadMusic(idx);
                    else if (c.loadState == AudioDataLoadState.Failed) { musicExists[idx] = -1; Object.Destroy(c); musicClips[idx] = null; }
                    else if (c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
                    else if (c.loadState == AudioDataLoadState.Loaded)
                    {
                        music.clip = c;
                        music.loop = false;
                        musicGain = 0f;
                        music.Play();
                        musicPlaying = idx;
                        musicVariant = 1 - (idx % 2);   // 다음에는 다른 곡
                    }
                }
            }
        }
        else if (musicPlaying >= 0)
        {
            // 재생 중: 끝까지 들으면 30~60초 쉬었다가 다음 곡
            bool ended = !music.isPlaying && (music.time <= 0.01f || music.clip == null || music.time >= music.clip.length - 0.1f);
            if (ended) { musicPlaying = -1; musicGain = 0f; musicWait = Random.Range(30f, 60f); }
            else musicGain = Mathf.MoveTowards(musicGain, 1f, dt / MusicFadeIn);
        }
        float trim = musicPlaying >= 0 ? Mathf.Pow(10f, MusicTrimDb[musicPlaying] / 20f) : 1f;
        float g = Mathf.Sin(Mathf.Clamp01(musicGain) * Mathf.PI * 0.5f);
        music.volume = Mathf.Clamp01(g * MusicLevel * trim * m * pauseMul);
    }

    // ---------------- 내부: 먼 환경음 · 기지 기계음 ----------------

    static void TickSpots(float dt, float m)
    {
        if (spot == null) return;
        bool on = ambPlanet >= 0;
        spotFade = Mathf.MoveTowards(spotFade, on ? 1f : 0f, dt / (on ? 0.2f : 1.5f));
        if (on && !paused)
        {
            spotTimer -= dt;
            if (spotTimer <= 0f) { PlaySpot(ambPlanet); spotTimer = Random.Range(9f, 20f); }
        }
        for (int k = 0; k < spot.Length; k++)
        {
            var s = spot[k];
            if (s == null || !s.isPlaying) continue;
            s.volume = Mathf.Clamp01(spotVol[k] * spotFade * m * pauseMul);
            if (spotFade <= 0f) s.Stop();
        }

        if (hum != null)
        {
            humGain = Mathf.MoveTowards(humGain, on ? 1f : 0f, dt / 1.5f);
            hum.volume = Mathf.Clamp01(humGain * HumLevel * m * pauseMul);
            if (hum.isActiveAndEnabled && !hum.isPlaying && humGain > 0f) hum.Play();
        }
    }

    static void PlaySpot(int planet)
    {
        int b = Mathf.Clamp(planet, 0, 3) * 4, count = 0;
        for (int i = 0; i < 4; i++)
        {
            if (!spotTried[b + i]) { spotTried[b + i] = true; SfxFile.TryLoad("spot_" + (b / 4) + "_" + i, out spotClips[b + i]); }
            if (spotClips[b + i] != null) count++;
        }
        if (count == 0) return;
        int pick = -1;
        for (int t = 0; t < 8 && pick < 0; t++)
        {
            int k = b + Random.Range(0, 4);
            if (spotClips[k] != null && (k != spotLast || count == 1)) pick = k;
        }
        if (pick < 0) return;
        spotLast = pick;
        // 비어 있는 소스, 없으면 더 오래 재생된 쪽을 쓴다
        int si = !spot[0].isPlaying ? 0 : !spot[1].isPlaying ? 1 : (spot[0].time > spot[1].time ? 0 : 1);
        var s = spot[si];
        s.Stop();
        s.clip = spotClips[pick];
        s.panStereo = Random.Range(-0.75f, 0.75f);   // 왼쪽·오른쪽 어딘가 먼 곳에서
        s.pitch = 1f + Random.Range(-0.05f, 0.05f);
        spotVol[si] = SpotLevel * Random.Range(0.5f, 1f);
        s.volume = Mathf.Clamp01(spotVol[si] * spotFade * Mathf.Clamp01(Master) * pauseMul);
        s.Play();
    }

    // ---------------- 장면 음악: 엔딩 곡·미지의 행성 앰비언스 ----------------
    // 행성 배경음악(MusicFor)과 따로 도는 소스 하나. StreamingAssets/Audio/music/{file}.mp3 를 읽어 튼다.
    //  - ending.mp3 (약 2분 34초, 2026-12-16 VARCO Sound로 새로 만든 곡: 슬프게 시작해 따뜻하게 끝난다): 미지의 행성 착륙(UnknownPlanet.cs)부터 탑·잔해·지구 귀환(Travel.cs)·노바 마지막 대사·크레딧까지
    //    한 소스에서 끊기지 않고 이어진다 (중간에 크기만 ScoreTo/PlayScore로 바꾼다). 곡 끝까지 가지 않고 숨 고르는 자리에서
    //    앞쪽 숨 자리로 돌아가 반복한다 (EndingLoopEnd → EndingLoopStart). 타이틀로 가면 숨 자리에 맞춰 줄어든다(TitleMusic.cs)
    //  - unknown_amb.mp3: 예전 미지의 행성 앰비언스. 지금은 쓰지 않는다 (파일은 남겨 둔다)
    // 다른 곡을 부르면 지금 곡을 ScoreSwapFade초에 줄인 뒤 바꾼다. 다 줄어 멈추면 곡을 메모리에서 내린다
    const float ScoreSwapFade = 1.2f;
    static float ScoreLevel(string file)
    {
        switch (file)
        {
            case "ending": return 0.30f;        // 행성 음악(0.16)보다 크게: 이 곡이 장면의 주인공이다 (새 곡이 평균 1.2dB 커서 0.34 → 0.30)
            case "unknown_amb": return 0.30f;   // (지금은 쓰지 않는다)
        }
        return 0.3f;
    }
    static AudioSource score;
    static AudioClip scoreClip;
    static string scoreFile, scoreWant;   // 지금 소스에 걸린 곡 / 틀어야 할 곡 (null이면 끈다)
    static bool scoreLoading, scoreLoop;
    static float scoreGain, scoreTarget, scoreFadeIn = 3f, scoreFadeOut = 2f;
    // 엔딩 곡 반복: EndingLoopEnd초(숨 자리 142초, -28.2dB)에 닿으면 EndingLoopStart초(숨 자리 45.25초, -30.6dB)로 돌아간다.
    // 슬픈 첫머리(0~45초)는 한 번만 나오고, 그 뒤로는 따뜻해지는 뒷부분만 되풀이한다.
    // 둘 다 곡이 가장 조용한 골짜기라 이음이 들리지 않게 하려는 것이고, 넘어가는 순간만 ScoreLoopDip초 동안 살짝 낮췄다 올린다(딸깍 소리 방지).
    // 곡을 바꾸면 Tools/sound_levels.py로 숨 자리를 다시 재고 TitleMusic.cs EndingMusicBreaths와 함께 고친다 (Docs/사운드_크기표.md)
    public static float EndingLoopStart = 45.25f, EndingLoopEnd = 142f;
    public static float ScoreLoopDip = 0.25f, ScoreLoopDipLevel = 0.35f;
    static float scoreJumpAge = 99f;   // 마지막으로 반복 지점을 넘어간 뒤 흐른 시간
    static bool ScoreLoopRegion(string file, out float from, out float to)
    {
        from = EndingLoopEnd; to = EndingLoopStart;
        return file == "ending" && EndingLoopEnd > EndingLoopStart + 5f;
    }

    // 장면 음악을 튼다 (이미 같은 곡이면 크기만 바꾼다). level01: 이 곡 기본 크기에 곱하는 값
    public static void PlayScore(string file, float level01 = 1f, float fadeIn = 3f, bool loop = false)
    {
        if (!Ready || string.IsNullOrEmpty(file)) return;
        try
        {
            if (score == null)
            {
                var go = new GameObject("Score"); go.transform.SetParent(root.transform, false);
                score = NewSource(go, false);
            }
            scoreWant = file;
            scoreLoop = loop;
            scoreTarget = Mathf.Clamp01(level01);
            scoreFadeIn = Mathf.Max(0.05f, fadeIn);
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    // 지금 장면 음악의 크기만 바꾼다 (예: 지구 도착 때 작게 → 크레딧과 함께 크게)
    public static void ScoreTo(float level01, float fade)
    {
        scoreTarget = Mathf.Clamp01(level01);
        scoreFadeIn = scoreFadeOut = Mathf.Max(0.05f, fade);
    }

    // 장면 음악을 fadeOut초에 걸쳐 줄인 뒤 멈춘다. file을 주면 그 곡이 걸려 있을 때만 끈다
    public static void StopScore(float fadeOut = 2f, string file = null)
    {
        if (file != null && scoreWant != file) return;
        scoreWant = null;
        scoreTarget = 0f;
        scoreFadeOut = Mathf.Max(0.05f, fadeOut);
    }

    public static bool ScorePlaying(string file) => scoreWant == file && score != null && score.isPlaying;
    // 지금 걸린 장면 음악의 재생 위치(초). 그 곡이 아니거나 멈춰 있으면 -1 (엔딩 곡을 곡 구조에 맞춰 끊을 때 쓴다)
    public static float ScoreTime(string file) => scoreFile == file && score != null && score.isPlaying ? score.time : -1f;
    // 장면 음악이 아직 들리는가 (줄어드는 중 포함). 타이틀 곡이 엔딩 곡과 겹치지 않게 기다릴 때 쓴다
    public static bool ScoreAudible => score != null && score.isPlaying && scoreGain > 0.01f;

    static System.Collections.IEnumerator LoadScoreCo(string file)
    {
        string url = System.IO.Path.Combine(Application.streamingAssetsPath, "Audio", "music", file + ".mp3");
        if (!url.Contains("://")) url = "file:///" + url.Replace('\\', '/');
        using (var req = UnityEngine.Networking.UnityWebRequestMultimedia.GetAudioClip(url, AudioType.MPEG))
        {
            if (req.downloadHandler is UnityEngine.Networking.DownloadHandlerAudioClip dh) dh.compressed = true;   // 행성 음악과 같은 이유 (풀어 두면 40MB가 넘는다)
            yield return req.SendWebRequest();
            scoreLoading = false;
            if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success)
            {
                GameLog.Write("[Sfx] 장면 음악을 읽지 못했습니다: " + file + " (" + req.error + ")");
                if (scoreWant == file) scoreWant = null;   // 다시 시도하지 않는다 (조용히 넘어간다)
                yield break;
            }
            var clip = UnityEngine.Networking.DownloadHandlerAudioClip.GetContent(req);
            if (clip == null) { if (scoreWant == file) scoreWant = null; yield break; }
            clip.name = "score_" + file;
            if (scoreWant != file) { Object.Destroy(clip); yield break; }   // 읽는 사이에 다른 곡이 됐거나 꺼졌다
            if (scoreClip != null && scoreClip != clip) { if (score != null) score.Stop(); Object.Destroy(scoreClip); }
            scoreClip = clip;
            scoreFile = file;
            scoreGain = 0f;
            score.clip = clip;
            score.loop = scoreLoop;
            score.volume = 0f;
            score.Play();
        }
    }

    static void TickScore(float dt, float m)
    {
        if (score == null) return;
        bool wrong = scoreFile != null && scoreFile != scoreWant;   // 꺼야 하거나 다른 곡으로 바꿔야 한다
        if (wrong)
        {
            float rate = scoreWant == null ? scoreFadeOut : ScoreSwapFade;
            scoreGain = Mathf.MoveTowards(scoreGain, 0f, dt / rate);
            if (scoreGain <= 0f)
            {
                score.Stop();
                score.clip = null;
                if (scoreClip != null) Object.Destroy(scoreClip);
                scoreClip = null;
                scoreFile = null;
            }
        }
        else if (scoreFile == null && scoreWant != null)
        {
            if (!scoreLoading && runner != null) { scoreLoading = true; runner.StartCoroutine(LoadScoreCo(scoreWant)); }
        }
        else if (scoreFile != null)
        {
            if (!score.isPlaying && !scoreLoop && !paused) { scoreWant = null; }   // 끝까지 들었다 (다음 Tick에서 내린다)
            float rate = scoreGain < scoreTarget ? scoreFadeIn : scoreFadeOut;
            scoreGain = Mathf.MoveTowards(scoreGain, scoreTarget, dt / rate);
            score.loop = scoreLoop;
        }
        // 반복 구간: 끝 숨 자리에 닿으면 앞 숨 자리로 넘어간다 (AudioSource.loop는 곡 맨 끝 → 맨 앞이라 쓰지 않는다)
        float dip = 1f;
        scoreJumpAge += dt;
        if (scoreFile != null && score.isPlaying && ScoreLoopRegion(scoreFile, out float jumpAt, out float jumpTo))
        {
            float tm = score.time;
            if (tm >= jumpAt)
            {
                score.time = jumpTo;
                scoreJumpAge = 0f;
                GameLog.Write("[Sfx] 엔딩 곡 반복: " + jumpAt.ToString("0.#") + "초 → " + jumpTo.ToString("0.#") + "초");
            }
            else if (tm > jumpAt - ScoreLoopDip) dip = Mathf.Lerp(1f, ScoreLoopDipLevel, (tm - (jumpAt - ScoreLoopDip)) / ScoreLoopDip);
            if (scoreJumpAge < ScoreLoopDip * 2f) dip = Mathf.Min(dip, Mathf.Lerp(ScoreLoopDipLevel, 1f, scoreJumpAge / (ScoreLoopDip * 2f)));
        }
        float g = Mathf.Sin(Mathf.Clamp01(scoreGain) * Mathf.PI * 0.5f);
        score.volume = Mathf.Clamp01(g * dip * ScoreLevel(scoreFile) * m * pauseMul);
    }

    // ---------------- 계속 깔리는 효과음 하나 (예: 눈보라 바람 blizzard_wind) ----------------
    // SetLoop("blizzard_wind", true)로 켜고 SetLoop("blizzard_wind", false)로 끈다 (0.8초에 걸쳐 커지고 줄어든다).
    // 다른 id로 켜면 지금 소리를 바꾼다. 재해 담당 코드가 부른다. 행성을 떠나거나 타이틀로 가면(StopAmbience) 함께 줄어든다
    const float LoopFade = 0.8f;
    static AudioSource loopSrc;
    static string loopId;
    static float loopGain, loopTarget, loopVol = 1f;

    public static void SetLoop(string id, bool on, float vol = 1f)
    {
        if (!Ready || string.IsNullOrEmpty(id)) return;
        try
        {
            if (!on) { if (loopId == id) loopTarget = 0f; return; }
            if (loopSrc == null)
            {
                var go = new GameObject("Loop"); go.transform.SetParent(root.transform, false);
                loopSrc = NewSource(go, true);
            }
            if (loopId != id || !loopSrc.isPlaying)
            {
                var clip = GetClip(id);
                if (clip == null) return;
                loopSrc.Stop();
                loopSrc.clip = clip;
                loopSrc.Play();
                loopSrc.time = Random.Range(0f, clip.length * 0.9f);
                if (loopId != id) loopGain = 0f;
                loopId = id;
            }
            loopVol = vol;
            loopTarget = 1f;
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    static void TickLoop(float dt, float m)
    {
        if (loopSrc == null) return;
        if (ambPlanet < 0) loopTarget = 0f;   // 행성을 떠났다 (이륙·타이틀)
        loopGain = Mathf.MoveTowards(loopGain, loopTarget, dt / LoopFade);
        loopSrc.volume = Mathf.Clamp01(loopGain * loopVol * BaseVol(loopId) * m * pauseMul);
        if (loopGain <= 0f && loopSrc.isPlaying) loopSrc.Stop();
    }

    public static void SetPaused(bool p)
    {
        paused = p;
    }

    public static void TravelLoop(bool on)
    {
        if (!Ready || travel == null) return;
        try
        {
            travelOn = on;
            if (on && !travel.isPlaying)
            {
                if (travelClip == null && !SfxFile.TryLoad("travel_loop", out travelClip)) travelClip = SynthTravel();   // 바르코 워프 루프 파일 우선
                travel.clip = travelClip;
                travelGain = 0f;
                travel.volume = 0f;
                travel.Play();
                travel.time = Random.Range(0f, travelClip.length * 0.9f);
            }
        }
        catch (System.Exception e) { LogOnce(e); }
    }

    public static void TravelSpeed(float k01)
    {
        travelKTarget = Mathf.Clamp01(k01);
    }

    // ---------------- 내부: 재생/믹스 ----------------

    static AudioSource NewSource(GameObject go, bool loop)
    {
        var s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.loop = loop;
        s.spatialBlend = 0f;
        s.dopplerLevel = 0f;
        s.volume = loop ? 0f : 1f;
        return s;
    }

    static void EnsureListener(Camera cam)
    {
        if (Object.FindAnyObjectByType<AudioListener>() != null) return;
        var go = cam != null ? cam.gameObject : root;
        if (go != null) go.AddComponent<AudioListener>();
    }

    // id별 최소 재생 간격: 긴 소리가 겹치거나 연타로 피로해지지 않게 막는다
    static float MinGap(string id)
    {
        switch (id)
        {
            case "fail": return 0.6f;          // 경보음 (파일 0.7초, 추락 컷신은 0.75초 간격으로 울린다)
            case "fanfare": return 2.0f;       // 축하음 (파일 3.5초)
            case "scan_cooldown": return 0.4f; // E 연타
            case "ui_move": return 0.08f;      // 휠 연타
            // 재해·엔딩 (VARCO Sound 파일, 2026-12-15). 같은 소리가 겹쳐 쌓이지 않게
            case "hazard_warn": return 1.2f;    // 경고 사이렌 (파일 2.2초)
            case "hazard_start": return 1.5f;   // 재해 시작 울림 (3.5초)
            case "meteor_whistle": return 0.25f; // 운석 낙하음 (1.25초로 잘랐다: 낙하 1.1초에 맞춤. 여러 개가 연달아 떨어진다)
            case "meteor_boom": return 0.2f;    // 운석 충돌 (3.6초)
            case "thunder": return 0.35f;       // 번개 (3.8초)
            case "erupt_roar": return 0.6f;     // 분출 굉음 (3.4초)
            case "blizzard_wind": return 2.5f;  // 눈보라 바람 (5.2초 루프 파일. 계속 깔려면 SetLoop)
            case "tower_on": return 0.5f;       // 신호탑 켜짐 (2.6초)
            case "tower_final": return 3f;      // 마지막 신호탑 (4.2초, 정점 2.55초)
            case "shatter_big": return 0.12f;   // 광물이 깨지는 큰 소리 (1.3초. 광역 채굴로 여러 개가 한꺼번에 깨질 때 쌓이지 않게)
            case "jump": return 0.25f;          // 점프 (0.45초)
            case "jump_land": return 0.2f;      // 착지 (0.32초)
            default: return 0.03f;
        }
    }

    // 같은 id 재호출을 최소 간격 안에서 무시
    static bool Gate(string id)
    {
        float now = Time.realtimeSinceStartup;
        if (lastPlay.TryGetValue(id, out float t) && now - t < MinGap(id) && now >= t) return false;
        lastPlay[id] = now;
        return true;
    }

    // 소리 우선순위: 풀이 다 차면 우선순위가 같거나 낮은 소리만 빼앗는다 (더 중요한 소리는 끊지 않는다)
    const int PrioLow = 0, PrioNormal = 1, PrioHazard = 2, PrioHit = 3;
    static int Prio(string id)
    {
        switch (id)
        {
            case "pick_hit": case "pick_hit_b": case "rock_impact": case "rock_impact_b":
            case "shatter_big": case "drill_hit":
                return PrioHit;                     // 채굴 타격·광물 깨짐: 손맛의 중심
            case "hazard_warn": case "hazard_start": case "meteor_whistle": case "meteor_boom":
            case "thunder": case "erupt_roar": case "tower_on": case "tower_final":
                return PrioHazard;                  // 재해 경고·충격, 엔딩 신호탑
            case "ui_move": case "type": case "pick_miss":
                return PrioLow;
        }
        return PrioNormal;
    }

    static void PlayClip(AudioClip clip, float vol, float jitter, float pitch = 1f, int prio = PrioNormal)
    {
        if (clip == null) return;
        int si = -1;
        for (int i = 0; i < pool.Length; i++)
            if (pool[i] != null && !pool[i].isPlaying) { si = i; break; }
        if (si < 0)
        {
            // 모두 사용 중이면: 우선순위가 가장 낮은 소리 중에서 가장 많이 진행된(곧 끝날) 소스를 뺏는다.
            // 새 소리보다 중요한 소리만 나고 있으면 새 소리를 내지 않는다
            int bestPrio = int.MaxValue;
            float best = -1f;
            for (int i = 0; i < pool.Length; i++)
            {
                var p = pool[i];
                if (p == null || p.clip == null) continue;
                int pp = poolPrio[i];
                if (pp > prio) continue;
                float prog = p.time / Mathf.Max(0.001f, p.clip.length);
                if (pp < bestPrio || (pp == bestPrio && prog > best)) { bestPrio = pp; best = prog; si = i; }
            }
        }
        if (si < 0) return;
        var s = pool[si];
        s.Stop();
        s.clip = clip;
        s.priority = 128 - prio * 24;   // 유니티 음성 우선순위 (작을수록 중요): 장치의 실제 음성 수가 모자랄 때도 같은 순서를 따른다
        poolPrio[si] = prio;
        s.volume = Mathf.Clamp01(vol * Mathf.Clamp01(Master) * (paused ? 0.7f : 1f));
        s.pitch = pitch + Random.Range(-jitter, jitter);
        s.Play();
    }

    // 소리 쪽 오류는 게임을 멈추지 않고 game_log.txt에 남긴다. 같은 오류(종류 + 메시지 + 처음 난 자리)는 한 번만 적는다
    static readonly HashSet<string> loggedErrors = new HashSet<string>();
    internal static void LogOnce(System.Exception e, [System.Runtime.CompilerServices.CallerMemberName] string where = "")
    {
        if (e == null) return;
        string key = where + "|" + e.GetType().Name + "|" + e.Message;
        if (loggedErrors.Count > 64 || !loggedErrors.Add(key)) return;
        try { GameLog.Write("[Sfx] " + where + " 오류 (같은 오류는 한 번만 적음): " + e.GetType().Name + ": " + e.Message); }
        catch (System.Exception) { }   // 기록 실패는 무시한다 (소리 때문에 게임이 멈추지 않게)
    }

    // id별 기본 믹스 레벨 (효과음은 또렷하게, UI는 작게).
    // 파일은 모두 같은 크기(효과음 RMS -18dB 안팎, UI -22~-24dB, 루프 -22dB)로 맞춰 두었으므로 여기서는 역할별 비중만 정한다.
    // 파일 길이도 연출에 맞췄다: 곡괭이 0.45초(0.5초마다 타격), 스캔 1.2초(고리 0.9초), 기지 건설 1.9초(커지는 1.4초), 강화 1.4초
    static float BaseVol(string id)
    {
        switch (id)
        {
            case "pick_hit": return 0.85f;     // 채굴 타격은 게임의 중심 손맛이라 가장 크게
            case "pick_hit_b": return 0.85f;
            case "pick_miss": return 0.35f;
            case "rock_impact": case "rock_impact_b": return 0.55f;   // 타격음 아래에 깔리는 묵직한 바위 소리 (VARCO)
            case "drill_hit": return 0.6f;                              // 채굴 드릴이 파고드는 소리 (VARCO)
            case "scan_fire": return 0.6f;
            case "scan_find": return 0.75f;
            case "scan_cooldown": return 0.45f;
            case "cargo_full": return 0.55f;
            case "submit": return 0.6f;
            case "upgrade": return 0.6f;
            case "fanfare": return 0.7f;
            case "build": return 0.7f;
            case "fail": return 0.5f;
            case "ui_move": return 0.35f;
            case "ui_confirm": return 0.45f;
            case "takeoff": return 0.65f;
            case "land": return 0.65f;
            // 재해·엔딩 (VARCO 파일 12개를 활성 RMS로 다시 맞췄다, 2026-12-15: 일회성 -18dB, 경고 사이렌 -16dB, 눈보라 루프 -22dB,
            // 점프 -23dB·착지 -24dB, 마지막 탑만 -15dB). 실효 크기 = 파일 활성 RMS + BaseVol + 부르는 쪽 배율(dB),
            // 채굴 타격 약 -16.4dB, 발걸음 약 -29dB 기준. 표와 측정 방법: Docs/사운드_크기표.md (Tools/sound_levels.py)
            case "hazard_warn": return 1f;      // 실효 -16dB, 2.2초 이어지는 사이렌: 채굴 타격(-16.4)보다 또렷하게
            case "hazard_start": return 0.8f;   // 파일 -18dB × 0.8 = -19.9dB. 부르는 쪽 배율은 1(기본값)이어야 -20dB가 된다 (0.6을 곱하면 -24.4dB)
            case "meteor_whistle": return 0.6f; // -22dB (가까울수록 크게: 부르는 쪽 0.12~0.5배)
            case "meteor_boom": return 0.85f;   // -19dB (거리 배율은 부르는 쪽)
            case "thunder": return 0.8f;
            case "erupt_roar": return 0.85f;
            case "blizzard_wind": return 0.6f;  // 루프 -22dB × 0.6 = -26.4dB: 바람이 깔리되 발걸음·대사를 덮지 않게
            case "tower_on": return 0.75f;      // -20.5dB
            case "tower_final": return 1f;      // 실효 -15dB: 엔딩 클라이맥스. 파일을 다시 다듬었다(2026-12-15, 원본 Backup_Assets/sfx_원본_2026-12-15):
                                                // 몸통 -17.3dB는 그대로, 정점(2.6초) 100ms -7.4dB로 몸통보다 약 10dB 크게(전 3.4dB), 정점 직전 2.3초에 살짝 숨을 죽인다.
                                                // 정점에서 배경 소리를 덕킹한다(UnknownPlanet.cs). 볼륨 상한(1)에 닿아 더 키우려면 파일을 키운다
            case "shatter_big": return 0.6f;    // -22.4dB: 깨짐 합성음(harvest) 위에 겹쳐 깔린다
            case "jump": return 0.5f;           // -29dB: 발걸음(-29dB)과 같은 크기
            case "jump_land": return 0.45f;     // -31dB: 점프보다 조금 작게
        }
        return 0.5f;
    }

    // ---------------- 덕킹: 큰 순간(마지막 신호탑 등)에 배경 소리(환경음·음악·장면 음악)를 잠깐 낮춘다 ----------------
    // level: 낮춘 크기 배율(0~1), hold: 낮춘 채 유지(초), attack/release: 내려가고 돌아오는 시간(초). 효과음은 건드리지 않는다
    static float duckLevel = 1f, duckStart = -100f, duckAttack = 0.1f, duckHold, duckRelease = 1f;
    public static void Duck(float level, float hold, float attack = 0.12f, float release = 1.2f)
    {
        duckLevel = Mathf.Clamp01(level);
        duckHold = Mathf.Max(0f, hold);
        duckAttack = Mathf.Max(0.01f, attack);
        duckRelease = Mathf.Max(0.01f, release);
        duckStart = Time.unscaledTime;
    }
    static float DuckMul()
    {
        float t = Time.unscaledTime - duckStart;
        if (t < 0f) return 1f;
        if (t < duckAttack) return Mathf.Lerp(1f, duckLevel, t / duckAttack);
        t -= duckAttack;
        if (t < duckHold) return duckLevel;
        t -= duckHold;
        if (t < duckRelease) return Mathf.Lerp(duckLevel, 1f, Mathf.SmoothStep(0f, 1f, t / duckRelease));
        return 1f;
    }

    // 매 프레임: 페이드/일시정지/비행 루프 반영 (timeScale 영향 없음)
    internal static void Tick(float dt)
    {
        if (!Ready) return;
        float m = Mathf.Clamp01(Master);
        float bg = m * DuckMul();   // 배경 소리(환경음·음악·장면 음악)에만 덕킹을 곱한다
        pauseMul = Mathf.MoveTowards(pauseMul, paused ? 0.3f : 1f, dt * 3f);

        if (amb != null)
        {
            for (int k = 0; k < 2; k++)
            {
                var s = amb[k];
                if (s == null) continue;
                ambGain[k] = Mathf.MoveTowards(ambGain[k], ambTarget[k], dt / AmbFade);
                // 등전력 크로스페이드
                float g = Mathf.Sin(ambGain[k] * Mathf.PI * 0.5f);
                s.volume = g * AmbLevel * bg * pauseMul;
                if (ambGain[k] <= 0f && ambTarget[k] <= 0f && s.isPlaying) s.Stop();
            }
        }

        if (travel != null)
        {
            travelGain = Mathf.MoveTowards(travelGain, travelOn ? 1f : 0f, dt / 0.35f);
            travelK = Mathf.MoveTowards(travelK, travelKTarget, dt * 2.5f);
            travel.volume = travelGain * Mathf.Lerp(0.15f, 0.45f, travelK) * m * pauseMul;
            travel.pitch = Mathf.Lerp(0.75f, 1.5f, travelK);
            if (travelLpf != null) travelLpf.cutoffFrequency = Mathf.Lerp(600f, 9000f, travelK * travelK);
            if (!travelOn && travelGain <= 0f && travel.isPlaying) travel.Stop();
        }

        TickMusic(dt, bg);
        TickSpots(dt, bg);
        TickScore(dt, bg);
        TickLoop(dt, m);
    }

    static AudioClip GetCached(string id, System.Func<float[]> synth)
    {
        if (cache.TryGetValue(id, out var c) && c != null) return c;
        c = Make(id, synth(), 0.9f, true);
        cache[id] = c;
        return c;
    }

    static AudioClip GetClip(string id)
    {
        if (cache.TryGetValue(id, out var c) && c != null) return c;
        // 생성해 둔 효과음 파일이 있으면 그것을 쓴다 (없으면 아래 합성음)
        if (SfxFile.TryLoad(id, out var fileClip)) { cache[id] = fileClip; return fileClip; }
        float[] d;
        switch (id)
        {
            case "pick_hit": d = SynthPickHit(); break;
            case "pick_miss": d = SynthPickMiss(); break;
            case "scan_fire": d = SynthScanFire(); break;
            case "scan_find": d = SynthScanFind(); break;
            case "scan_cooldown": d = SynthScanCooldown(); break;
            case "cargo_full": d = SynthCargoFull(); break;
            case "submit": d = SynthSubmit(); break;
            case "upgrade": d = SynthUpgrade(); break;
            case "fanfare": d = SynthFanfare(); break;
            case "build": d = SynthBuild(); break;
            case "fail": d = SynthFail(); break;
            case "ui_move": d = SynthUiMove(); break;
            case "ui_confirm": d = SynthUiConfirm(); break;
            case "takeoff": d = SynthTakeoff(); break;
            case "land": d = SynthLand(); break;
            default: return null;
        }
        c = Make(id, d, 0.9f, true);
        cache[id] = c;
        return c;
    }

    // ---------------- 합성 도구 ----------------

    static uint seed = 0x9E3779B9u;
    static float Rnd() // -1..1 화이트 노이즈
    {
        seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
        return (seed & 0xFFFFFF) / 8388608f - 1f;
    }
    static float Rnd01() => (Rnd() + 1f) * 0.5f;
    static float[] Buf(float sec) => new float[Mathf.Max(1, (int)(sec * SR))];
    // 선형 어택 후 지수 감쇠
    static float Env(float t, float a, float tau)
    {
        if (t < 0f) return 0f;
        return t < a ? t / a : Mathf.Exp(-(t - a) / tau);
    }
    static float Soft(float x) => x / (1f + Mathf.Abs(x));

    // 벨 음색 한 음을 버퍼에 더한다
    static void AddBell(float[] d, float start, float f, float amp, float tau)
    {
        int s0 = (int)(start * SR);
        for (int i = Mathf.Max(0, s0); i < d.Length; i++)
        {
            float t = (i - s0) / (float)SR;
            float e = Env(t, 0.003f, tau);
            if (e < 0.0005f && t > 0.01f) break;
            float v = Mathf.Sin(TAU * f * t) + 0.3f * Mathf.Sin(TAU * 2f * f * t) * Mathf.Exp(-t / (tau * 0.5f))
                      + 0.12f * Mathf.Sin(TAU * 2.76f * f * t) * Mathf.Exp(-t / (tau * 0.3f));
            d[i] += v * e * amp;
        }
    }

    // 짧은 노이즈 버스트를 더한다 (하이패스 컷오프 지정)
    static void AddNoiseBurst(float[] d, float start, float hpHz, float amp, float tau)
    {
        var hp = new Bq().HP(hpHz, 0.7f);
        int s0 = (int)(start * SR);
        for (int i = Mathf.Max(0, s0); i < d.Length; i++)
        {
            float t = (i - s0) / (float)SR;
            float e = Env(t, 0.0005f, tau);
            if (e < 0.0005f && t > 0.01f) break;
            d[i] += hp.P(Rnd()) * e * amp;
        }
    }

    // 피크 정규화 + 가장자리 클릭 방지 후 클립 생성
    static AudioClip Make(string name, float[] d, float peak, bool fadeEdges)
    {
        float m = 0f;
        for (int i = 0; i < d.Length; i++) { float a = Mathf.Abs(d[i]); if (a > m) m = a; }
        float k = m > 1e-6f ? peak / m : 0f;
        for (int i = 0; i < d.Length; i++) d[i] *= k;
        if (fadeEdges)
        {
            int fi = Mathf.Min(d.Length / 8, 16);
            for (int i = 0; i < fi; i++) d[i] *= i / (float)fi;
            int fo = Mathf.Min(d.Length / 4, SR * 5 / 1000);
            for (int i = 0; i < fo; i++) d[d.Length - 1 - i] *= i / (float)fo;
        }
        var c = AudioClip.Create("sfx_" + name, d.Length, 1, SR, false);
        c.SetData(d, 0);
        return c;
    }

    // 루프용: 끝 X초를 시작부에 등전력 크로스페이드해 이음매를 없앤다
    static float[] Loopify(float[] g, float loopSec, float xSec)
    {
        int ln = (int)(loopSec * SR), xn = (int)(xSec * SR);
        var o = new float[ln];
        System.Array.Copy(g, o, ln);
        for (int i = 0; i < xn; i++)
        {
            float a = i / (float)xn;
            o[i] = g[i] * Mathf.Sin(a * Mathf.PI * 0.5f) + g[ln + i] * Mathf.Cos(a * Mathf.PI * 0.5f);
        }
        return o;
    }

    // RBJ 바이쿼드 필터
    class Bq
    {
        float b0, b1, b2, a1, a2, x1, x2, y1, y2;
        void Set(float nb0, float nb1, float nb2, float a0, float na1, float na2)
        {
            b0 = nb0 / a0; b1 = nb1 / a0; b2 = nb2 / a0; a1 = na1 / a0; a2 = na2 / a0;
        }
        static void W(float f, float q, out float cs, out float al)
        {
            f = Mathf.Clamp(f, 20f, SR * 0.45f);
            float w = TAU * f / SR;
            cs = Mathf.Cos(w); al = Mathf.Sin(w) / (2f * Mathf.Max(0.05f, q));
        }
        public Bq LP(float f, float q) { W(f, q, out var c, out var a); Set((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + a, -2 * c, 1 - a); return this; }
        public Bq HP(float f, float q) { W(f, q, out var c, out var a); Set((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + a, -2 * c, 1 - a); return this; }
        public Bq BP(float f, float q) { W(f, q, out var c, out var a); Set(a, 0, -a, 1 + a, -2 * c, 1 - a); return this; }
        public float P(float x)
        {
            float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            return y;
        }
    }

    // ---------------- 효과음 합성 ----------------

    // 곡갱이 타격: 노이즈 버스트 + 1.8k/2.7kHz 금속 감쇠 + 80Hz 펀치 (몸통 0.12s)
    static float[] SynthPickHit()
    {
        var d = Buf(0.3f);
        var hp = new Bq().HP(1500f, 0.7f);
        float php = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            float noise = hp.P(Rnd()) * Env(t, 0.001f, 0.012f) * 0.8f;
            float metal = (Mathf.Sin(TAU * 1800f * t) * Mathf.Exp(-t / 0.07f)
                         + 0.7f * Mathf.Sin(TAU * 2700f * t) * Mathf.Exp(-t / 0.05f)
                         + 0.35f * Mathf.Sin(TAU * 4230f * t) * Mathf.Exp(-t / 0.03f)) * 0.45f * Mathf.Min(1f, t / 0.0008f);
            float f = 80f + 60f * Mathf.Exp(-t / 0.02f);
            php += TAU * f / SR;
            float punch = Mathf.Sin(php) * Env(t, 0.002f, 0.035f) * 0.9f;
            d[i] = noise + metal + punch;
        }
        return d;
    }

    // 헛타격: 저역 노이즈 툭 + 140->90Hz 둔탁음
    static float[] SynthPickMiss()
    {
        var d = Buf(0.14f);
        var lp = new Bq().LP(600f, 0.7f);
        float ph = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            ph += TAU * (90f + 50f * Mathf.Exp(-t / 0.02f)) / SR;
            d[i] = lp.P(Rnd()) * Env(t, 0.002f, 0.025f) + Mathf.Sin(ph) * Env(t, 0.002f, 0.03f) * 0.6f;
        }
        return d;
    }

    // 스캔 발사: 300->1600Hz 지수 상승 사인 스윕 + 트레몰로
    static float[] SynthScanFire()
    {
        var d = Buf(0.6f);
        float ph = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            float u = Mathf.Min(t / 0.5f, 1f);
            float f = 300f * Mathf.Pow(1600f / 300f, u);
            ph += TAU * f / SR;
            float env = Mathf.Min(1f, t / 0.02f) * (t > 0.45f ? Mathf.Max(0f, 1f - (t - 0.45f) / 0.15f) : 1f);
            float trem = 1f + 0.15f * Mathf.Sin(TAU * 18f * t);
            d[i] = (Mathf.Sin(ph) + 0.3f * Mathf.Sin(2f * ph)) * env * trem;
        }
        return d;
    }

    // 스캔 발견: 1320 -> 1760Hz 두 번의 벨 핑
    static float[] SynthScanFind()
    {
        var d = Buf(0.6f);
        AddBell(d, 0f, 1320f, 0.8f, 0.12f);
        AddBell(d, 0.12f, 1760f, 1f, 0.15f);
        return d;
    }

    // 스캔 쿨다운: 200Hz 삼각파 짧은 블립 (저역 통과)
    static float[] SynthScanCooldown()
    {
        var d = Buf(0.14f);
        var lp = new Bq().LP(1500f, 0.7f);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            float tri = 2f / Mathf.PI * Mathf.Asin(Mathf.Sin(TAU * 200f * t));
            d[i] = lp.P(tri) * Env(t, 0.003f, 0.03f);
        }
        return d;
    }

    // 화물 가득: 660 -> 440Hz 하강 2음 (부드러운 사각파)
    static float[] SynthCargoFull()
    {
        var d = Buf(0.45f);
        var lp = new Bq().LP(2500f, 0.7f);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            float v = 0f;
            for (int n = 0; n < 2; n++)
            {
                float st = n * 0.18f, f = n == 0 ? 660f : 440f, tt = t - st;
                if (tt < 0f) continue;
                float w = TAU * f * tt;
                v += (Mathf.Sin(w) + Mathf.Sin(3f * w) / 3f + Mathf.Sin(5f * w) / 5f) * Env(tt, 0.005f, 0.09f);
            }
            d[i] = lp.P(v);
        }
        return d;
    }

    // 제출: C5-E5-G5-C6 상승 차임 + 동전 반짝임 노이즈
    static float[] SynthSubmit()
    {
        var d = Buf(0.85f);
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
        for (int n = 0; n < notes.Length; n++)
        {
            AddBell(d, n * 0.06f, notes[n], 0.7f, n == 3 ? 0.35f : 0.25f);
            AddNoiseBurst(d, n * 0.06f, 6000f, 0.15f, 0.04f);
        }
        return d;
    }

    // 업그레이드: 저음 상승 스윕 + 디튠 쌍 아르페지오(G4~C6) 반짝임
    static float[] SynthUpgrade()
    {
        var d = Buf(1.0f);
        float ph = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            if (t > 0.3f) break;
            ph += TAU * (200f + 600f * (t / 0.3f)) / SR;
            d[i] += Mathf.Sin(ph) * Mathf.Sin(Mathf.PI * t / 0.3f) * 0.25f;
        }
        float[] notes = { 392f, 523.25f, 659.25f, 783.99f, 1046.5f };
        for (int n = 0; n < notes.Length; n++)
        {
            float st = 0.05f + n * 0.07f;
            AddBell(d, st, notes[n], 0.45f, 0.3f);
            AddBell(d, st, notes[n] * 1.004f, 0.3f, 0.3f);
        }
        return d;
    }

    // 기지 강화 팡파레: C장조 상승 음형 3번 + 마지막에 C 화음을 길게 울린다
    static float[] SynthFanfare()
    {
        var d = Buf(2.6f);
        float[] notes = { 523.25f, 523.25f, 659.25f, 783.99f };   // C5 C5 E5 G5
        float[] starts = { 0.0f, 0.2f, 0.4f, 0.6f };
        for (int n = 0; n < notes.Length; n++)
        {
            float len = n == notes.Length - 1 ? 0.55f : 0.22f;
            AddBell(d, starts[n], notes[n], len, 0.35f);
            AddBell(d, starts[n], notes[n] * 2f, len * 0.6f, 0.15f);
        }
        // 마지막 화음: C5 E5 G5 C6
        float[] chord = { 523.25f, 659.25f, 783.99f, 1046.5f };
        for (int c = 0; c < chord.Length; c++) AddBell(d, 0.8f, chord[c], 1.6f, 0.22f);
        return d;
    }

    // 기지 건설: 90->40Hz 무거운 쿵 + 금속 클랭크 2회 + C장조 화음 스웰
    static float[] SynthBuild()
    {
        var d = Buf(1.25f);
        var lp = new Bq().LP(1200f, 0.7f);
        float ph = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            ph += TAU * (40f + 50f * Mathf.Exp(-t / 0.05f)) / SR;
            float thump = Mathf.Sin(ph) * Env(t, 0.002f, 0.08f);
            float impact = lp.P(Rnd()) * Env(t, 0.001f, 0.05f) * 0.6f;
            float clank = 0f;
            for (int c = 0; c < 2; c++)
            {
                float tt = t - c * 0.18f, s = c == 0 ? 1f : 1.12f;
                if (tt < 0f) continue;
                clank += (Mathf.Sin(TAU * 520f * s * tt) + 0.7f * Mathf.Sin(TAU * 830f * s * tt) + 0.4f * Mathf.Sin(TAU * 1370f * s * tt))
                         * Env(tt, 0.001f, 0.15f) * (c == 0 ? 0.3f : 0.22f);
            }
            float chord = 0f;
            float tc = t - 0.35f;
            if (tc > 0f)
            {
                float e = Env(tc, 0.15f, 0.35f);
                chord = (Mathf.Sin(TAU * 261.63f * tc) + Mathf.Sin(TAU * 329.63f * tc) + Mathf.Sin(TAU * 392f * tc)) * e * 0.18f;
            }
            d[i] = thump + impact + clank + chord;
        }
        return d;
    }

    // 실패: 150Hz 디튠 버저 2회 (소프트 클립 후 저역 통과)
    static float[] SynthFail()
    {
        var d = Buf(0.3f);
        var lp = new Bq().LP(1200f, 0.7f);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            bool on = (t < 0.1f) || (t > 0.14f && t < 0.24f);
            float tt = t < 0.12f ? t : t - 0.14f;
            float g = on ? Mathf.Min(1f, tt / 0.005f) * Mathf.Min(1f, (0.1f - tt) / 0.01f) : 0f;
            float v = Soft(3f * Mathf.Sin(TAU * 150f * t)) + Soft(3f * Mathf.Sin(TAU * 151.5f * t));
            d[i] = lp.P(v * Mathf.Max(0f, g));
        }
        return d;
    }

    // UI 이동: 2kHz 짧은 틱 + 미세 클릭
    static float[] SynthUiMove()
    {
        var d = Buf(0.05f);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            d[i] = Mathf.Sin(TAU * 2000f * t) * Env(t, 0.001f, 0.012f) + Rnd() * Env(t, 0.0003f, 0.002f) * 0.3f;
        }
        return d;
    }

    // UI 확인: 880 -> 1320Hz 두 음
    static float[] SynthUiConfirm()
    {
        var d = Buf(0.22f);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            float v = 0f;
            for (int n = 0; n < 2; n++)
            {
                float tt = t - n * 0.06f, f = n == 0 ? 880f : 1320f;
                if (tt < 0f) continue;
                v += (Mathf.Sin(TAU * f * tt) + 0.2f * Mathf.Sin(TAU * 2f * f * tt)) * Env(tt, 0.002f, 0.05f);
            }
            d[i] = v;
        }
        return d;
    }

    // 이륙: 컷오프 200->1500Hz로 열리는 브라운 노이즈 굉음 + 45->110Hz 럼블 + 분사 히스
    static float[] SynthTakeoff()
    {
        var d = Buf(1.8f);
        var lp = new Bq(); var hp = new Bq().HP(3000f, 0.7f);
        float brown = 0f, ph = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            if ((i & 31) == 0) lp.LP(200f + 1300f * Mathf.Clamp01(t / 1.2f), 0.8f);
            float w = Rnd();
            brown = brown * 0.995f + w * 0.05f;
            float env = Mathf.Clamp01(t / 0.4f) * (t > 1.2f ? Mathf.Max(0f, 1f - (t - 1.2f) / 0.6f) : 1f);
            ph += TAU * (45f + 65f * Mathf.Clamp01(t / 1.5f)) / SR;
            d[i] = (lp.P(brown * 4f + w * 0.3f) + Mathf.Sin(ph) * 0.5f + hp.P(w) * 0.15f) * env;
        }
        return d;
    }

    // 착륙: 컷오프 2000->250Hz로 닫히는 하강 분사음 + 1.0s 지점 착지 쿵
    static float[] SynthLand()
    {
        var d = Buf(1.4f);
        var lp = new Bq(); var lp2 = new Bq().LP(900f, 0.7f);
        float brown = 0f, ph = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)SR;
            if ((i & 31) == 0) lp.LP(Mathf.Lerp(2000f, 250f, Mathf.Clamp01(t / 1.0f)), 0.8f);
            float w = Rnd();
            brown = brown * 0.995f + w * 0.05f;
            float env = Mathf.Clamp01(t / 0.1f) * Mathf.Lerp(1f, 0.4f, Mathf.Clamp01(t / 1.0f)) * (t > 1.0f ? Mathf.Max(0f, 1f - (t - 1.0f) / 0.4f) : 1f);
            float jet = lp.P(brown * 3f + w * 0.4f) * env;
            float thud = 0f, tt = t - 1.0f;
            if (tt >= 0f)
            {
                ph += TAU * (40f + 40f * Mathf.Exp(-tt / 0.03f)) / SR;
                thud = Mathf.Sin(ph) * Env(tt, 0.002f, 0.08f) + lp2.P(w) * Env(tt, 0.001f, 0.04f) * 0.5f;
            }
            d[i] = jet + thud;
        }
        return d;
    }

    // 광물 획득: 광물마다 기준음이 다른 상승 아르페지오 (0=C5, 1=E5, 2=A5 4음)
    static float[] SynthHarvest(int ore)
    {
        float[] bases = { 523.25f, 659.25f, 880f };
        float[] ratios = { 1f, 1.25f, 1.5f, 2f };
        int o = Mathf.Clamp(ore, 0, 2);   // 용암 결정(3번)은 보라 음색을 같이 쓴다
        int count = o == 2 ? 4 : 3;
        var d = Buf(0.65f);
        AddNoiseBurst(d, 0f, 5000f, 0.3f, 0.01f); // 집어 드는 '찰칵'
        for (int n = 0; n < count; n++)
            AddBell(d, 0.01f + n * 0.055f, bases[o] * ratios[n], n == count - 1 ? 0.8f : 0.6f, 0.18f);
        return d;
    }

    // 발걸음: 행성별 필터 (암석 저역툭 / 얼음 크런치 / 크리스탈 링 / 용암 부스러짐)
    static float[] SynthStep(int planet)
    {
        var d = Buf(0.14f);
        float ph = 0f;
        switch (planet)
        {
            case 0:
            {
                var lp = new Bq().LP(700f, 0.7f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += TAU * (70f + 40f * Mathf.Exp(-t / 0.015f)) / SR;
                    d[i] = lp.P(Rnd()) * Env(t, 0.002f, 0.025f) + Mathf.Sin(ph) * Env(t, 0.002f, 0.02f) * 0.5f;
                }
                break;
            }
            case 1:
            {
                var bp = new Bq().BP(3000f, 0.8f); var lp = new Bq().LP(400f, 0.7f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    float grain = Rnd01() > 0.7f ? 1f : 0.3f; // 크런치 입자
                    float w = Rnd();
                    d[i] = bp.P(w * grain) * Env(t, 0.002f, 0.035f) * 1.5f + lp.P(w) * Env(t, 0.002f, 0.02f) * 0.3f;
                }
                break;
            }
            case 2:
            {
                // 크리스탈: 날카로운 고음을 낮추고 저역 툭 소리를 섞어 부드럽게
                var bp = new Bq().BP(1100f, 1.0f); var lp = new Bq().LP(2500f, 0.7f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += TAU * (90f + 40f * Mathf.Exp(-t / 0.015f)) / SR;
                    float s = bp.P(Rnd()) * Env(t, 0.002f, 0.02f) * 0.8f
                            + (Mathf.Sin(TAU * 1500f * t) * 0.08f + Mathf.Sin(TAU * 2250f * t) * 0.03f) * Env(t, 0.003f, 0.04f)
                            + Mathf.Sin(ph) * Env(t, 0.002f, 0.02f) * 0.4f;
                    d[i] = lp.P(s);
                }
                break;
            }
            default:
            {
                var lp = new Bq().LP(450f, 0.7f); var lp2 = new Bq().LP(900f, 0.7f);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)SR;
                    ph += TAU * (60f + 30f * Mathf.Exp(-t / 0.015f)) / SR;
                    float w = Rnd();
                    d[i] = lp.P(w) * Env(t, 0.002f, 0.03f) + lp2.P(w) * Env(t - 0.02f, 0.002f, 0.02f) * 0.4f
                         + Mathf.Sin(ph) * Env(t, 0.002f, 0.025f) * 0.4f;
                }
                break;
            }
        }
        return d;
    }

    // ---------------- 루프 합성 ----------------

    // 행성별 앰비언스: 9초 루프 + 1초 크로스페이드 이음매
    static AudioClip SynthAmbience(int planet)
    {
        const float L = 9f, X = 1f;
        var g = Buf(L + X);
        seed = 0x1234567u + (uint)planet * 7919u;
        switch (planet)
        {
            case 0: AmbRock(g); break;
            case 1: AmbIce(g); break;
            case 2: AmbCrystal(g); break;
            default: AmbLava(g); break;
        }
        return Make("amb" + planet, Loopify(g, L, X), 0.8f, false);
    }

    // 암석: 저역 브라운 노이즈 바람 + 55Hz 드론 + 먼 곳 굴착기 삐걱임
    static void AmbRock(float[] g)
    {
        var lp = new Bq().LP(350f, 0.7f);
        float brown = 0f;
        float[] creakAt = { 1.5f + Rnd01() * 2f, 5.5f + Rnd01() * 2f };
        var bp = new Bq().BP(190f, 4f);
        for (int i = 0; i < g.Length; i++)
        {
            float t = i / (float)SR;
            brown = brown * 0.996f + Rnd() * 0.04f;
            float wind = lp.P(brown * 3f) * (0.7f + 0.3f * Mathf.Sin(TAU * 0.11f * t));
            float drone = (Mathf.Sin(TAU * 55f * t) * 0.12f + Mathf.Sin(TAU * 82.5f * t) * 0.05f) * (0.8f + 0.2f * Mathf.Sin(TAU * 0.07f * t));
            float creak = 0f;
            for (int c = 0; c < creakAt.Length; c++)
            {
                float tt = t - creakAt[c];
                if (tt < 0f || tt > 2.5f) continue;
                float f = 190f + 12f * Mathf.Sin(TAU * 5f * tt) + 30f * tt;
                creak += Soft(2f * Mathf.Sin(TAU * f * tt)) * Env(tt, 0.3f, 0.6f) * 0.06f;
            }
            g[i] = wind + drone + bp.P(creak) * 2f + creak * 0.3f;
        }
    }

    // 얼음: 중심주파수가 움직이는 대역 노이즈 바람 + 오로라 고음 쉬머
    static void AmbIce(float[] g)
    {
        var bp = new Bq();
        for (int i = 0; i < g.Length; i++)
        {
            float t = i / (float)SR;
            if ((i & 31) == 0)
                bp.BP(700f + 400f * Mathf.Sin(TAU * 0.13f * t) + 200f * Mathf.Sin(TAU * 0.31f * t), 1.2f);
            float wind = bp.P(Rnd()) * (0.6f + 0.4f * Mathf.Sin(TAU * 0.09f * t + 1f));
            float shimmer = Mathf.Sin(TAU * 1318.5f * t) * (0.5f + 0.5f * Mathf.Sin(TAU * 0.17f * t)) * 0.03f
                          + Mathf.Sin(TAU * 1975.5f * t) * (0.5f + 0.5f * Mathf.Sin(TAU * 0.23f * t + 2f)) * 0.025f
                          + Mathf.Sin(TAU * 2637f * t) * (0.5f + 0.5f * Mathf.Sin(TAU * 0.29f * t + 4f)) * 0.02f;
            g[i] = wind + shimmer;
        }
    }

    // 크리스탈: 디튠 맥놀이 패드(A3 C#4 E4 B4) + 무작위 고음 벨 반짝임
    static void AmbCrystal(float[] g)
    {
        float[] pad = { 220f, 277.18f, 329.63f, 493.88f };
        var hp = new Bq().HP(4000f, 0.7f);
        for (int i = 0; i < g.Length; i++)
        {
            float t = i / (float)SR;
            float v = 0f;
            for (int n = 0; n < pad.Length; n++)
                v += (Mathf.Sin(TAU * (pad[n] - 0.7f) * t) + Mathf.Sin(TAU * (pad[n] + 0.7f) * t))
                     * 0.06f * (0.7f + 0.3f * Mathf.Sin(TAU * (0.05f + n * 0.02f) * t + n));
            g[i] = v + hp.P(Rnd()) * 0.02f;
        }
        float[] pent = { 1760f, 1975.5f, 2217.5f, 2637f, 2960f };
        float len = g.Length / (float)SR;
        for (int k = 0; k < 10; k++)
            AddBell(g, Rnd01() * (len - 0.3f), pent[(int)(Rnd01() * 4.99f)], 0.06f + Rnd01() * 0.04f, 0.5f);
    }

    // 용암: 저역 럼블 + 보글거리는 거품 + 드문 균열 딱딱 소리
    static void AmbLava(float[] g)
    {
        var lp = new Bq().LP(120f, 0.7f); var hp = new Bq().HP(2000f, 0.7f);
        float brown = 0f, crackle = 0f;
        for (int i = 0; i < g.Length; i++)
        {
            float t = i / (float)SR;
            brown = brown * 0.997f + Rnd() * 0.04f;
            float rumble = lp.P(brown * 4f) * (0.8f + 0.2f * Mathf.Sin(TAU * 0.08f * t));
            if (Rnd01() < 0.0004f) crackle = 1f;
            crackle *= 0.995f;
            g[i] = rumble + hp.P(Rnd() * crackle) * 0.15f;
        }
        float len = g.Length / (float)SR;
        for (int k = 0; k < 14; k++)
        {
            float st = Rnd01() * (len - 0.1f), f0 = 180f + Rnd01() * 220f, amp = 0.12f + Rnd01() * 0.12f;
            int s0 = (int)(st * SR);
            float ph = 0f;
            for (int i = s0; i < Mathf.Min(g.Length, s0 + SR / 10); i++)
            {
                float tt = (i - s0) / (float)SR;
                ph += TAU * f0 * (1f + tt * 20f) / SR; // 거품 터짐: 빠르게 상승
                g[i] += Mathf.Sin(ph) * Env(tt, 0.003f, 0.03f) * amp;
            }
        }
    }

    // 비행 워프 루프: 핑크 노이즈 + 70Hz 험 (4초 루프)
    static AudioClip SynthTravel()
    {
        const float L = 4f, X = 0.5f;
        var g = Buf(L + X);
        float b0 = 0f, b1 = 0f, b2 = 0f;
        for (int i = 0; i < g.Length; i++)
        {
            float t = i / (float)SR;
            float w = Rnd();
            b0 = 0.99765f * b0 + w * 0.0990460f;
            b1 = 0.96300f * b1 + w * 0.2965164f;
            b2 = 0.57000f * b2 + w * 1.0526913f;
            float pink = (b0 + b1 + b2 + w * 0.1848f) * 0.2f;
            float hum = (Mathf.Sin(TAU * 70f * t) + 0.4f * Mathf.Sin(TAU * 140f * t)) * 0.15f * (0.85f + 0.15f * Mathf.Sin(TAU * 0.5f * t));
            g[i] = pink + hum;
        }
        return Make("travel", Loopify(g, L, X), 0.8f, false);
    }
}

// 페이드/일시정지/비행 루프를 매 프레임 갱신하는 숨은 러너
internal sealed class SfxRunner : MonoBehaviour
{
    void Update()
    {
        try { Sfx.Tick(Time.unscaledDeltaTime); } catch (System.Exception e) { Sfx.LogOnce(e); }
    }
}
