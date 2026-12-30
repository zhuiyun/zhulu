#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
python3 book.py --check
work="${RUNNER_TEMP:-${TMPDIR:-/tmp}}/zhulu-voice-render"
mkdir -p "$work"
python3 -m venv "$work/venv"
py="$work/venv/bin/python"
"$py" -m pip install --disable-pip-version-check --only-binary=:all: sherpa-onnx==1.12.29 numpy==2.2.6 soundfile==0.13.1
name=kokoro-multi-lang-v1_1
if [[ ! -e "$work/$name/.complete" ]]; then
  curl --retry 4 -fLsS "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/$name.tar.bz2" -o "$work/model.tar.bz2"
  echo "6875844c082121da6e448dcb1e7f22f579042589e48611907a7d4913e88bed62  $work/model.tar.bz2" | sha256sum --check
  tar -xjf "$work/model.tar.bz2" --no-same-owner -C "$work"
  touch "$work/$name/.complete"
fi
"$py" -u render.py "$work/$name" "$@"
