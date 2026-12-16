#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SRC_ROOT="$SCRIPT_DIR/../preview/assets"
DST_ROOT="$SCRIPT_DIR/Assets/Art/Imported"

mkdir -p "$DST_ROOT"
COPIED=0

for folder in east recruits units buildings buildings/Textures nature surfaces; do
  if [ -d "$SRC_ROOT/$folder" ]; then
    mkdir -p "$DST_ROOT/$folder"
    for f in "$SRC_ROOT/$folder"/*; do
      [ -f "$f" ] || continue
      case "$f" in
        *.glb|*.png|*.jpg|*.obj|*.mtl)
          cp -f "$f" "$DST_ROOT/$folder/"
          COPIED=$((COPIED + 1))
          ;;
      esac
    done
  fi
done

echo "Synced $COPIED art files to $DST_ROOT"
pwsh -NoProfile -File "$SCRIPT_DIR/sync-voice.ps1"
