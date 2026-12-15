# 오토플레이 봇을 '프로젝트 복사본'에만 넣는다 (게임 원본 Assets는 건드리지 않는다).
#   powershell -ExecutionPolicy Bypass -File Tools\autoplay_bot\apply_to_copy.ps1 -Copy <복사본 폴더>
# 하는 일
#   1) ZzAutoPlay.cs → <복사본>\Assets\Scripts\ZzAutoPlay.cs
#   2) <복사본>\Assets\HomeboundUI\Runtime\HbKeys.cs 에 가상 키 연결 줄을 더한다 (BotKey: Down·Held에서 먼저 묻는다)
#   3) <복사본>\ProjectSettings\ProjectSettings.asset 의 productName → HOMEBOUND_autoplay
#      (PlayerPrefs의 설정·도전 과제와 game_log.txt가 사용자 게임과 섞이지 않게)
#   4) 컴파일 검사용 Tools\compile_check.ps1·gltfast_stub.cs.txt 를 복사본 Tools에 둔다
param([Parameter(Mandatory = $true)][string]$Copy)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Split-Path -Parent (Split-Path -Parent $here)
if ((Resolve-Path $Copy).Path -eq (Resolve-Path $root).Path) { throw "원본 프로젝트에는 넣지 않는다: $Copy" }
$utf8 = New-Object System.Text.UTF8Encoding($true)

Copy-Item "$here\ZzAutoPlay.cs" "$Copy\Assets\Scripts\ZzAutoPlay.cs" -Force
"1) ZzAutoPlay.cs 복사"

$keys = "$Copy\Assets\HomeboundUI\Runtime\HbKeys.cs"
$t = [IO.File]::ReadAllText($keys)
if ($t -notmatch 'BotKey') {
  $nl = if ($t.Contains("`r`n")) { "`r`n" } else { "`n" }
  $iDown = $t.IndexOf('public static bool Down(string id)')
  $iHeld = $t.IndexOf('public static bool Held(string id)')
  if ($iDown -lt 0 -or $iHeld -lt 0) { throw "HbKeys.cs에서 Down/Held를 찾지 못함" }
  $pat = 'if (Blocked()) return false;'
  $jHeld = $t.IndexOf($pat, $iHeld); $t = $t.Insert($jHeld + $pat.Length, $nl + '            if (BotKey != null && BotKey(id, 1)) return true;   // 오토플레이 봇 (복사본 전용)')
  $jDown = $t.IndexOf($pat, $iDown); $t = $t.Insert($jDown + $pat.Length, $nl + '            if (BotKey != null && BotKey(id, 0)) return true;   // 오토플레이 봇 (복사본 전용)')
  $t = $t.Insert($iDown, 'public static System.Func<string, int, bool> BotKey;   // 오토플레이 봇 가상 키 (0 눌림, 1 누르고 있음). 복사본 전용' + $nl + '        ')
  [IO.File]::WriteAllText($keys, $t, $utf8)
  "2) HbKeys.cs 가상 키 연결"
} else { "2) HbKeys.cs 이미 연결됨" }

$ps = "$Copy\ProjectSettings\ProjectSettings.asset"
$s = [IO.File]::ReadAllText($ps)
$s = $s -replace '(?m)^(\s*productName:\s*).*$', '${1}HOMEBOUND_autoplay'
[IO.File]::WriteAllText($ps, $s, (New-Object System.Text.UTF8Encoding($false)))
"3) productName = HOMEBOUND_autoplay"

New-Item -ItemType Directory -Force "$Copy\Tools" | Out-Null
Copy-Item "$root\Tools\compile_check.ps1", "$root\Tools\gltfast_stub.cs.txt" "$Copy\Tools\" -Force
"4) 컴파일 검사 도구 복사"
