#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export OPENBLAS_NUM_THREADS=1
dest="$(cd ../../Assets/Resources && pwd)/ZhuluAudio"
mkdir -p "$dest/Music" "$dest/Sfx"
python3 score.py --out "$dest/Music"
python3 verify_score.py "$dest/Music"
python3 foley.py --out "$dest/Sfx"
python3 validate.py "$dest/Sfx"
