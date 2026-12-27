# Shared by the steps of the lab. Each step is a script of its own, so that GitHub shows how long it took.
# shellcheck shell=bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

results=artifacts/results
# shellcheck disable=SC2034 # the steps use it
old=artifacts/old
movers=(mover-1 mover-2 mover-3)
mkdir -p "$results"

: "${LAB_PASSWORD:?Make up a password for the servers of the lab}"
export MOVINGDAY_SQL MOVINGDAY_FILES
MOVINGDAY_SQL="Server=127.0.0.1;Database=records;User Id=sa;Password=$LAB_PASSWORD;TrustServerCertificate=true"
MOVINGDAY_FILES="DefaultEndpointsProtocol=http;AccountName=lab;AccountKey=$(printf %s "$LAB_PASSWORD" | base64 --wrap 0);BlobEndpoint=http://127.0.0.1:10000/lab"

movingday() { artifacts/bin/movingday/movingday "$@"; }
lab() { artifacts/bin/lab/lab "$@"; }

# What the lab does to the movers goes into the same log as what they do themselves.
tell() {
  echo "$1"
  jq -nc --arg event "$1" --arg who "${2:-}" '{Message: $event, Who: $who}' | curl -sSf -H 'Content-Type: application/json' -d @- http://127.0.0.1:9880/lab
}

sql() { docker exec sql-server /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$LAB_PASSWORD" -d records -h -1 -W -Q "SET NOCOUNT ON; $1"; }

waiting() { sql "SELECT COUNT(*) FROM PackingList WHERE State = 'Waiting'"; }

now() { date +%s%3N; }

# Waits until a server answers: ready <container> <command that asks it>. Without an end, nobody would ever hear which one it was.
ready() {
  local server=$1 end=$((SECONDS + 150))
  shift
  until "$@" > /dev/null 2>&1; do
    ((SECONDS < end)) || { echo "$server hasn't answered in 150 seconds. Its last words:"; docker logs --tail 25 "$server"; docker ps -a; return 1; }
    sleep 1
  done
}

# Waits until the movers have finished by themselves, and fails if one of them hasn't ended well.
finish() {
  local mover code
  for mover in "${movers[@]}"; do
    code=$(timeout 300 docker wait "$mover")
    [ "$code" = 0 ] || { echo "$mover ended with $code"; docker logs --tail 20 "$mover"; return 1; }
  done
}
