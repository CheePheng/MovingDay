#!/usr/bin/env bash
# What the runs on GitHub have found out so far is kept on the branch "proof". Its two text files only ever get longer.
#   proof.sh read               puts both files into artifacts/, if there are any yet
#   proof.sh add works|broken   adds this run: what it has replayed, that it went online, and its results
set -euo pipefail
cd "$(dirname "$0")/.."

mkdir -p artifacts
proof=$(mktemp -d)
code=0
git ls-remote --exit-code --heads origin proof > /dev/null || code=$?
case $code in
  0)
    git fetch --quiet --depth 1 origin proof
    git worktree add --quiet --detach "$proof" FETCH_HEAD
    ;;
  2) # The branch doesn't exist yet. Any other error stops the script, so that nothing gets lost.
    git worktree add --quiet --detach "$proof" HEAD
    git -C "$proof" checkout --quiet --orphan first-proof
    git -C "$proof" rm -r --quiet --force .
    echo "GitHub writes these files itself, at the end of each run on main. See \`scripts/proof.sh\` there." > "$proof/README.md"
    touch "$proof/replay.txt" "$proof/deployments.txt"
    ;;
  *) exit $code ;;
esac

case $1 in
  read)
    cp "$proof/replay.txt" "$proof/deployments.txt" artifacts/
    ;;
  add)
    find artifacts/replays -name replay.txt -exec cat {} + >> "$proof/replay.txt"
    echo "$(date -u +%FT%TZ) $GITHUB_SHA $2" >> "$proof/deployments.txt"
    cp artifacts/site/results.json artifacts/site/dashboard.png "$proof/"
    git config user.name "github-actions[bot]"
    git config user.email "41898282+github-actions[bot]@users.noreply.github.com"
    git -C "$proof" add .
    git -C "$proof" commit --quiet -m "$2: $(git log -1 --format=%s)"
    git -C "$proof" push --quiet origin HEAD:refs/heads/proof
    ;;
esac
git worktree remove --force "$proof"
