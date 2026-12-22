#!/usr/bin/env bash
# Between the attempts of the unity-build action. Usage: attempt.sh prepare <n> | check <n> <attempts>
set -euo pipefail
cd "$GITHUB_WORKSPACE"
marker="$RUNNER_TEMP/unity-build-attempt"

license_dir() {
  # game-ci's entrypoint mkdirs this as root, then su's to the host user (runAsHostUser), which cannot write
  # UnityLicenseFile.ulf into it ("Permission denied"). mkdir -p keeps an existing dir, so creating it here gives
  # the host user ownership. No attempt leaves it usable for the next.
  [[ "${SELF_HOSTED:-}" == true ]] || return 0
  rm -rf "$GITHUB_WORKSPACE/_activate-license~"
  mkdir -p "$GITHUB_WORKSPACE/_activate-license~"
}

case "$1" in
  prepare)
    # Seconds before attempts 2 and 3; the builder has already retried the activation for about 12 minutes by then.
    waits=(0 0 180 360)
    delay=${waits[$2]}
    if (( delay > 0 )); then
      echo "Waiting ${delay}s before attempt $2"
      sleep "$delay"
    fi
    license_dir
    touch "$marker"
    ;;
  check)
    # The builder leaves no log file. It activates outside the project and stops there when that fails, so a Library/
    # with nothing written since `prepare` means the project never opened.
    if [[ -d Library ]] && [[ -n "$(find Library -newer "$marker" -print -quit)" ]]; then
      echo "::error::The build failed after Unity opened the project; see attempt $2 above"
    elif (( $2 < $3 )); then
      echo "::warning::Unity never opened the project in attempt $2 of $3, most likely for want of a license; trying again"
      echo "retry=true" >> "$GITHUB_OUTPUT"
    else
      echo "::error::Unity never opened the project in $3 attempts, most likely for want of a license: start the run again later"
    fi
    ;;
  *) echo "usage: attempt.sh prepare <n> | check <n> <attempts>" >&2; exit 2 ;;
esac
