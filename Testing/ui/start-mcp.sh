#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
source Tools/platform.sh
venv="artifacts/unity-mcp/venv"
if [[ ! -x "$(venv_bin "$venv" mcp-for-unity)" ]]; then
    "$(host_python)" -m venv "$venv"
    "$(venv_bin "$venv" python)" -m pip install -r Testing/ui/requirements-mcp.txt
fi
export UNITY_MCP_DISABLE_TELEMETRY=true
exec "$(venv_bin "$venv" mcp-for-unity)" --transport http --http-url "${SS3D_MCP_URL:-http://127.0.0.1:8080}"
