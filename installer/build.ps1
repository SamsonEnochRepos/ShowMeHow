# Builds the app, checks it, and makes publish\ShowMeHow-Setup.exe. Needs the .NET SDK and NSIS.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$version = ([xml](Get-Content "$root\ShowMeHow.csproj")).Project.PropertyGroup.Version

$makensis = (Get-Command makensis -ErrorAction SilentlyContinue).Source
if (-not $makensis) { $makensis = "${env:ProgramFiles(x86)}\NSIS\makensis.exe" }
if (-not (Test-Path $makensis)) { throw 'NSIS is not installed. Get it with: winget install NSIS.NSIS' }

dotnet build "$root\ShowMeHow.csproj" -c Release
if ($LASTEXITCODE) { throw 'The build failed.' }

# Piping makes PowerShell wait for a windowed program.
& "$root\bin\Release\net48\ShowMeHow.exe" selftest --files | Out-Host
if ($LASTEXITCODE) { throw 'The file checks failed.' }

New-Item -ItemType Directory -Force "$root\publish" | Out-Null
& $makensis /V2 /WX "/DVERSION=$version" "$PSScriptRoot\ShowMeHow.nsi"
if ($LASTEXITCODE) { throw 'The installer could not be built.' }
Write-Host "Made publish\ShowMeHow-Setup.exe, version $version"
