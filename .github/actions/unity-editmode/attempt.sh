#!/usr/bin/env bash
# Between the attempts of the unity-editmode action. Usage: attempt.sh prepare <n> | check <n> <attempts>
set -euo pipefail
cd "$GITHUB_WORKSPACE"
log=artifacts/editmode.log
results=artifacts/editmode-results.xml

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
    # Seconds before attempts 2-5, plus up to 30 so two jobs that failed together don't retry together.
    waits=(0 0 60 120 240 360)
    delay=${waits[$2]}
    if (( delay > 0 )); then
      delay=$((delay + RANDOM % 31))
      echo "Waiting ${delay}s before attempt $2"
      sleep "$delay"
    fi
    # `check` reads the log, so it must be this attempt's log or none. On GitHub-hosted runners the container writes
    # artifacts/ as root, so a plain rm there is refused; hence sudo. The self-hosted container runs as the host user.
    rm -f "$log" "$results" 2>/dev/null || sudo -n rm -f "$log" "$results"
    license_dir
    ;;
  check)
    # A licensing failure leaves no editor log, or one that says so. Compile errors and failed tests leave a log
    # without those lines.
    if [[ -f "$log" ]] && ! grep -qE 'No valid Unity Editor license found|entitlement groups and 0 free entitlements|License is not active' "$log"; then
      echo "::error::The EditMode run failed after Unity started with a license; see attempt $2 above"
    elif (( $2 < $3 )); then
      echo "::warning::Unity got no license in attempt $2 of $3 (look for 'Status: 408' or 'assigned no seat' above); trying again"
      echo "retry=true" >> "$GITHUB_OUTPUT"
    else
      echo "::error::Unity got no license in $3 attempts, so nothing ran. This is Unity's license server or our seat, not the code: start the run again later"
      echo "SS3D_UNITY_NO_LICENSE=true" >> "$GITHUB_ENV"
    fi
    ;;
  *) echo "usage: attempt.sh prepare <n> | check <n> <attempts>" >&2; exit 2 ;;
esac
