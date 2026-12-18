#!/bin/sh
# VS Code, запущенный из Finder, может получить другой PATH, чем Терминал.
cd "$(dirname "$0")/.." || exit 1

for cli in "$(command -v dotnet)" /usr/local/share/dotnet/dotnet /usr/local/bin/dotnet \
    /opt/homebrew/bin/dotnet /opt/homebrew/opt/dotnet@10/bin/dotnet \
    /usr/local/opt/dotnet@10/bin/dotnet "$HOME/.dotnet/dotnet" /usr/local/share/dotnet/x64/dotnet
do
    [ -x "$cli" ] || continue
    # Проверка из корня проекта учитывает версию SDK в global.json.
    if "$cli" --version >/dev/null 2>&1; then
        export PATH="${cli%/*}:$PATH"
        exec "$cli" "$@"
    fi
done

echo 'Для этих проектов нужен .NET 10 SDK. Скачайте установщик macOS с https://dotnet.microsoft.com/download/dotnet/10.0' >&2
echo 'Для процессоров Apple M нужен Arm64, для Intel — x64. После установки повторите задачу.' >&2
exit 1
