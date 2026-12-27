#!/usr/bin/env bash
# Runs one step of the workflow, as GitHub's own bash does it. If the step fails or hangs, its last lines are shown on the page of the
# run, where everybody can read them: GitHub shows the whole log only to people who have signed in.
log=$(mktemp)
timeout --kill-after=20 12m bash -eo pipefail "$1" 2>&1 | tee "$log"
code=${PIPESTATUS[0]}

if [ "$code" != 0 ]; then
  lines=$(sed 's/\x1b\[[0-9;]*[A-Za-z]//g' "$log" | tr -d '\r' | grep -v '^::' | tail -n 45 | tail -c 3800)
  lines=${lines//%/%25}
  case $code in 124 | 137) what='took longer than 12 minutes' ;; *) what=failed ;; esac
  printf '\n%s\n' "::error title=The last lines of the step that $what::${lines//$'\n'/%0A}"
fi
exit "$code"
