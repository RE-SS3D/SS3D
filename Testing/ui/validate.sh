#!/usr/bin/env bash
# Validation in the open editor: preflight → compile → EditMode by default; add focused steps with --steps.
# Usage: Testing/ui/validate.sh [--steps a,b|--nightly|--weekly]. Run outside the agent Bash sandbox (X11 watchdog).
# Runs in Git Bash on Windows too (Tools/platform.sh).
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
source Tools/platform.sh
exec "$(venv_bin artifacts/unity-mcp/venv python)" Testing/ui/validate.py "$@"
