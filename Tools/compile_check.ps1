# 스크립트 컴파일 검사 (Unity 없이 Roslyn으로). exit=0이면 통과.
# 1) 런타임: Assets\Scripts + Assets\HomeboundUI(Runtime, Template)  2) 에디터: Assets\Editor + Assets\HomeboundUI\Editor (런타임 dll과 UnityEditor를 참조)
# 여러 작업자가 동시에 돌려도 서로의 출력 파일을 덮지 않게, 임시 파일 이름에 이 프로세스 번호($PID)를 붙이고 끝나면 지운다.
$root=Split-Path -Parent $PSScriptRoot
$u="C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Data"
$dotnet="$u\DotNetSdk\dotnet.exe"; $csc="$u\DotNetSdk\sdk\8.0.318\Roslyn\bincore\csc.dll"
$lib="$root\Library\ScriptAssemblies"
$refs=@(Get-ChildItem "$u\Managed\UnityEngine" -Filter "UnityEngine.*Module.dll"|%{$_.FullName})
$refs+="$lib\UnityEngine.UI.dll"; $refs+="$u\NetStandard\ref\2.1.0\netstandard.dll"
$refArgs=$refs|?{Test-Path $_}|%{"/reference:`"$_`""}
$stub="$env:TEMP\gltfast_stub_$PID.cs"; Copy-Item "$root\Tools\gltfast_stub.cs.txt" $stub -Force
$outRt="$env:TEMP\sc_check_$PID.dll"
$outEd="$env:TEMP\sc_check_editor_$PID.dll"
$src=Get-ChildItem "$root\Assets\Scripts" -Filter *.cs -Recurse|%{"`"$($_.FullName)`""}
# 새 UI 키트(Assets\HomeboundUI)도 같은 어셈블리로 컴파일되므로 함께 검사한다: Runtime(Demo 포함)과 Template. Editor 폴더는 아래 에디터 검사에서 본다
foreach ($d in @("Runtime","Template")) {
  $kit="$root\Assets\HomeboundUI\$d"
  if (Test-Path $kit) { $src+=Get-ChildItem $kit -Filter *.cs -Recurse|?{$_.FullName -notmatch "\\Editor\\"}|%{"`"$($_.FullName)`""} }
}
if (-not $src) { Remove-Item $stub -Force -ErrorAction SilentlyContinue; "exit=1 (no sources found under $root)"; exit 1 }
"[runtime]"
$rtOut=@(& $dotnet $csc /nologo /target:library /nostdlib+ /define:ENABLE_LEGACY_INPUT_MANAGER /out:"$outRt" @refArgs $src $stub)
$rtCode=$LASTEXITCODE
$rtOut
# 경고 수 (CS0162 도달할 수 없는 코드 등). 0이 목표다
"[runtime] warnings=" + @($rtOut|?{$_ -match ': warning CS'}).Count
$edCode=0
# 에디터 스크립트: asmdef가 없으므로 Assets 아래 모든 Editor 폴더가 Assembly-CSharp-Editor 하나로 묶인다
$edSrc=@()
foreach ($d in @("$root\Assets\Editor","$root\Assets\HomeboundUI\Editor")) {
  if (Test-Path $d) { $edSrc+=Get-ChildItem $d -Filter *.cs -Recurse|%{"`"$($_.FullName)`""} }
}
if ($edSrc.Count -gt 0) {
  if ($rtCode -ne 0) {
    "[editor] 런타임 컴파일이 실패해 에디터 스크립트 검사를 건너뜀"
    $edCode=1
  } else {
    # UnityEditor 참조는 모듈 dll(UnityEditor.*Module.dll)로 한다. 한 덩어리 Managed\UnityEditor.dll을 함께 넣으면 같은 형식이 두 번 있어 CS0433이 난다
    $edRefs=$refs + @(Get-ChildItem "$u\Managed\UnityEngine" -Filter "UnityEditor.*Module.dll"|%{$_.FullName}) + @("$lib\UnityEditor.UI.dll", $outRt)
    $edRefArgs=$edRefs|?{Test-Path $_}|%{"/reference:`"$_`""}
    "[editor]"
    $edOut=@(& $dotnet $csc /nologo /target:library /nostdlib+ /define:ENABLE_LEGACY_INPUT_MANAGER /define:UNITY_EDITOR /out:"$outEd" @edRefArgs $edSrc)
    $edCode=$LASTEXITCODE
    $edOut
    "[editor] warnings=" + @($edOut|?{$_ -match ': warning CS'}).Count
  }
}
Remove-Item $stub,$outRt,$outEd -Force -ErrorAction SilentlyContinue
if ($rtCode -ne 0) { "exit=$rtCode" } elseif ($edCode -ne 0) { "exit=$edCode" } else { "exit=0" }
