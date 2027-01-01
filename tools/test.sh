#!/usr/bin/env bash
# Builds, then runs the test suites side by side: tools/test.sh [suite ...]. "listen" writes sounds to artifacts/voices
set -uo pipefail
cd "$(dirname "$0")/.."
dotnet build -v q -nologo || exit 1
[[ -d .godot/imported || -f .godot/global_script_class_cache.cfg ]] || tools/godot.sh --headless --path . --import > /dev/null 2>&1
mkdir -p artifacts
suites=("$@"); [[ ${#suites[@]} -eq 0 ]] && suites=(sim damage flight wings seeds parts config voice path stalls net world road)
# Some measure how long something takes, so no more of them at once than the computer has room for.
room=$(( $(nproc) / 2 )); (( room > 0 )) || room=1
pids=()
for suite in "${suites[@]}"; do
  while (( $(jobs -rp | wc -l) >= room )); do wait -n; done
  tools/godot.sh --headless --audio-driver Dummy --fixed-fps 60 --path . res://test/Tests.tscn -- --suite="$suite" > "artifacts/test-$suite.log" 2>&1 &
  pids+=($!)
done
failed=0
for i in "${!pids[@]}"; do
  wait "${pids[$i]}"; code=$?
  (( code == 0 )) || { failed=1; echo "${suites[$i]} ended with $code"; }
  grep -vE '^(ok|Godot Engine|$)' "artifacts/test-${suites[$i]}.log"
done
exit $failed
