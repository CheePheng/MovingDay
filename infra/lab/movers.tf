# Built from this repo before the lab starts.
data "docker_image" "movingday" {
  name = "movingday:lab"
}

locals {
  # The name and the key of Azurite's only account are the same everywhere, and Microsoft publishes them.
  storage = "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;BlobEndpoint=http://storage:10000/devstoreaccount1"
}

# They are only made here. The lab starts them, kills them and starts them again.
resource "docker_container" "mover" {
  count    = var.movers
  name     = "mover-${count.index + 1}"
  image    = data.docker_image.movingday.id
  command  = ["move", "blob:export"]
  start    = false
  must_run = false

  env = [
    "MOVINGDAY_SQL=Server=sql-server;Database=records;User Id=sa;Password=${var.password};TrustServerCertificate=true;Connect Timeout=5",
    "MOVINGDAY_FILES=${local.storage}",
    "MOVINGDAY_STAY_SECONDS=6",
  ]

  networks_advanced {
    name = docker_network.lab.name
  }

  # What a mover writes goes to Fluent Bit, and from there to Elasticsearch.
  log_driver = "fluentd"
  log_opts = {
    "fluentd-address"              = "127.0.0.1:24224"
    "fluentd-async"                = "true"
    "fluentd-sub-second-precision" = "true"
    "tag"                          = "{{.Name}}"
  }

  depends_on = [docker_container.fluent_bit]
}
