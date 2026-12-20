# Run in PowerShell 7 on Windows. The managed fallback works without Zig.
[CmdletBinding()]
param([switch]$NativeWatch,[switch]$Verify)
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if(!(Test-Path -LiteralPath $csc)){throw '缺少 64 位 .NET Framework 编译器。'}
    $watch='shelf\edge\QingXun.DesktopWatch.exe'
    if($NativeWatch){
        & zig cc -target x86_64-windows-gnu -std=c11 -Os -s -municode '-Wl,--subsystem,windows' shelf\edge\native\watch.c -o $watch -luser32 -lgdi32
        if($LASTEXITCODE -ne 0){throw '恢复进程编译失败'}
    }
    $exe=Join-Path $PSScriptRoot 'ReiDesk.exe'
    $files=@('shelf\Groups.cs','shelf\Catalog.cs','shelf\ShellItems.cs')
    $files+=Get-ChildItem -LiteralPath .\shelf\edge -Filter '*.cs' -File | Sort-Object Name | Select-Object -ExpandProperty FullName
    $flags=@('/nologo','/langversion:5','/codepage:65001','/optimize+','/target:winexe','/platform:x64',
        '/define:EDGE_NATIVE','/win32icon:shelf\Shelf.ico','/win32manifest:shelf\app.manifest')
    if(Test-Path -LiteralPath $watch -PathType Leaf){$flags+="/resource:$watch,Shelf.Edge.DesktopWatch"}
    & $csc @flags "/out:$exe" @files
    if($LASTEXITCODE -ne 0){throw '主程序编译失败'}
    if($Verify){
        $p=Start-Process -FilePath $exe -ArgumentList '--verify' -WindowStyle Hidden -PassThru -Wait
        Get-Content -LiteralPath '.\shelf\edge\.test\status.txt' -Encoding utf8
        if($p.ExitCode -ne 0){throw '应用自检失败'}
    }
} finally { Pop-Location }
