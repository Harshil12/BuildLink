param(
    [string]$DatabaseConnection = 'Host=127.0.0.1;Port=55432;Database=buildlink_local;Username=buildlink',
    [string]$MailpitPath = '.data/mailpit-v1.34.1/mailpit.exe',
    [int]$WebPort = 13000
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
$logDir = Join-Path $root '.data/local-app'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
if (-not (Test-Path -LiteralPath $MailpitPath)) { throw 'Mailpit executable was not found. Set -MailpitPath to a local installation.' }
foreach ($port in $WebPort, 11025, 18025, 18080, 18081) {
    if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) { throw "Port $port is already in use. Stop the existing service before starting another copy." }
}
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:18080'
$env:ConnectionStrings__BuildLink = $DatabaseConnection
$env:ObjectStorage__Provider = 'LocalDevelopment'
$env:LocalObjectStorage__Path = Join-Path $logDir 'objects'
$env:DevelopmentMail__Host = '127.0.0.1'
$env:DevelopmentMail__Port = '11025'
$env:ReverseProxy__KnownProxies = '127.0.0.1'
$env:Logging__LogLevel__Default = 'Warning'
$env:API_ORIGIN = 'http://127.0.0.1:18081'
$processes = @()
try {
    $processes += Start-Process -FilePath (Resolve-Path -LiteralPath $MailpitPath).Path -ArgumentList '--smtp','127.0.0.1:11025','--listen','127.0.0.1:18025' -WindowStyle Hidden -PassThru -RedirectStandardOutput "$logDir/mail.out.log" -RedirectStandardError "$logDir/mail.err.log"
    $processes += Start-Process -FilePath 'node.exe' -ArgumentList 'scripts/dev-proxy.cjs' -WorkingDirectory $root -WindowStyle Hidden -PassThru -RedirectStandardOutput "$logDir/proxy.out.log" -RedirectStandardError "$logDir/proxy.err.log"
    $processes += Start-Process -FilePath 'dotnet.exe' -ArgumentList 'run','--no-build','--project','src/backend/BuildLink.Api/BuildLink.Api.csproj' -WorkingDirectory $root -WindowStyle Hidden -PassThru -RedirectStandardOutput "$logDir/api.out.log" -RedirectStandardError "$logDir/api.err.log"
    $processes += Start-Process -FilePath 'cmd.exe' -ArgumentList '/c',"npm run dev -- --hostname 127.0.0.1 --port $WebPort" -WorkingDirectory (Join-Path $root 'src/frontend') -WindowStyle Hidden -PassThru -RedirectStandardOutput "$logDir/web.out.log" -RedirectStandardError "$logDir/web.err.log"
    $processes | Select-Object Id, ProcessName, StartTime | Export-Csv -NoTypeInformation -LiteralPath "$logDir/processes.csv"
    Write-Output "Starting BuildLink at http://127.0.0.1:$WebPort and local mail at http://127.0.0.1:18025."
    Write-Output "Logs and process IDs: $logDir"
} catch {
    foreach ($process in $processes) { if (-not $process.HasExited) { Stop-Process -Id $process.Id -ErrorAction SilentlyContinue } }
    throw
}
