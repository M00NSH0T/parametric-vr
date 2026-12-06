# Starts the Parametric VR backend on all interfaces (so the Quest can reach it).
# Usage:  .\run.ps1 [-Port 8001] [-BindHost 127.0.0.1]
param([ValidateRange(1,65535)][int]$Port=8000,[string]$BindHost='0.0.0.0')

# A running terminal/Codex process may predate variables added in Windows.
# Refresh only missing provider variables, without displaying their values.
foreach ($providerName in @('OPENAI_API_KEY','openai_vr','MESHY_API_KEY','SKETCHFAB_TOKEN')) {
    if (-not [Environment]::GetEnvironmentVariable($providerName,'Process')) {
        foreach ($providerScope in @('User','Machine')) {
            $providerValue=[Environment]::GetEnvironmentVariable($providerName,$providerScope)
            if ($providerValue) {
                [Environment]::SetEnvironmentVariable($providerName,$providerValue,'Process')
                break
            }
        }
    }
}
if (-not $env:OPENAI_API_KEY -and $env:openai_vr) { $env:OPENAI_API_KEY=$env:openai_vr }

if (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) {
    if ($PSBoundParameters.ContainsKey('Port')) { throw "Port $Port is already in use. Choose another port with -Port." }
    do { $Port++ } while ($Port -lt 8010 -and (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue))
    if (Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) { throw 'Ports 8000–8010 are occupied. Choose a free port with -Port.' }
}
$uv = "$env:USERPROFILE\.local\bin\uv.exe"
if (-not (Test-Path $uv)) { $uv = "uv" }

Write-Host "LAN addresses the headset can use:" -ForegroundColor Cyan
Get-NetIPAddress -AddressFamily IPv4 |
    Where-Object { $_.IPAddress -notlike "127.*" -and $_.IPAddress -notlike "169.254.*" } |
    ForEach-Object { Write-Host ("  http://{0}:{1}" -f $_.IPAddress,$Port) -ForegroundColor Green }

Push-Location $PSScriptRoot
try { & $uv run uvicorn app.main:app --host $BindHost --port $Port }
finally { Pop-Location }
