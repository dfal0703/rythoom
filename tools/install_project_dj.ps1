# Project DJ Godot(addons/Project_DJ_Godot) 설치/갱신 — Windows 바이너리만 받는다.
# 사용: powershell -ExecutionPolicy Bypass -File tools/install_project_dj.ps1
# 필요: git, git-lfs, 7-Zip. Godot 에디터가 켜져 있으면 DLL이 잠겨 있으니 먼저 닫을 것.
# LFS 객체는 에셋 제작자 서버(.lfsconfig의 pdje.uk)에서 받는다.
param(
    [string]$Commit = "e5af5af18d74e9f4e9f67f5b9430c47e2a6c6a01"
)
$ErrorActionPreference = "Stop"

$repoUrl = "https://github.com/Rliop913/Project_DJ_Godot.git"
$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$dest = Join-Path $projectRoot "addons\Project_DJ_Godot"
$work = Join-Path ([IO.Path]::GetTempPath()) ("pdj_install_" + [guid]::NewGuid().ToString("N").Substring(0, 8))

function Find-SevenZip {
    $cmd = Get-Command 7z -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($p in @("$env:ProgramFiles\7-Zip\7z.exe", "${env:ProgramFiles(x86)}\7-Zip\7z.exe", "$env:LOCALAPPDATA\Programs\7-Zip\7z.exe")) {
        if (Test-Path $p) { return $p }
    }
    throw "7-Zip을 찾을 수 없습니다. 설치 후 다시 실행하세요."
}

foreach ($tool in @("git")) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool 이(가) 필요합니다." }
}
git lfs version | Out-Null
if ($LASTEXITCODE -ne 0) { throw "git-lfs가 필요합니다." }
$sevenZip = Find-SevenZip

try {
    $env:GIT_LFS_SKIP_SMUDGE = "1"
    git init -q $work
    git -C $work remote add origin $repoUrl
    git -C $work fetch -q --depth 1 origin $Commit
    git -C $work checkout -q FETCH_HEAD
    git -C $work lfs install --local | Out-Null

    $include = "addons/Project_DJ_Godot/win,addons/Project_DJ_Godot/onnx_models,addons/Project_DJ_Godot/examples,addons/Project_DJ_Godot/PDJE_Wrapper.gdextension"
    git -C $work lfs pull --include=$include
    if ($LASTEXITCODE -ne 0) { throw "git lfs pull 실패" }

    $src = Join-Path $work "addons\Project_DJ_Godot"
    foreach ($archive in Get-ChildItem (Join-Path $src "win") -Recurse -Filter "*.7z.001") {
        & $sevenZip e $archive.FullName "-o$($archive.DirectoryName)" -aoa | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "압축 해제 실패: $($archive.Name)" }
        $stem = $archive.Name -replace "\.001$", ""
        Remove-Item (Join-Path $archive.DirectoryName "$stem.*") -Force
    }

    if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
    New-Item -ItemType Directory -Force $dest | Out-Null
    foreach ($item in @("win", "onnx_models", "examples", "PDJE_Wrapper.gdextension", "LICENSE")) {
        Copy-Item (Join-Path $src $item) $dest -Recurse -Force
    }
    foreach ($ver in @("PDJE_VERSION", "PDJE_WRAPPER_VERSION")) {
        Copy-Item (Join-Path $work $ver) $dest -Force
    }

    $core = (Get-Content (Join-Path $dest "PDJE_VERSION") -Raw).Trim()
    $wrapper = (Get-Content (Join-Path $dest "PDJE_WRAPPER_VERSION") -Raw).Trim()
    Write-Host "설치 완료: PDJE $core / wrapper $wrapper (commit $Commit) -> $dest"
}
finally {
    Remove-Item Env:\GIT_LFS_SKIP_SMUDGE -ErrorAction SilentlyContinue
    if (Test-Path $work) { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }
}
