#!/usr/bin/env bash
# Enables the repo's custom git merge drivers in this clone (git doesn't take driver commands from
# .gitattributes, for safety). Run once per clone; worktrees share the setting. See registry_merge.py and
# Tools/maps/mapmerge.py.
set -euo pipefail
git config merge.ss3d-registry.name "SS3D asset registry merge (union of entries by GUID)"
git config merge.ss3d-registry.driver 'python3 -I -B "$(git rev-parse --show-toplevel)/Tools/merge/registry_merge.py" %O %A %B %P'
git config merge.ss3d-map.name "SS3D station map merge (three-way, thing by thing)"
git config merge.ss3d-map.driver 'python3 -I -B "$(git rev-parse --show-toplevel)/Tools/maps/mapmerge.py" --driver %O %A %B %P'
echo "ss3d-registry and ss3d-map merge drivers enabled."
