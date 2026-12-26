#!/usr/bin/env bash
# tools.sh terraform trivy: downloads what GitHub's computers don't have, and only takes it if it is the very file that was checked.
set -euo pipefail

folder=$RUNNER_TEMP/tools
mkdir -p "$folder"

get() {
  local file=$folder/${1##*/}
  curl -sSfL --retry 3 --output "$file" "$1"
  echo "$2  $file" | sha256sum --check --quiet
  if [[ $file = *.zip ]]; then unzip -qo "$file" -d "$folder"; else tar -xzf "$file" -C "$folder"; fi
}

for tool in "$@"; do
  case $tool in
    terraform)
      get https://releases.hashicorp.com/terraform/1.17.3/terraform_1.17.3_linux_amd64.zip \
        c020da3e2b9e6ab1484119034bfe4233aa2b1669fc10e2455edded020ccd0510
      ;;
    trivy)
      get https://github.com/aquasecurity/trivy/releases/download/v0.77.0/trivy_0.77.0_Linux-64bit.tar.gz \
        c9504e6ff8184b91e8e7266c84ad8538f76347f1e5488e07cb083855883cd9a6
      ;;
    actionlint)
      get https://github.com/rhysd/actionlint/releases/download/v1.7.12/actionlint_1.7.12_linux_amd64.tar.gz \
        8aca8db96f1b94770f1b0d72b6dddcb1ebb8123cb3712530b08cc387b349a3d8
      ;;
    *) echo "Nobody knows where to get $tool"; exit 1 ;;
  esac
done
echo "$folder" >> "$GITHUB_PATH"
