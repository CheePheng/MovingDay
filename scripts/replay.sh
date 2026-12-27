#!/usr/bin/env bash
# replay.sh <file> <commit> …: goes back to each commit, runs the tests as they were then, and adds "commit red" or "commit green".
set -euo pipefail
cd "$(dirname "$0")/.."

file=$1
shift
mkdir -p "$(dirname "$file")"

# Half of these commits are meant to fail. GitHub mustn't list what the compiler said back then as errors of this run.
echo "::remove-matcher owner=csc::"

past=$(mktemp -d)
git worktree add --quiet --detach "$past" "$1"

for commit in "$@"; do
  git -C "$past" checkout --quiet --detach "$commit"
  subject=$(git -C "$past" log -1 --format=%s)
  echo "::group::$subject"
  # Without its packages a commit can't show anything. That would be no "red", so it stops here. What is known about the
  # packages today (NuGetAudit) says nothing about that day.
  dotnet restore "$past" -p:NuGetAudit=false
  if (cd "$past" && dotnet build --no-restore && timeout 600 dotnet test --no-build); then result=green; else result=red; fi
  echo "::endgroup::"
  echo "$result  $subject"
  echo "$commit $result" >> "$file"
done
git worktree remove --force "$past"
