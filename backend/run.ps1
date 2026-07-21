# Starts the Parametric VR backend on all interfaces (so the Quest can reach it).
# Usage:  .\run.ps1
$uv = "$env:USERPROFILE\.local\bin\uv.exe"
if (-not (Test-Path $uv)) { $uv = "uv" }

Write-Host "LAN addresses the headset can use:" -ForegroundColor Cyan
Get-NetIPAddress -AddressFamily IPv4 |
    Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" } |
    ForEach-Object { Write-Host ("  http://{0}:8000" -f $_.IPAddress) -ForegroundColor Green }

& $uv run uvicorn app.main:app --host 0.0.0.0 --port 8000
