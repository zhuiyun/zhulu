#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# Use the same model allowlist, external textures and voice export on CI and Windows.
exec pwsh -NoProfile -NonInteractive -File "$SCRIPT_DIR/sync-assets.ps1"
