# HOMEBOUND 소리 실효 크기표: 실효 dB = 파일 활성 RMS + 20·log10(BaseVol × 부르는 쪽 배율 [× 장면 음악 크기]).
# 활성 RMS: 50ms 창 RMS 중 가장 큰 창에서 30dB 안쪽 창만 모아 낸 RMS (앞뒤 무음·잔향 꼬리를 뺀 '들리는 동안'의 크기).
# 정점: 가장 큰 100ms 창. 몸통 대비 정점 = 정점 - 활성 RMS.
# Master(0.8, -1.9dB)는 효과음·장면 음악·환경음에 똑같이 걸리고 타이틀 곡(TitleMusic.cs)에는 걸리지 않는다. 표는 Master를 뺀 값과 넣은 값을 함께 적는다.
# 사용: python Tools/sound_levels.py [mp3를 wav로 바꾼 폴더]   (음악 mp3는 Tools/mp3_to_wav.ps1로 먼저 wav로 바꾼다)
import math, os, sys, wave
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SFX = os.path.join(ROOT, "Assets", "StreamingAssets", "Audio", "sfx")
MUSIC_WAV = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.environ.get("TEMP", "."), "hb_music_wav")
MASTER = 0.8

# (순서, 이름, 파일, BaseVol, 부르는 쪽 배율, Master 적용, 근거)
ROWS = [
    ("1 채굴", "곡괭이 타격 pick_hit", "sfx/pick_hit.wav", 0.85, 1.0, True, "Sfx.cs BaseVol, HomeboundUiBridge.cs(HbStage.Sfx)"),
    ("1 채굴", "곡괭이 타격 pick_hit_b", "sfx/pick_hit_b.wav", 0.85, 1.0, True, "번갈아 낸다"),
    ("1 채굴", "바위 소리 rock_impact (도구 0단계)", "sfx/rock_impact.wav", 0.55, 0.75, True, "GameManager.MiningTool.cs 0.75+0.08×도구"),
    ("1 채굴", "드릴 drill_hit", "sfx/drill_hit.wav", 0.6, 1.0, True, "GameManager.MiningTool.cs"),
    ("2 사이렌", "재해 경고 hazard_warn", "sfx/hazard_warn.wav", 1.0, 1.0, True, "Hazard.cs HazardSfx 기본 1"),
    ("3 재해 시작", "hazard_start (지금 호출 0.6)", "sfx/hazard_start.wav", 0.8, 0.6, True, "Hazard.cs HazardSfx(..., 0.6f)"),
    ("3 재해 시작", "hazard_start (호출 1.0으로 바꾸면)", "sfx/hazard_start.wav", 0.8, 1.0, True, "재해 담당이 바꿀 값"),
    ("4 마지막 탑", "tower_on (탑 1·2)", "sfx/tower_on.wav", 0.75, 0.9, True, "UnknownPlanet.cs"),
    ("4 마지막 탑", "tower_final", "sfx/tower_final.wav", 1.0, 1.0, True, "UnknownPlanet.cs, 정점 2.55초에 배경 덕킹"),
    ("5 엔딩→타이틀", "엔딩 곡 ending.mp3 (크레딧)", "music/ending.wav", 0.34, 1.0, True, "Sfx.ScoreLevel 0.34"),
    ("5 엔딩→타이틀", "엔딩 곡 (지구 도착, 목표 0.6)", "music/ending.wav", 0.34, round(math.sin(0.6 * math.pi / 2), 3), True, "Travel.cs EndingMusicArriveLevel 0.6 → 크기 곡선 sin(0.6·π/2)=0.81"),
    ("5 엔딩→타이틀", "타이틀 곡 title.mp3", "music/title.wav", 0.28, 1.0, False, "TitleMusic.cs TitleMusicVolume (0.35→0.28), Master 없음"),
    ("참고", "미지의 행성 소리 unknown_amb.mp3", "music/unknown_amb.wav", 0.30, 1.0, True, "Sfx.ScoreLevel 0.30"),
]


def load(path):
    w = wave.open(path)
    sr, ch, sw, n = w.getframerate(), w.getnchannels(), w.getsampwidth(), w.getnframes()
    dt = {2: np.int16, 4: np.int32}[sw]
    x = np.frombuffer(w.readframes(n), dtype=dt).astype(np.float64) / float(2 ** (8 * sw - 1))
    if ch > 1:
        x = x.reshape(-1, ch).mean(1)
    return x, sr


def db(v):
    return 20 * math.log10(max(v, 1e-9))


def measure(x, sr):
    win = int(sr * 0.05)
    m = len(x) // win
    r = np.sqrt((x[: m * win].reshape(m, win) ** 2).mean(1))
    act = r[r > r.max() * 10 ** (-30 / 20)]
    w1 = int(sr * 0.1)
    k = len(x) // w1
    r1 = np.sqrt((x[: k * w1].reshape(k, w1) ** 2).mean(1))
    return db(float(np.sqrt((act ** 2).mean()))), db(float(r1.max())), r1.argmax() * 0.1, len(x) / sr


def main():
    print("| 순서 | 소리 | 파일 활성 RMS | 정점 100ms (위치) | BaseVol | 호출 배율 | 실효 (Master 제외) | 실효 (Master 포함) | 정점 실효 | 근거 |")
    print("|---|---|---|---|---|---|---|---|---|---|")
    for grp, name, rel, base, call, master, why in ROWS:
        kind, fn = rel.split("/")
        path = os.path.join(SFX, fn) if kind == "sfx" else os.path.join(MUSIC_WAV, fn)
        if not os.path.exists(path):
            print("| %s | %s | (파일 없음: %s) | | | | | | | %s |" % (grp, name, path, why))
            continue
        a, pk, at, ln = measure(*load(path))
        g = db(base * call)
        gm = g + (db(MASTER) if master else 0.0)
        print("| %s | %s | %.1f | %.1f (%.1f초/%.1f초) | %.2f | %.2f | **%.1f** | %.1f | %.1f | %s |"
              % (grp, name, a, pk, at, ln, base, call, a + g, a + gm, pk + gm, why))


if __name__ == "__main__":
    main()
