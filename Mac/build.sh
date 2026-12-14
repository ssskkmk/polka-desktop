#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p dist
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
app="$tmp/Polka.app"
bin="$app/Contents/MacOS"
ui="$app/Contents/Resources/ui"
mkdir -p "$bin" "$ui"
cp -R extension/. "$ui/"
cp Mac/mac.css Mac/mac.js "$ui/"
python3 - "$ui" <<'PY'
from pathlib import Path
import sys
ui=Path(sys.argv[1])
for p in [ui/'panel.html',ui/'panel.js',ui/'customization.js']:
    s=p.read_text()
    for a,b in [('<body>','<link rel="stylesheet" href="mac.css"><body>'),('Проводник','Finder'),('Ctrl+C','⌘C'),('Windows','macOS'),('Win+','⌘+'),('Alt+','⌥+'),('<script src="desktop.js">','<script src="mac.js"></script><script src="desktop.js">')]:
        s=s.replace(a,b)
    if p.name == "panel.js":
        s=s.replace("render('downloads',shelfItems.downloads);","render('downloads',shelfItems.downloads);window.polkaAccess(shelfItems);")
        s=s.replace("else status(r.ready?", "else if(r.pasteBlocked)status('Вставьте вручную через ⌘V');else if(r.manual)status('Выберите карточку, затем нажмите ⌘V в нужном окне');else status(r.ready?")
    p.write_text(s)
PY
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Polka</string>
<key>CFBundleDisplayName</key><string>Полка файлов</string>
<key>CFBundleExecutable</key><string>Polka</string>
<key>CFBundleIdentifier</key><string>com.ssskkmk.polka.desktop</string>
<key>CFBundleShortVersionString</key><string>2.0.0</string>
<key>CFBundleVersion</key><string>12</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>LSMinimumSystemVersion</key><string>14.0</string>
<key>LSUIElement</key><true/>
<key>NSDownloadsFolderUsageDescription</key><string>Показать недавние файлы в разделе «Загрузки».</string>
</dict></plist>
PLIST
plutil -lint "$app/Contents/Info.plist"
for arch in arm64 x86_64; do
  xcrun swiftc -swift-version 5 -target "$arch-apple-macos14.0" -O Mac/*.swift -o "$tmp/$arch"
done
lipo -create "$tmp/arm64" "$tmp/x86_64" -output "$bin/Polka"
codesign --force --sign - "$app"
codesign --verify --strict "$app"
lipo -archs "$bin/Polka"
"$bin/Polka" --test
mkdir "$tmp/Polka-macOS"
mv "$app" "$tmp/Polka-macOS/"
cp -R demo "$tmp/Polka-macOS/"
cp Mac/README.md "$tmp/Polka-macOS/Инструкция.txt"
python3 - "$tmp/Polka-macOS" <<'PY'
from pathlib import Path
import sys, zipfile
folder = Path(sys.argv[1])
archive = Path("dist/Polka-macOS.zip")
with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as z:
    for path in sorted(folder.rglob("*")):
        if path.is_file():
            z.write(path, path.relative_to(folder.parent).as_posix())
with zipfile.ZipFile(archive) as z:
    assert z.testzip() is None
    assert "Polka-macOS/Инструкция.txt" in z.namelist()
    assert "Polka-macOS/demo/Программа/Расписание.csv" in z.namelist()
PY
ditto -x -k dist/Polka-macOS.zip "$tmp/check"
checked="$tmp/check/Polka-macOS/Polka.app"
codesign --verify --strict "$checked"
test -x "$checked/Contents/MacOS/Polka"
test -f "$tmp/check/Polka-macOS/Инструкция.txt"
"$checked/Contents/MacOS/Polka" --test
