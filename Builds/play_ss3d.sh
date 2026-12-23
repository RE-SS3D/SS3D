#!/usr/bin/env bash
# Start the Linux client, with the one driver setting some AMD cards need.
# With no arguments it opens the main menu; any arguments (e.g. -ip=... -ckey=...) are passed on.
#
# With Resizable BAR off, an AMD card shows the CPU only a 256 MB window of its memory. Mesa's Vulkan driver (RADV)
# still puts what the CPU writes each frame in there; once it is full the game stalls while walking (70 fps for 166).
# "nosam" keeps those buffers in ordinary memory. Turning Resizable BAR on in the BIOS cures it as well.
set -euo pipefail
SCRIPT_DIR="$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)"
CARDS="${SS3D_DRM_PATH:-/sys/class/drm}" # another folder in the tests

has_small_window() {
    local card visible total
    for card in "$CARDS"/card*/device; do
        [ "$(cat "$card/vendor" 2>/dev/null)" = "0x1002" ] || continue
        visible="$(cat "$card/mem_info_vis_vram_total" 2>/dev/null || true)"
        total="$(cat "$card/mem_info_vram_total" 2>/dev/null || true)"
        # A card with little memory of its own (integrated graphics) may show all of it.
        if [ -n "$visible" ] && [ -n "$total" ] && [ "$visible" -le 268435456 ] && [ "$visible" -lt "$total" ]; then
            return 0
        fi
    done
    return 1
}

# A setting of the player's own that names sam either way stands.
case ",${RADV_PERFTEST:-}," in
    *,sam,*|*,nosam,*) ;;
    *) if has_small_window; then export RADV_PERFTEST="${RADV_PERFTEST:+$RADV_PERFTEST,}nosam"; fi ;;
esac

if [ "$#" -eq 0 ]; then set -- -forceLauncher; fi
exec "$SCRIPT_DIR/Game/SS3D-Client" "$@"
