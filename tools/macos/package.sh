#!/bin/sh
# Обе архитектуры собираются на macOS с установленным .NET 10 SDK.
set -eu
cd "$(dirname "$0")/../.."
if [ "$(uname -s)" != Darwin ]; then
    echo "Для создания и подписи пакета .app нужна macOS." >&2
    exit 1
fi
case "${1:-$(uname -m)}" in
    arm64|osx-arm64) rid=osx-arm64; cpu=arm64 ;;
    x86_64|osx-x64) rid=osx-x64; cpu=x86_64 ;;
    *) echo "Укажите osx-arm64 или osx-x64." >&2; exit 1 ;;
esac

out="$PWD/bin/macos"
mkdir -p "$out"
work=$(mktemp -d "$out/build.XXXXXXXX")
app="$work/Spektr.app"
bin="$app/Contents/MacOS"
resources="$app/Contents/Resources"
mkdir -p "$resources"
cp tools/macos/Info.plist "$app/Contents/Info.plist"
cp src/Spektr.Desktop/Assets/OFL-Manrope.txt "$resources/"
plutil -lint "$app/Contents/Info.plist"

/bin/sh .vscode/dotnet-mac.sh publish src/Spektr.Desktop \
    -c Release -r "$rid" --self-contained true -o "$bin" \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false \
    -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
chmod +x "$bin/Spektr.Desktop"
for name in Spektr.Desktop libAvaloniaNative.dylib \
    libSkiaSharp.dylib libHarfBuzzSharp.dylib; do
    test -s "$bin/$name" || { echo "Отсутствует $name" >&2; exit 1; }
done

# Локальная подпись без Apple Developer ID. Сначала подписываем вложенные файлы.
for native in "$bin"/*.dylib; do
    lipo "$native" -verify_arch "$cpu"
    codesign --force --sign - "$native"
done
lipo "$bin/Spektr.Desktop" -verify_arch "$cpu"
codesign --force --sign - "$app"
codesign --verify --deep --strict --verbose=2 "$app"

archive="Spektr-$rid.zip"
ditto -c -k --keepParent "$app" "$work/$archive"
mv -f "$work/$archive" "$out/$archive"
echo "Приложение готово в $app"
echo "Архив для переноса на другой Mac находится в $out/$archive"
