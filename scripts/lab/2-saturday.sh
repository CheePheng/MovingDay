#!/usr/bin/env bash
# Saturday: the whole office moves, with three movers. As long as records wait, one mover after the other is killed and started again.
. "$(dirname "$0")/common.sh"

lab upload "$old/saturday" export
began=$(now)
docker start "${movers[@]}" > /dev/null
tell "Saturday begins: three movers start"
until [ "$(waiting)" -gt 0 ]; do sleep 0.2; done

kills=0
while [ "$(waiting)" -gt 0 ]; do
  # Long enough for a mover to get going, and short enough to hit it in the middle of its work.
  sleep "$((RANDOM % 2 + 1)).$((RANDOM % 10))"
  victim=${movers[RANDOM % ${#movers[@]}]}
  docker kill --signal KILL "$victim" > /dev/null 2>&1 || continue
  kills=$((kills + 1))
  tell "$victim is killed" "$victim"
  docker start "$victim" > /dev/null
done
ended=$(now)
finish
tell "Saturday is over: $kills times a mover was killed"

# Some records wait for an answer from the office, so the old server can't be switched off yet: the check has to end with 1.
code=0
movingday check "$old/saturday" "$results/saturday-check.json" > "$results/saturday-check.log" || code=$?
[ "$code" = 1 ] || { echo "The check ended with $code"; tail -5 "$results/saturday-check.log"; exit 1; }
jq -e '.different == 0 and .missing == 0 and .extra == 0 and .notCompared == 0 and .held > 0' "$results/saturday-check.json"
jq -n --argjson kills "$kills" --argjson ms $((ended - began)) '{kills: $kills, seconds: ($ms / 1000)}' | tee "$results/saturday.json"
