#!/usr/bin/env bash
# Refresh, recompile and list every compiler/analyzer error in the open editor; nonzero on failure.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
source Tools/platform.sh
exec "$(venv_bin artifacts/unity-mcp/venv python)" Testing/ui/validate.py --steps compile "$@"
