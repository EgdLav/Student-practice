$ErrorActionPreference = 'Stop'
$solution = Join-Path $PSScriptRoot 'Up321.sln'
$serverDir = Join-Path $PSScriptRoot 'Up321.Server'
$serverDll = Join-Path $serverDir 'bin/Debug/net8.0/Up321.Server.dll'
$desktop = Join-Path $PSScriptRoot 'Up321.Desktop/bin/Debug/net8.0/Up321.Desktop.exe'
$healthUrl = 'http://127.0.0.1:5269/api/health'

function Test-Up321 {
    try {
        $health = Invoke-RestMethod $healthUrl -TimeoutSec 2
        return $health.database -eq 'up321' -and $health.postgreSql -eq 18
    }
    catch { return $false }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    dotnet build $solution --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось собрать Up321.' }
}
finally { Pop-Location }

$server = $null
try {
    if (-not (Test-Up321)) {
        $server = Start-Process -FilePath 'dotnet' -ArgumentList ('"' + $serverDll + '"') -WorkingDirectory $serverDir -WindowStyle Hidden -PassThru
        $ready = $false
        for ($attempt = 0; $attempt -lt 14 -and -not $server.HasExited; $attempt++) {
            if (Test-Up321) { $ready = $true; break }
            Start-Sleep -Milliseconds 300
        }
        if (-not $ready) {
            throw 'Сервер Up321 недоступен. Проверьте PostgreSQL 18, параметры подключения и порт API 5269. Для вывода ошибки запустите dotnet run --project Up321.Server.'
        }
    }
    Start-Process -FilePath $desktop -Wait
}
finally {
    if ($null -ne $server -and -not $server.HasExited) { Stop-Process -Id $server.Id }
}
