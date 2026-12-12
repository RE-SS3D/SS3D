#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."
source Tools/platform.sh
version=$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt)
editor=${SS3D_UNITY_EDITOR:-$(default_unity_editor "$version")}
if [[ ! -x "$editor" ]]; then
    echo "Unity $version not found at $editor. Set SS3D_UNITY_EDITOR to its executable." >&2
    exit 1
fi
mkdir -p artifacts/ui
root=$(native_path "$PWD")
exec "$editor" -projectPath "$root" \
    -executeMethod SS3D.Editor.Automation.UnityMcpBootstrap.Connect \
    -logFile "$root/artifacts/ui/editor.log"
