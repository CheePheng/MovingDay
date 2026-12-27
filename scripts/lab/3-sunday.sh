#!/usr/bin/env bash
# Sunday: the office has answered the questions, and it has kept working in the meantime. While the rest moves, the database loses its
# power. Somebody has to hear about it, and nothing may get lost.
. "$(dirname "$0")/common.sh"

alarm() { # firing or resolved
  curl -sSf -H 'Content-Type: application/json' 'http://127.0.0.1:9200/moving-day/_search?filter_path=hits.total.value' \
    -d "{\"query\": {\"bool\": {\"filter\": [{\"term\": {\"from.keyword\": \"alarm\"}}, {\"term\": {\"status.keyword\": \"$1\"}}]}}}" | jq -e '.hits.total.value > 0' > /dev/null
}

# For whoever has to find out why an alarm was wrong: when did it ring, and what does Prometheus know?
wrong() {
  echo "$1. These alarms have rung:"
  curl -sSf -H 'Content-Type: application/json' 'http://127.0.0.1:9200/moving-day/_search?size=20&sort=@timestamp' \
    -d '{"query": {"term": {"from.keyword": "alarm"}}}' | jq -r '.hits.hits[]._source | "  \(."@timestamp") \(.status): \(.alerts[0].annotations.summary)"'
  echo "This is what Prometheus knows:"
  for query in up 'movingday_packing_list{state="waiting"}' movingday:waiting ALERTS; do
    curl -s http://127.0.0.1:9090/api/v1/query --data-urlencode "query=$query" | jq -r --arg query "$query" '.data.result[] | "  \($query) \(.metric.instance // .metric.alertstate // "") = \(.value[1])"'
  done
  exit 1
}

lab upload "$old/sunday" export
if alarm firing; then wrong "An alarm has rung on Saturday, although the move went on"; fi

docker start "${movers[@]}" > /dev/null
tell "Sunday begins: three movers start"
until [ "$(waiting)" -gt 0 ]; do sleep 0.1; done
until [ "$(waiting)" -lt 4500 ]; do sleep 0.1; done

docker kill --signal KILL sql-server > /dev/null
tell "The database loses its power" sql-server
for _ in $(seq 240); do alarm firing && break; sleep 0.5; done
alarm firing || wrong "Nobody has heard an alarm in two minutes"
sleep 10 # somebody reads it, and finds the switch
docker start sql-server > /dev/null
tell "The database has power again" sql-server

finish
tell "Sunday is over"
for _ in $(seq 60); do alarm resolved && break; sleep 0.5; done
movingday check "$old/sunday" "$results/sunday-check.json" | tee "$results/sunday-check.log"
