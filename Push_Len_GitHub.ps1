$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host "  DANG KET NOI TAI KHOAN GITHUB (phanchinhs)..." -ForegroundColor Cyan
Write-Host "  (Neu cua so Git Credential Manager hien len, hay bam" -ForegroundColor Yellow
Write-Host "   'Sign in with your browser' de cap quyen 1 lan duy nhat)" -ForegroundColor Yellow
Write-Host "==========================================================" -ForegroundColor Cyan

$credInput = "protocol=https`nhost=github.com`n`n"
$credOut = $credInput | git credential fill
$credOut | git credential approve
$userLine = ($credOut -split "`r?`n") | Where-Object { $_ -like "username=*" } | Select-Object -First 1
$passLine = ($credOut -split "`r?`n") | Where-Object { $_ -like "password=*" } | Select-Object -First 1

if (-not $passLine) {
    Write-Host "Chua nhan duoc xac thuc GitHub. Vui long thu lai." -ForegroundColor Red
    Read-Host "Nhan Enter de dong"
    exit 1
}

$ghUser = if ($userLine) { $userLine.Substring(9).Trim() } else { "phanchinhs" }
$token = $passLine.Substring(9).Trim()
$repoName = "Gigabyte-G25F2-Tactical-Hub"

$headers = @{
    "Authorization" = "Bearer $token"
    "Accept"        = "application/vnd.github+json"
    "User-Agent"    = "GigabyteG25F2Hub"
}

# Resolve actual authenticated GitHub login
try {
    $me = Invoke-RestMethod -Method Get -Uri "https://api.github.com/user" -Headers $headers -TimeoutSec 15
    if ($me.login) { $ghUser = $me.login }
} catch {}

Write-Host "Dang khoi tao repository https://github.com/$ghUser/$repoName ..." -ForegroundColor Cyan
$body = @{
    name        = $repoName
    description = "Tactical OSD, Game Assist, Eagle Eye & Pixel-Perfect 1:1 Valorant Crosshair Hub for Gigabyte G25F 2 and Multi-Monitor Windows"
    private     = $false
} | ConvertTo-Json

try {
    Invoke-RestMethod -Method Post -Uri "https://api.github.com/user/repos" -Headers $headers -Body $body -ContentType "application/json; charset=utf-8" -TimeoutSec 15 | Out-Null
    Write-Host "Da tao repository moi thanh cong!" -ForegroundColor Green
} catch {
    Write-Host "Repository da ton tai hoac san sang nhan code." -ForegroundColor Yellow
}

$remoteUrl = "https://github.com/$ghUser/$repoName.git"
git remote remove origin 2>$null
git remote add origin $remoteUrl

Write-Host "Dang day ma nguon, README.md va hinh anh minh hoa len GitHub..." -ForegroundColor Cyan
git push -u origin main

Write-Host ""
Write-Host "HOAN TAT! Mo trang GitHub: https://github.com/$ghUser/$repoName" -ForegroundColor Green
Start-Process "https://github.com/$ghUser/$repoName"
Read-Host "Nhan Enter de dong cua so nay"
