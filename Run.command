#!/bin/sh
# Finder запускает файл из произвольного каталога.
set -eu
cd "$(dirname "$0")"
exec /bin/sh .vscode/dotnet-mac.sh run --project src/Spektr.Desktop --configuration Release
