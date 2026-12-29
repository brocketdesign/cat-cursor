#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
data=${XDG_DATA_HOME:-$HOME/.local/share}
app=$data/cat-cursor
uuid=cat-pointer@brocketdesign.github.io
helper=$data/gnome-shell/extensions/$uuid
launcher=$data/applications/io.github.brocketdesign.CatCursor.desktop
for path in "$app" "$helper" "$launcher" "$HOME/.local/bin/cat-cursor"; do
    if [ -e "$path" ] || [ -L "$path" ]; then
        echo "Already exists: $path" >&2
        exit 1
    fi
done
/usr/bin/python3 -c 'import gi, cairo, gi._gi_cairo; gi.require_version("Gtk", "3.0"); from gi.repository import Gtk'
command -v gnome-extensions >/dev/null
mkdir -p "$app/linux" "$app/Languages" "$app/Sounds" "$helper" "$data/applications" "$HOME/.local/bin"
install -m755 linux/cat-cursor "$app/linux/"
cp linux/pet.py "$app/linux/"
cp Languages/*.json "$app/Languages/"
cp Sounds/tap.wav "$app/Sounds/"
cp linux/helper/extension.js linux/helper/metadata.json "$helper/"
ln -s "$app/linux/cat-cursor" "$HOME/.local/bin/cat-cursor"
cat > "$launcher" <<EOF
[Desktop Entry]
Type=Application
Name=Cat Cursor
Comment=An animated pet that follows your pointer
Exec="$app/linux/cat-cursor"
Icon=face-smile
Categories=Utility;
Terminal=false
EOF
echo 'Sign out and back in, then launch Cat Cursor from Applications.'
