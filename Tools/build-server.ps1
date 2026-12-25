# Собирает папку сервера, которую можно запускать двойным щелчком или скопировать на Linux.
# Запуск из корня проекта: powershell -ExecutionPolicy Bypass -File Tools\build-server.ps1
param([string]$out = "$PSScriptRoot\..\Build\Server")
$ErrorActionPreference = 'Stop'; [Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = (Resolve-Path "$PSScriptRoot\..").Path; $out = [IO.Path]::GetFullPath($out)

# .NET 8 идёт вместе с Unity. Если его там нет, берётся установленный в системе
$sdk = Get-ChildItem "$env:ProgramFiles\Unity\Hub\Editor\*\Editor\Data\DotNetSdk\dotnet.exe" -ErrorAction SilentlyContinue | Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
if (-not $sdk) { $c = Get-Command dotnet -ErrorAction SilentlyContinue; if (-not $c) { throw 'Не найден .NET SDK 8 или новее.' }; $sdk = $c.Source }
$net = Split-Path $sdk

$dll = "$out\app\sverdlovsk20-server.dll"; if (Test-Path $dll) { try { [IO.File]::Open($dll, 'Open', 'ReadWrite', 'None').Close() } catch { throw "Сервер из папки $out сейчас запущен. Остановите его и повторите." } }
New-Item -ItemType Directory -Force "$out\app" | Out-Null
& $sdk publish "$root\Server\Sverdlovsk20.Server.csproj" -c Release -p:UseAppHost=false -p:BaseOutputPath=obj/publish/ -o "$out\app" -v q -clp:NoSummary
if ($LASTEXITCODE) { throw 'Сервер не собрался.' }

# Среда .NET для Windows кладётся рядом, чтобы ничего не устанавливать
$ver = Get-ChildItem "$net\shared\Microsoft.NETCore.App" -Directory | Where-Object Name -like '8.*' | Sort-Object { [version]$_.Name } | Select-Object -Last 1 -ExpandProperty Name
if ($ver) {
    foreach ($d in "host\fxr\$ver", "shared\Microsoft.NETCore.App\$ver") { if (-not (Test-Path "$net\$d")) { throw "Нет папки $net\$d" }; New-Item -ItemType Directory -Force "$out\dotnet\$d" | Out-Null; Copy-Item "$net\$d\*" "$out\dotnet\$d" -Recurse -Force }
    Copy-Item "$net\dotnet.exe", "$net\LICENSE.txt", "$net\ThirdPartyNotices.txt" "$out\dotnet" -Force
} else { Write-Warning 'Среда .NET 8 не найдена, папка dotnet не создана. На Windows её придётся установить.' }

Copy-Item "$root\Server\deploy\*" $out -Force; Copy-Item "$root\Server\README.md" $out -Force
"Готово: $out, $([Math]::Round((Get-ChildItem $out -Recurse -File | Where-Object FullName -notlike "$out\saves\*" | Measure-Object Length -Sum).Sum / 1MB)) МБ"
