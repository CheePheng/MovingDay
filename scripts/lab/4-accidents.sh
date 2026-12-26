#!/usr/bin/env bash
# Who checks the checker? Accidents of every kind are hidden among all the records. It has to find each one, and nothing else.
. "$(dirname "$0")/common.sh"

lab break "$old/sunday" "${1:-10}" "$results/accidents.json"

# What it has found is on the packing list again, so the movers repair it.
docker start "${movers[@]}" > /dev/null
finish
movingday check "$old/sunday" "$results/repaired-check.json"
