# Compile only an offscreen probe. -Source may point to a backed-up edge/ directory.
param([string]$Source=(Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference='Stop'
$edge=Split-Path -Parent $PSScriptRoot
$sourceRoot=(Resolve-Path -LiteralPath $Source).Path
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$outDir=Join-Path $edge '.test'
[void][IO.Directory]::CreateDirectory($outDir)
$exe=Join-Path $outDir ('SmoothProbe-'+[Guid]::NewGuid().ToString('N')+'.exe')
Push-Location -LiteralPath $edge
try {
    $files=@('..\ShellItems.cs','..\Groups.cs','..\Catalog.cs','tests\SmoothProbe.cs')
    $files+=Get-ChildItem -LiteralPath $sourceRoot -File -Filter '*.cs' | Where-Object Name -ne 'Desktop.cs' | Select-Object -ExpandProperty FullName
    & (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 /langversion:5 /win32manifest:..\app.manifest /define:EDGE_NATIVE,EDGE_PROBE /optimize+ /codepage:65001 /r:System.Core.dll /r:System.Xml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /main:Shelf.Edge.EdgeApp "/out:$exe" @files
    if($LASTEXITCODE -ne 0){throw 'Could not compile SmoothProbe'}
    & $exe
    if($LASTEXITCODE -ne 0){throw 'SmoothProbe failed'}
} finally {
    Pop-Location
    if(Test-Path -LiteralPath $exe -PathType Leaf){Remove-Item -LiteralPath $exe}
}
