# Build an isolated, off-screen test without acquiring the real desktop icon layer.
$ErrorActionPreference='Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    [void][IO.Directory]::CreateDirectory((Join-Path (Get-Location).Path '.test'))
    $framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $files=@('..\ShellItems.cs','..\Groups.cs','..\Catalog.cs','tests\TabProbe.cs')
    $files+=Get-ChildItem -File -Filter '*.cs'|Where-Object Name -ne 'Desktop.cs'|Select-Object -ExpandProperty Name
    & (Join-Path $framework csc.exe) /nologo /target:exe /platform:x64 /langversion:5 /win32manifest:..\app.manifest /define:EDGE_NATIVE,EDGE_PROBE /optimize+ /codepage:65001 /r:System.Core.dll /r:System.Xml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /main:Shelf.Edge.EdgeApp /out:.test\TabProbe.exe @files
    if($LASTEXITCODE -ne 0){throw 'Could not build the tab probe'}
    & .\.test\TabProbe.exe
    if($LASTEXITCODE -ne 0){throw 'Tab probe failed'}
} finally {Pop-Location}
