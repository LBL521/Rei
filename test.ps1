[CmdletBinding()]
param([switch]$NativeWatch,[switch]$Stress)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath (Join-Path $PSScriptRoot 'shelf\edge')
try {
    [void][IO.Directory]::CreateDirectory((Join-Path (Get-Location).Path '.test'))
    $csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $flags=@('/nologo','/langversion:5','/codepage:65001','/platform:x64','/win32manifest:..\app.manifest')
    $units='FocusTests SmartSortTests LayoutTests ExternalTests PresetTests InventoryTests NativePlacementTests ResizeTests LooseGridTests MenuDeadlineTests'.Split(' ')
    foreach($suite in $units){
        $out=".test\$suite.exe"
        & $csc @flags /target:exe "/out:$out" "tests\$suite.cs" SmartSort.cs Presets.cs Layout.cs Inventory.cs ExternalItems.cs NativePlacement.cs ResizeGeometry.cs LooseGrid.cs ShellMenu.cs ..\Catalog.cs ..\Groups.cs
        if($LASTEXITCODE -ne 0){throw "无法编译 $suite"}
        & ".\$out"
        if($LASTEXITCODE -ne 0){throw "$suite 未通过"}
    }
    if($NativeWatch){
        & zig cc -municode tests\WatchSandbox.c -o .test\WatchSandbox.exe -luser32 -lgdi32
        if($LASTEXITCODE -ne 0){throw '恢复测试编译失败'}
        & .\.test\WatchSandbox.exe
        if($LASTEXITCODE -ne 0){throw '恢复测试失败'}
    }
    if($Stress){
        $files=Get-ChildItem -Filter '*.cs' -File | Select-Object -ExpandProperty Name
        & $csc @flags /target:winexe /optimize+ '/define:EDGE_NATIVE,EDGE_PROBE' /main:Shelf.Edge.EdgeApp /out:.test\Stress.exe @files ..\ShellItems.cs ..\Catalog.cs ..\Groups.cs tests\StressProbe.cs
        if($LASTEXITCODE -ne 0){throw '压力测试编译失败'}
        $p=Start-Process -FilePath (Resolve-Path -LiteralPath '.test\Stress.exe') -PassThru -Wait -WindowStyle Hidden
        Get-Content .test\stress.txt -Encoding utf8
        if($p.ExitCode -ne 0){throw '压力测试失败'}
    }
} finally { Pop-Location }
