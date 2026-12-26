#!/usr/bin/env bash
# Starts the servers for the tests: the same SQL Server and storage as in the lab, but empty. Prints the settings that the tests
# read, so on GitHub: scripts/servers.sh >> "$GITHUB_ENV"
set -euo pipefail
cd "$(dirname "$0")/.."

password=Aa1$(openssl rand -hex 16)
key=$(printf %s "$password" | base64 --wrap 0)
echo "::add-mask::$password" >&2
echo "::add-mask::$key" >&2

image() { grep -oE "mcr.microsoft.com/$1[^\"]+" infra/lab/servers.tf; }

docker run --detach --name test-sql --publish 127.0.0.1:1433:1433 --env ACCEPT_EULA=Y --env MSSQL_PID=Developer \
  --env MSSQL_SA_PASSWORD="$password" "$(image mssql/server)" >&2
docker run --detach --name test-files --publish 127.0.0.1:10000:10000 --env AZURITE_ACCOUNTS="tests:$key" "$(image azure-storage)" \
  azurite-blob --blobHost 0.0.0.0 --disableProductStyleUrl --inMemoryPersistence --skipApiVersionCheck --silent >&2

ready() {
  docker exec test-sql /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$password" -Q "SELECT 1" > /dev/null 2>&1 &&
    curl -s -o /dev/null http://127.0.0.1:10000/
}
for _ in $(seq 90); do ready && break; sleep 1; done
ready || { docker logs --tail 30 test-sql >&2; exit 1; }

echo "MOVINGDAY_SQL=Server=127.0.0.1;User Id=sa;Password=$password;TrustServerCertificate=true"
echo "MOVINGDAY_FILES=DefaultEndpointsProtocol=http;AccountName=tests;AccountKey=$key;BlobEndpoint=http://127.0.0.1:10000/tests"
