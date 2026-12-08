$ErrorActionPreference='Stop'
$projectDir=Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $projectDir
try {
    $compiler='C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /target:winexe /platform:x64 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /win32icon:brand_r77.ico '/out:模芯工坊.R95.exe' ExternalHoleParam.cs _entry.cs HoleBoundaryRecognition.cs BodyText\TextContours.cs BodyText\CatiaTextService.cs BodyText\BodyTextForm.cs BodyText\FeatureArtwork.cs Placement\RigidFit.cs Placement\PlacementService.cs Placement\PlacementForm.cs Placement\PlacementEntry.cs Placement\SelectionConfirmation.cs Placement\SelectionNames.cs
    if($LASTEXITCODE -ne 0){throw 'Application build failed'}
    & $compiler /nologo /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /out:Placement\PairUiTests.exe Placement\RigidFit.cs Placement\PlacementService.cs Placement\PlacementForm.cs Placement\SelectionNames.cs Placement\SelectionConfirmation.cs Placement\PairUiTests.cs
    if($LASTEXITCODE -ne 0){throw 'Placement pair UI test build failed'}
    & $compiler /nologo /r:System.dll /out:Placement\RigidFitTests.exe Placement\RigidFit.cs Placement\RigidFitTests.cs
    if($LASTEXITCODE -ne 0){throw 'RigidFit test build failed'}
    & $compiler /nologo /r:System.dll /r:Microsoft.CSharp.dll /out:Placement\SelectionNameTests.exe Placement\SelectionNames.cs Placement\SelectionNameTests.cs
    if($LASTEXITCODE -ne 0){throw 'Selection name test build failed'}
    & $compiler /nologo /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /out:Placement\SelectionConfirmationTests.exe Placement\RigidFit.cs Placement\PlacementService.cs Placement\SelectionNames.cs Placement\SelectionConfirmation.cs Placement\SelectionConfirmationTests.cs
    if($LASTEXITCODE -ne 0){throw 'Selection confirmation test build failed'}
    & $compiler /nologo /r:System.Drawing.dll /out:BodyText\ContourTests.exe BodyText\ContourTests.cs BodyText\TextContours.cs
    if($LASTEXITCODE -ne 0){throw 'Contour test build failed'}
    & $compiler /nologo /platform:x64 /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /out:BodyText\UiTests.exe BodyText\UiTests.cs BodyText\FeatureArtwork.cs
    if($LASTEXITCODE -ne 0){throw 'UI test build failed'}
    & $compiler /nologo /platform:x64 /r:System.Drawing.dll /r:Microsoft.CSharp.dll /out:BodyText\ServiceTests.exe BodyText\ServiceTests.cs BodyText\TextContours.cs BodyText\CatiaTextService.cs
    if($LASTEXITCODE -ne 0){throw 'Service test build failed'}
    & $compiler /nologo /platform:x64 /r:System.Drawing.dll /r:Microsoft.CSharp.dll /out:BodyText\InPlaceTests.exe BodyText\InPlaceTests.cs BodyText\TextContours.cs BodyText\CatiaTextService.cs
    if($LASTEXITCODE -ne 0){throw 'In-place test build failed'}
    & $compiler /nologo /r:System.Drawing.dll /r:Microsoft.CSharp.dll /out:BodyText\FrameTests.exe BodyText\FrameTests.cs BodyText\TextContours.cs BodyText\CatiaTextService.cs
    if($LASTEXITCODE -ne 0){throw 'Frame test build failed'}
    & $compiler /nologo /platform:x64 /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /out:BodyText\NativePointUiTests.exe BodyText\NativePointUiTests.cs
    if($LASTEXITCODE -ne 0){throw 'Native point UI test build failed'}
    & $compiler /nologo /r:System.Drawing.dll /r:Microsoft.CSharp.dll /out:BodyText\PointValidationTests.exe BodyText\PointValidationTests.cs BodyText\TextContours.cs BodyText\CatiaTextService.cs
    if($LASTEXITCODE -ne 0){throw 'Point validation test build failed'}
    & $compiler /nologo /platform:x64 /r:System.Drawing.dll /r:System.Windows.Forms.dll /out:BodyText\DiagnosticTests.exe BodyText\DiagnosticTests.cs
    if($LASTEXITCODE -ne 0){throw 'Diagnostic test build failed'}
} finally {Pop-Location}
