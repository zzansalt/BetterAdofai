<#
.SYNOPSIS
    BetterAdofai UMM 릴리즈 .zip 패키지를 생성하고 Info.json / Repository.json 버전을 동기화합니다.
.EXAMPLE
    .\scripts\package-release.ps1
    .\scripts\package-release.ps1 -Version 1.0.1
#>
param(
    [string]$Version
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$infoPath = Join-Path $repoRoot "Info.json"
$repoJsonPath = Join-Path $repoRoot "Repository.json"
$csprojPath = Join-Path $repoRoot "BetterAdofai\BetterAdofai.csproj"
$modId = "BetterAdofai"
$githubRepo = "https://github.com/zzansalt/BetterAdofai"

if (-not (Test-Path $infoPath)) {
    throw "Info.json not found at $infoPath"
}

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$info = Get-Content -Path $infoPath -Raw -Encoding UTF8 | ConvertFrom-Json

if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = $info.Version
}

if ($Version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
    throw "Invalid version format: '$Version' (expected e.g. 1.0.1)"
}

$zipName = "$modId-v$Version.zip"
$downloadUrl = "$githubRepo/releases/download/v$Version/$zipName"

# 1. Info.json & Repository.json 버전·다운로드 URL 동기화
$infoJson = @"
{
    "Id": "$($info.Id)",
    "DisplayName": "$($info.DisplayName)",
    "Author": "$($info.Author)",
    "Version": "$Version",
    "AssemblyName": "$($info.AssemblyName)",
    "EntryMethod": "$($info.EntryMethod)",
    "HomePage": "$($info.HomePage)",
    "Repository": "$($info.Repository)"
}
"@
[System.IO.File]::WriteAllText($infoPath, ($infoJson.TrimEnd() -replace "`r?`n", "`r`n") + "`r`n", $utf8NoBom)

$repositoryJson = @"
{
    "Releases": [
        {
            "Id": "$modId",
            "Version": "$Version",
            "DownloadUrl": "$downloadUrl"
        }
    ]
}
"@
[System.IO.File]::WriteAllText($repoJsonPath, ($repositoryJson.TrimEnd() -replace "`r?`n", "`r`n") + "`r`n", $utf8NoBom)

# 2. Release 빌드
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
Write-Host "[1/3] Building $modId v$Version (Release)..." -ForegroundColor Cyan
dotnet build $csprojPath -c Release -m:1 --disable-build-servers --no-restore
if ($LASTEXITCODE -ne 0) {
    throw "Release build failed with exit code $LASTEXITCODE"
}

# 3. UMM 규격 폴더 구조(BetterAdofai/...)로 스테이징 및 압축
$releaseDir = Join-Path $repoRoot "BetterAdofai\bin\Release"
$dllPath = Join-Path $releaseDir "$modId.dll"
if (-not (Test-Path $dllPath)) {
    throw "Compiled DLL not found: $dllPath"
}

$distDir = Join-Path $repoRoot "dist"
$stageRoot = Join-Path $distDir "_stage"
$stageModDir = Join-Path $stageRoot $modId
$zipPath = Join-Path $distDir $zipName

Write-Host "[2/3] Staging UMM package..." -ForegroundColor Cyan
if (Test-Path $stageRoot) { Remove-Item -Path $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $stageModDir "Font") -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stageModDir "Locales") -Force | Out-Null

Copy-Item -Path $dllPath -Destination $stageModDir -Force
Copy-Item -Path $infoPath -Destination $stageModDir -Force
Copy-Item -Path (Join-Path $repoRoot "BetterAdofai\Font\*") -Destination (Join-Path $stageModDir "Font") -Force
Copy-Item -Path (Join-Path $repoRoot "BetterAdofai\Locales\*.json") -Destination (Join-Path $stageModDir "Locales") -Force

Write-Host "[3/3] Creating $zipPath..." -ForegroundColor Cyan
if (Test-Path $zipPath) { Remove-Item -Path $zipPath -Force }
Compress-Archive -Path $stageModDir -DestinationPath $zipPath -CompressionLevel Optimal
Remove-Item -Path $stageRoot -Recurse -Force

Write-Host ""
Write-Host "Done: $zipPath" -ForegroundColor Green
Write-Host "Next steps:" -ForegroundColor Yellow
Write-Host "  1. git add Info.json Repository.json && git commit -m `"chore(release): bump version to v$Version`" && git push"
Write-Host "  2. Create GitHub Release tag 'v$Version' and upload '$zipName'"
Write-Host "     Expected DownloadUrl: $downloadUrl"
