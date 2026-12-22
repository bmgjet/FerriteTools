# Builds a FerriteTools release into release\FerriteTools-<version>\ and zips it (release\FerriteTools-<version>-win-x64.zip):
#   FerriteContentEditor.exe   the content editor, self-contained single file (no .NET install needed)
#   ferrite.exe                the command line, self-contained single file
#   lib\                       Ferrite.Content / Export / Edit / Core DLLs for .NET 8 and later + XML docs
#   README.md, LICENSE.md, docs\LIBRARY.md, ferrite-core-inductor.ico
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\build_release.ps1 [-Version 1.2.0] [-Dotnet <dotnet.exe>]
# Needs the .NET 11 SDK (on PATH, or %USERPROFILE%\.dotnet\dotnet.exe).
param([string]$Version = '1.2.0', [string]$Dotnet = '')
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
if (-not $Dotnet) {
    $user = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
    $Dotnet = if (Test-Path $user) { $user } else { 'dotnet' }
}
$name = "FerriteTools-$Version"
$out = Join-Path $root "release\$name"
$zip = Join-Path $root "release\$name-win-x64.zip"
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
if (Test-Path $zip) { Remove-Item -Force $zip }
New-Item -ItemType Directory -Force (Join-Path $out 'lib') | Out-Null

$common = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', "-p:Version=$Version",
    '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=none', '-p:GenerateDocumentationFile=false')

Write-Host "[release] content editor"
# WPF's DirectWriteForwarder is mixed-mode (C++/CLI) and can't load from inside the bundle: extract everything on first run
& $Dotnet publish (Join-Path $root 'src\Ferrite.Gui\Ferrite.Gui.csproj') @common '-p:IncludeAllContentForSelfExtract=true' -o (Join-Path $out '.gui')
if ($LASTEXITCODE -ne 0) { throw 'editor publish failed' }
Write-Host "[release] command line"
& $Dotnet publish (Join-Path $root 'src\Ferrite.Cli\Ferrite.Cli.csproj') @common -o (Join-Path $out '.cli')
if ($LASTEXITCODE -ne 0) { throw 'command line publish failed' }
Move-Item (Join-Path $out '.gui\FerriteContentEditor.exe') $out
Move-Item (Join-Path $out '.cli\ferrite.exe') $out
Remove-Item -Recurse -Force (Join-Path $out '.gui'), (Join-Path $out '.cli')

Write-Host "[release] libraries"
foreach ($p in 'Ferrite.Content\Ferrite.Content.csproj', 'Ferrite.Export\Ferrite.Export.csproj', 'Ferrite.Edit\Ferrite.Edit.csproj', 'Ferrite.Core\Ferrite.Core.csproj') {
    $tmp = Join-Path $out '.lib'
    & $Dotnet build (Join-Path $root "src\$p") -c Release -f net8.0 "-p:Version=$Version" -p:GenerateDocumentationFile=true -p:CopyLocalLockFileAssemblies=true '-p:NoWarn=CS1591%3BCS1573%3BCS1572%3BCS1574%3BCS1587' -o $tmp -v q
    if ($LASTEXITCODE -ne 0) { throw "$p build failed" }
}
Get-ChildItem (Join-Path $out '.lib') -File | Where-Object { $_.Name -match '^(Ferrite\.(Content|Export|Edit|Core)|System\.IO\.Hashing)\.(dll|xml)$' } |
    Copy-Item -Destination (Join-Path $out 'lib')
Remove-Item -Recurse -Force (Join-Path $out '.lib')

Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'LICENSE.md'), (Join-Path $root 'ferrite-core-inductor.ico') $out
New-Item -ItemType Directory -Force (Join-Path $out 'docs') | Out-Null
Copy-Item (Join-Path $root 'docs\LIBRARY.md') (Join-Path $out 'docs')

Compress-Archive -Path (Join-Path $out '*') -DestinationPath $zip
Write-Host "[release] $zip"
Get-ChildItem -Recurse $out | Where-Object { -not $_.PSIsContainer } | ForEach-Object { '{0,12:N0}  {1}' -f $_.Length, $_.FullName.Substring($out.Length + 1) }
