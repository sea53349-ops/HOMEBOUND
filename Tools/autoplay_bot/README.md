# 오토플레이 봇 (HOMEBOUND)

처음부터 엔딩까지 봇이 대신 플레이하며 스크린샷·시간표·프레임 기록을 남긴다. 2026-12-15에 다시 만든 판이다
(2026-12-14 판은 측정용 빌드 복사본에만 있다가 사라졌다. 그래서 원본을 여기 둔다).

**게임 원본 `Assets`에는 넣지 않는다.** 프로젝트 복사본에만 넣고, 개발 빌드 + `-autoplay` 인자일 때만 켜진다.

## 파일
- `ZzAutoPlay.cs` — 봇 본체 (`GameManager` partial + 부팅용 `ZzAutoPlay` MonoBehaviour)
- `apply_to_copy.ps1` — 복사본에 봇을 넣는 스크립트 (아래 1~4를 한다)
  1. `ZzAutoPlay.cs` → `<복사본>\Assets\Scripts\`
  2. `<복사본>\Assets\HomeboundUI\Runtime\HbKeys.cs`의 `Down`·`Held`에 가상 키 줄(`BotKey`)을 더한다
     (게임의 키 읽기가 모두 HbKeys를 거쳐서, 봇이 이동·점프·스캔·채굴·상호작용·건설·광역 채굴 키를 실제 입력처럼 넣을 수 있다)
  3. `<복사본>\ProjectSettings\ProjectSettings.asset`의 productName을 `HOMEBOUND_autoplay`로 (PlayerPrefs의 설정·도전 과제, game_log.txt가 사용자 게임과 섞이지 않게)
  4. 컴파일 검사 도구를 복사본 `Tools`에 둔다

## 쓰는 법
```powershell
# 1) 복사본 만들기 (Library까지 복사하면 임포트가 빠르다. Build·Screenshots·Backup_* 는 뺀다)
$c = "$env:TEMP\hb_autoplay_proj"
foreach ($d in "Assets","Library","Packages","ProjectSettings") { robocopy "C:\works\1208\HOMEBOUND\$d" "$c\$d" /E /NFL /NDL /NJH /NP /MT:8 }
# 2) 봇 넣기 + 컴파일 검사 (마지막 줄 exit=0)
powershell -ExecutionPolicy Bypass -File C:\works\1208\HOMEBOUND\Tools\autoplay_bot\apply_to_copy.ps1 -Copy $c
powershell -ExecutionPolicy Bypass -File "$c\Tools\compile_check.ps1"
# 3) 개발 빌드 (Unity 배치 작업은 한 번에 하나: tasklist로 Unity.exe가 없는지 먼저 본다) → $c\Build\HOMEBOUND.exe
& "C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Unity.exe" -batchmode -quit -projectPath $c -executeMethod AutoPlayBuild.Build -buildTarget Win64 -logFile "$c\build.log"
# 4) 실행 (끝나면 스스로 꺼진다)
& "$c\Build\HOMEBOUND.exe" -autoplay -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
```

## 결과 (`<복사본>\autoplay_out\`)
- `bot_log.txt` — 봇이 한 일 (각 줄 앞: 실제 시간 · 게임 시간 · 회차·단계 · 회차 플레이 시간 · 행성). 강화 구매, 재해 경고·맞음, 드론, 행성 이동, 막힘, 직접 호출로 넘어간 곳, 노바 대사, 유니티 오류
- `summary.txt` — 시간표(회차·단계·기지·귀환), 숫자(회차별 강화 수·재해 수·맞은 수 등), 장면별 프레임 통계(평균 fps, 중앙값/95%/99%, >33·50·100·250ms), 100ms 넘는 프레임 목록
- `shots\NNN_r<회차>_<장면>.png` — 약 45초마다 + 주요 순간(오프닝, 첫 스캔·채굴, 기지 건설, 강화 창, 갈림길·회차 보상 카드, 행성 이동, 재해 경고·진행·눈보라, 하모니 신호·조사, 이륙, 미지의 행성 신호탑·기록, 엔딩 대사, 크레딧)
- `game_log.txt` — 게임 로그 복사본 ('강화 구매:' 줄은 `balance_sim.py calibrate`가 읽는다)

## 봇이 하는 일
- 배속: 오프닝과 마지막 엔딩(미지의 행성~크레딧)은 1배속, 나머지는 `Time.timeScale = 2`
- 세이브: 임시 폴더(`Application.temporaryCachePath\autoplay_save`), 칸 1에 새 게임
- 계획: 지금 단계 행성의 광물을 캐고, 두 번 나갈 때마다 한 번은 강화가 막힌 광물 행성으로 (balance_sim `choose_ore`와 비슷). 다음 단계 행성이 잠겨 있으면 기지/탐사선 강화 비용 광물부터. 4단계에서는 기지가 없는 행성부터
- 강화: 기지에서 상호작용 키로 창을 열고 balance_sim 기본 순서('채굴 팔 먼저': 채굴 팔·채집 증폭·화물칸·정제·드론·엔진·기지 강화·시추·스캐너·딥 스캐너·광역 채굴)로 살 수 있는 만큼 산다. 다음 행성이 잠겼으면 기지 강화를 맨 앞에. 모자란 강화를 딱 채우는 광물 변환은 한다
- 갈림길: 나르는 A · 캐는 B · 버는 A · 재해 A · 스캔 B (balance_sim 기본 'ABABA'). 회차 보상: 첫 카드(연구). 연구: 싼 것부터 다 산다
- 채굴: 근처에 드러난 광물이 없으면 E 스캔 → 가까운 광물로 걸어가 채굴 키를 누르고 있는다. 광물이 둘 이상 모여 있으면 R. 못 가는 광물은 건너뛴다
- 내리기: 화물이 차면 기지에서 35m 넘게 떨어져 있고 드론을 쓸 수 있으면 드론, 아니면 걸어서 제출. **화물이 가득 찬 채 새 회차를 시작해도 기지 곁이면 바로 짓고 제출한다** (2026-12-14 판의 '드론만 기다리다 멈춤' 수정 반영)
- 재해: 경고 원(+2.2m) 안이면 원 밖으로 걷는다. 눈보라는 피하지 않고 계속 캔다
- 하모니 잔해: 2회차부터 행성마다 신호가 살아 있으면 잔해 근처에서 스캔 → 곁에 가서 상호작용 키
- 미지의 행성: 금빛 화살표 순서대로 신호탑에 걸어가 상호작용 키를 길게 → 잔해에서 기록 열기. 크레딧은 건너뛰지 않는다
- 숫자 키(행성 번호·5 귀환)는 HbKeys를 거치지 않아 `TeleportTo` / `TryStartEnding`을 직접 부른다. 카드·기록 화면·연구 창도 키트 함수(`HbChoice.Confirm`, `HbSummary.Continue`, `DepartNextExpedition`)를 직접 부른다
- 조준(기지·탐사선)이 세 번 안 되면 그 키가 부르는 함수를 직접 부르고 `bot_log.txt`에 '직접'이라고 남긴다

## 한계
- 마우스 시점은 쓰지 않는다(시점은 yaw·pitch 값을 바로 돌린다). 미지의 행성 무대는 시점을 돌릴 수 없어(무대 코루틴 안의 지역 변수) 처음 시선 그대로 옆걸음으로 걷는다 → 그 무대 스크린샷은 탑을 정면으로 보지 않을 수 있다
- 숙련자 흉내라 처음 하는 사람보다 빠르다(안내를 읽는 시간·헤매는 시간이 없다)
