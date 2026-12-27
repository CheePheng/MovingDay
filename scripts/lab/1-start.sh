#!/usr/bin/env bash
# Builds the program, puts it into an image, sets the servers up with Terraform, and makes the old office.
. "$(dirname "$0")/common.sh"

dotnet publish src/MovingDay.Runner -c Release -o artifacts/bin/movingday
dotnet publish tests/MovingDay.Lab -c Release -o artifacts/bin/lab
dotnet publish src/MovingDay.Runner -c Release --os linux -t:PublishContainer -p:ContainerImageTag=lab

export TF_VAR_password=$LAB_PASSWORD
terraform -chdir=infra/lab init -input=false
terraform -chdir=infra/lab apply -input=false -auto-approve

# If the description is complete, there is nothing left to do the second time. Right after the start something may still be settling, so
# there is a second look. Whoever reads the page of the run sees what the first one has found.
for look in first second; do
  if terraform -chdir=infra/lab plan -input=false -no-color -detailed-exitcode > "$results/plan.txt"; then break; fi
  found=$(grep -E '^ +# |^Plan:' "$results/plan.txt" | tr -s ' \n' ' ') || true
  echo "::warning title=At the $look look Terraform would change something::${found:-It has failed.}"
  [ "$look" = first ] || { cat "$results/plan.txt"; exit 1; }
  sleep 10
done

until curl -sf 'http://127.0.0.1:9200/_cluster/health?wait_for_status=yellow&timeout=5s' > /dev/null; do sleep 1; done
movingday prepare
lab make "$old" "${1:-40000}" 7
