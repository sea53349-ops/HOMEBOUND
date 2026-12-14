# 스크립트 컴파일 검사 (Unity 없이 Roslyn으로). exit=0이면 통과.
$root=Split-Path -Parent $PSScriptRoot
$u="C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Data"
$dotnet="$u\DotNetSdk\dotnet.exe"; $csc="$u\DotNetSdk\sdk\8.0.318\Roslyn\bincore\csc.dll"
$lib="$root\Library\ScriptAssemblies"
$refs=@(Get-ChildItem "$u\Managed\UnityEngine" -Filter "UnityEngine.*Module.dll"|%{$_.FullName})
$refs+="$lib\UnityEngine.UI.dll"; $refs+="$u\NetStandard\ref\2.1.0\netstandard.dll"
$refArgs=$refs|?{Test-Path $_}|%{"/reference:`"$_`""}
$stub="$env:TEMP\gltfast_stub.cs"; Copy-Item "$root\Tools\gltfast_stub.cs.txt" $stub -Force
$src=Get-ChildItem "$root\Assets\Scripts" -Filter *.cs -Recurse|%{"`"$($_.FullName)`""}
# 새 UI 키트(Assets\HomeboundUI)도 같은 어셈블리로 컴파일되므로 함께 검사한다: Runtime(Demo 포함)과 Template. Editor 폴더는 에디터 전용이라 뺀다
foreach ($d in @("Runtime","Template")) {
  $kit="$root\Assets\HomeboundUI\$d"
  if (Test-Path $kit) { $src+=Get-ChildItem $kit -Filter *.cs -Recurse|?{$_.FullName -notmatch "\\Editor\\"}|%{"`"$($_.FullName)`""} }
}
if (-not $src) { "exit=1 (no sources found under $root)"; exit 1 }
& $dotnet $csc /nologo /target:library /nostdlib+ /define:ENABLE_LEGACY_INPUT_MANAGER /out:"$env:TEMP\sc_check.dll" @refArgs $src $stub
"exit=$LASTEXITCODE"

