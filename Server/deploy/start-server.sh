#!/bin/sh
# Сервер Свердловска-20 на Linux без Docker. Нужна среда .NET 8 или новее: dotnet --list-runtimes
cd "$(dirname "$0")" || exit 1
if ! command -v dotnet >/dev/null 2>&1; then
    echo "Не найдена среда .NET. В Ubuntu: sudo apt install dotnet-runtime-8.0"
    echo "Другие системы: https://learn.microsoft.com/dotnet/core/install/linux"
    exit 1
fi
exec dotnet app/sverdlovsk20-server.dll --saves "$PWD/saves" "$@"
