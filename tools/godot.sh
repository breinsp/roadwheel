#!/usr/bin/env bash
# Runs the .NET build of Godot 4.7: $GODOT_BIN, or the newest one GodotEnv installed, or `godot`.
set -euo pipefail
if [[ -z "${GODOT_BIN:-}" ]]; then
  versions="${GODOTENV_VERSIONS:-$HOME/AppData/Roaming/godotenv/godot/versions}"
  [[ -d "$versions" ]] && GODOT_BIN="$(find "$versions" -name '*mono*_console.exe' | sort | tail -n1)"
fi
exec "${GODOT_BIN:-godot}" "$@"
