# Sourced by the repo's bash tools so they run the same in Git Bash on Windows (the shell Claude Code's
# Bash tool uses there) as on Linux. Windows differs in three places: a venv keeps its programs in
# Scripts/*.exe, not bin/; Unity Hub installs under C:\Program Files; and python3 is often the
# Microsoft Store stub, which prints a hint and exits.

is_windows() {
    [[ ${OSTYPE:-} == msys* || ${OSTYPE:-} == cygwin* ]]
}

# A venv's program by name: venv_bin artifacts/unity-mcp/venv python
venv_bin() {
    if [[ -d "$1/Scripts" ]]; then
        echo "$1/Scripts/$2.exe"
    else
        echo "$1/bin/$2"
    fi
}

# The first real Python 3.10+ on PATH.
host_python() {
    local candidate
    for candidate in python3 python py; do
        if command -v "$candidate" >/dev/null 2>&1 \
            && "$candidate" -c 'import sys; sys.exit(sys.version_info < (3, 10))' >/dev/null 2>&1; then
            echo "$candidate"
            return 0
        fi
    done
    echo "error: no Python 3.10 or newer on PATH" >&2
    return 1
}

# The Unity Hub install path for an editor version.
default_unity_editor() {
    if is_windows; then
        echo "/c/Program Files/Unity/Hub/Editor/$1/Editor/Unity.exe"
    else
        echo "$HOME/Unity/Hub/Editor/$1/Editor/Unity"
    fi
}

# A path a Windows program can open (C:/...), or the path unchanged on Linux.
native_path() {
    if is_windows; then
        cygpath -m "$1"
    else
        echo "$1"
    fi
}

if is_windows; then
    # Python on Windows writes files and pipes as cp1252, which can't hold the reports' →, × or m³.
    export PYTHONUTF8=1
fi
