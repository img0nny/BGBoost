# BG Boost 배포 스크립트
# 1) src\BGBoost\BGBoost.csproj 의 <Version> 을 올린다 (예: 1.2.0 → 1.2.1)
# 2) 이 스크립트를 실행한다:  powershell -ExecutionPolicy Bypass -File .\release.ps1 -Notes "바뀐 점"
# 친구들 PC의 BG Boost가 몇 시간 안에 (또는 다음 실행 때) 알아서 새 버전으로 바뀐다.
param(
    [string]$Notes = "",
    [string]$Repo = "img0nny/BGBoost"
)
$ErrorActionPreference = 'Stop'
$env:Path = [Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')
$env:DOTNET_NOLOGO = '1'

$root = $PSScriptRoot
$proj = Join-Path $root 'src\BGBoost\BGBoost.csproj'
$dist = Join-Path $root 'release'
$version = ([xml](Get-Content $proj -Raw -Encoding UTF8)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw "csproj 에서 Version 을 찾지 못했습니다" }
$tag = "v$version"

# 같은 버전을 두 번 올리지 않게 확인
$ErrorActionPreference = 'Continue'
$null = gh release view $tag --repo $Repo 2>&1
$exists = $LASTEXITCODE -eq 0
$ErrorActionPreference = 'Stop'
if ($exists) { throw "$tag 은(는) 이미 배포되어 있습니다. csproj 의 Version 을 올려 주세요." }

Write-Host "== $tag 빌드 중..."
dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -o $dist
if ($LASTEXITCODE -ne 0) { throw "빌드 실패" }

$exe = Join-Path $dist 'BGBoost.exe'
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash
$manifest = [ordered]@{
    version = $version
    url     = "https://github.com/$Repo/releases/download/$tag/BGBoost.exe"
    sha256  = $hash
    notes   = $Notes
}
$json = Join-Path $dist 'latest.json'
[IO.File]::WriteAllText($json, ($manifest | ConvertTo-Json), (New-Object Text.UTF8Encoding $false))
Write-Host "== SHA256 $hash"

Write-Host "== GitHub 릴리스 $tag 업로드 중..."
$title = "BG Boost $version"
if ($Notes) { gh release create $tag $exe $json --repo $Repo --title $title --notes $Notes }
else { gh release create $tag $exe $json --repo $Repo --title $title --notes "BG Boost $version" }
if ($LASTEXITCODE -ne 0) { throw "업로드 실패" }
Write-Host "== 완료. 친구들 PC는 다음 확인 때 $tag 로 자동 업데이트됩니다."
