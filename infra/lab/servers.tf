resource "docker_network" "lab" {
  name = "moving-day"
}

# The new home: SQL Server, and Microsoft's own stand-in for Azure's storage.
resource "docker_image" "sql_server" {
  name = "mcr.microsoft.com/mssql/server:2025-CU9-ubuntu-24.04"
}

resource "docker_container" "sql_server" {
  name  = "sql-server"
  image = docker_image.sql_server.image_id
  env   = ["ACCEPT_EULA=Y", "MSSQL_PID=Developer", "MSSQL_MEMORY_LIMIT_MB=4096", "MSSQL_SA_PASSWORD=${var.password}"]

  networks_advanced {
    name = docker_network.lab.name
  }
  ports {
    internal = 1433
    external = 1433
    ip       = "127.0.0.1"
  }
}

resource "docker_image" "storage" {
  name = "mcr.microsoft.com/azure-storage/azurite:3.38.0"
}

resource "docker_container" "storage" {
  name    = "storage"
  image   = docker_image.storage.image_id
  command = ["azurite-blob", "--blobHost", "0.0.0.0", "--disableProductStyleUrl", "--skipApiVersionCheck", "--silent"]
  env     = ["AZURITE_ACCOUNTS=lab:${base64encode(var.password)}"]

  networks_advanced {
    name = docker_network.lab.name
  }
  ports {
    internal = 10000
    external = 10000
    ip       = "127.0.0.1"
  }
}
