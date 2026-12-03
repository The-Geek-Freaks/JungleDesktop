#!/bin/sh
# Install only a user-level application menu entry for an existing unpacked bundle.
set -eu
bundle_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
exe="$bundle_dir/JungleDesktop"
if [ ! -x "$exe" ] && [ -x "$bundle_dir/../JungleDesktop" ]; then exe="$bundle_dir/../JungleDesktop"; fi
[ -x "$exe" ] || { printf '%s\n' "Executable not found: $exe" >&2; exit 1; }
case "$exe" in *'
'*) printf '%s\n' 'A newline in the bundle path is unsupported.' >&2; exit 1;; esac
appdir="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
mkdir -p "$appdir"
escaped=$(printf '%s' "$exe" | sed 's/\\/\\\\/g; s/"/\\"/g; s/\$/\\$/g; s/`/\\`/g; s/%/%%/g')
cat > "$appdir/jungledesktop.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=JungleDesktop
Comment=USB desktop display bridge
Exec="$escaped"
Terminal=false
Categories=Utility;
EOF
printf 'Installed %s\n' "$appdir/jungledesktop.desktop"
