#!/usr/bin/env bash
# Builds the program, puts it into an image, sets the servers up with Terraform, and makes the old office.
. "$(dirname "$0")/common.sh"

dotnet publish src/MovingDay.Runner -c Release -o artifacts/bin/movingday
dotnet publish tests/MovingDay.Lab -c Release -o artifacts/bin/lab
dotnet publish src/MovingDay.Runner -c Release --os linux -t:PublishContainer -p:ContainerImageTag=lab

export TF_VAR_password=$LAB_PASSWORD
terraform -chdir=infra/lab init -input=false
terraform -chdir=infra/lab apply -input=false -auto-approve

# If the description is complete, there is nothing left to do the second time.
terraform -chdir=infra/lab plan -input=false -detailed-exitcode

ready elasticsearch curl -sf 'http://127.0.0.1:9200/_cluster/health?wait_for_status=yellow&timeout=5s'
ready sql-server docker exec sql-server /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$LAB_PASSWORD" -Q "SELECT 1"
movingday prepare
lab make "$old" "${1:-40000}" 7
