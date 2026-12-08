param([switch]$NoCatia,[switch]$WithCatia)
# 测试分两级：-NoCatia 纯逻辑（不需要 CATIA）；-WithCatia 真机（需已登录 CATIA，会新建未保存 3DShape）。
if(-not $NoCatia -and -not $WithCatia){throw '请显式指定 -NoCatia 或 -WithCatia'}
if($NoCatia -and $WithCatia){throw '-NoCatia 与 -WithCatia 不能同时指定'}
$ErrorActionPreference='Stop'
$projectDir=Split-Path -Parent $PSScriptRoot
$probe=Join-Path ([Environment]::GetFolderPath('Desktop')) '_probe_bt.exe'
if(Test-Path -LiteralPath $probe){throw 'A probe already exists; do not overwrite another running test'}
Push-Location -LiteralPath $projectDir
try {
  & "$PSScriptRoot\Build.ps1"
  # === 纯逻辑组（不连 CATIA）===
  foreach($t in @(
    @{Exe='.\BodyText\ContourTests.exe';Log='.\BodyText\contour-test-results.txt';Args=@()},
    @{Exe='.\BodyText\FrameTests.exe';Log='.\BodyText\frame-test-results.txt';Args=@()},
    @{Exe='.\BodyText\PointValidationTests.exe';Log='.\BodyText\point-validation-results.txt';Args=@()},
    @{Exe='.\Placement\RigidFitTests.exe';Log='.\Placement\rigid-fit-test-results.txt';Args=@()},
    @{Exe='.\Placement\SelectionNameTests.exe';Log='.\Placement\selection-name-test-results.txt';Args=@()},
    @{Exe='.\Placement\SelectionConfirmationTests.exe';Log='.\Placement\selection-confirmation-test-results.txt';Args=@()}
  )){ & $t.Exe @($t.Args) | Tee-Object -FilePath $t.Log; if($LASTEXITCODE -ne 0){throw ($t.Exe+' failed')} }
  if(-not $WithCatia){Write-Host 'NOCATIA_DONE: 纯逻辑测试完成'; return}
  # === 真机组（需已登录 CATIA；会新建未保存 3DShape，不保存、不修改使用者原零件）===
  # InPlaceTests 必须第一个：它新建 3DShape 并建 BT_TEST_BASE，ServiceTests/UiTests 依赖该测试体。
  foreach($test in @(
    @{File='InPlaceTests.exe';Log='inplace-test-results.txt';Args=@()},
    @{File='DiagnosticTests.exe';Log='diagnostic-test-results.txt';Args=@((Join-Path $projectDir '模芯工坊.R95.exe'))},
    @{File='ServiceTests.exe';Log='service-test-results.txt';Args=@()},
    @{File='UiTests.exe';Log='ui-real-test-results.txt';Args=@((Join-Path $projectDir '模芯工坊.R95.exe'),'real')},
    @{File='..\Placement\PairUiTests.exe';Log='pairui-test-results.txt';Args=@()},
    @{File='NativePointUiTests.exe';Log='native-point-ui-test-results.txt';Args=@((Join-Path $projectDir '模芯工坊.R95.exe'))}
  )) {
   try {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $test.File) -Destination $probe
    & $probe @($test.Args) | Tee-Object -FilePath (Join-Path $PSScriptRoot $test.Log)
    if($LASTEXITCODE -ne 0){throw ($test.File+' failed')}
   } finally {if(Test-Path -LiteralPath $probe){Remove-Item -LiteralPath $probe}}
  }
  Write-Host 'WITHCATIA_DONE: 真机测试完成（新建的 3DShape 未保存，请在 CATIA 里按需关闭）'
} finally {Pop-Location}
