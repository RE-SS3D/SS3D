#!/usr/bin/env bash
# Enables the repo's custom git merge drivers in this clone (git doesn't take driver commands from
# .gitattributes, for safety). Run once per clone; worktrees share the setting. See registry_merge.py.
set -euo pipefail
git config merge.ss3d-registry.name "SS3D asset registry merge (union of entries by GUID)"
git config merge.ss3d-registry.driver 'python3 -I -B "$(git rev-parse --show-toplevel)/Tools/merge/registry_merge.py" %O %A %B %P'
echo "ss3d-registry merge driver enabled."
