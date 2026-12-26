#!/usr/bin/env bash
# Sunday: the office has answered the questions, and it has kept working in the meantime. While the rest moves, the database loses its
# power. Somebody has to hear about it, and nothing may get lost.
. "$(dirname "$0")/common.sh"

alarm() { # firing or resolved
  curl -sSf -H 'Content-Type: application/json' 'http://127.0.0.1:9200/moving-day/_search?filter_path=hits.total.value' \
    -d "{\"query\": {\"bool\": {\"filter\": [{\"term\": {\"from.keyword\": \"alarm\"}}, {\"term\": {\"status.keyword\": \"$1\"}}]}}}" | jq -e '.hits.total.value > 0' > /dev/null
}

lab upload "$old/sunday" export
if alarm firing; then echo "An alarm has rung on Saturday, although the move went on"; exit 1; fi

docker start "${movers[@]}" > /dev/null
tell "Sunday begins: three movers start"
until [ "$(waiting)" -gt 0 ]; do sleep 0.1; done
until [ "$(waiting)" -lt 4500 ]; do sleep 0.1; done

docker kill --signal KILL sql-server > /dev/null
tell "The database loses its power" sql-server
for _ in $(seq 240); do alarm firing && break; sleep 0.5; done
alarm firing || { echo "Nobody has heard an alarm in two minutes"; exit 1; }
sleep 10 # somebody reads it, and finds the switch
docker start sql-server > /dev/null
tell "The database has power again" sql-server

finish
tell "Sunday is over"
for _ in $(seq 60); do alarm resolved && break; sleep 0.5; done
movingday check "$old/sunday" "$results/sunday-check.json" | tee "$results/sunday-check.log"
