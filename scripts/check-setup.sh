#!/usr/bin/env bash
# Checks everything that isn't C#: the Terraform files, the alarms, the scripts, the workflow, and whether anything here is unsafe.
set -euo pipefail
cd "$(dirname "$0")/.."

echo "::group::Scripts and workflow"
shellcheck --external-sources --source-path=SCRIPTDIR scripts/*.sh scripts/lab/*.sh
actionlint
echo "::endgroup::"

for folder in infra/azure infra/lab; do
  echo "::group::$folder"
  terraform -chdir="$folder" fmt -check -diff
  terraform -chdir="$folder" init -backend=false -input=false > /dev/null
  terraform -chdir="$folder" validate
  terraform -chdir="$folder" test
  echo "::endgroup::"
done

# The same versions as in the lab.
monitoring() { # image, program, arguments
  docker run --rm --volume "$PWD/monitoring:/monitoring:ro" --workdir /monitoring --entrypoint "$2" \
    "$(grep -oE "$1:[^\"]+" infra/lab/watchers.tf)" "${@:3}"
}
echo "::group::Alarms"
monitoring prom/prometheus promtool check config prometheus.yml
monitoring prom/prometheus promtool test rules alarms.test.yml
monitoring prom/alertmanager amtool check-config alertmanager.yml
echo "::endgroup::"

echo "::group::Secrets and unsafe settings"
trivy fs --scanners secret,misconfig --exit-code 1 .
echo "::endgroup::"
