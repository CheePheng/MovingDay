locals {
  monitoring = "${path.module}/../../monitoring"
}

resource "docker_image" "prometheus" {
  name = "prom/prometheus:v3.17.0"
}

resource "docker_container" "prometheus" {
  name  = "prometheus"
  image = docker_image.prometheus.image_id

  dynamic "upload" {
    for_each = ["prometheus.yml", "alarms.yml"]

    content {
      file    = "/etc/prometheus/${upload.value}"
      content = file("${local.monitoring}/${upload.value}")
    }
  }
  networks_advanced {
    name = docker_network.lab.name
  }
  ports {
    internal = 9090
    external = 9090
    ip       = "127.0.0.1"
  }
}

resource "docker_image" "alertmanager" {
  name = "prom/alertmanager:v0.35.1"
}

resource "docker_container" "alertmanager" {
  name  = "alertmanager"
  image = docker_image.alertmanager.image_id

  upload {
    file    = "/etc/alertmanager/alertmanager.yml"
    content = file("${local.monitoring}/alertmanager.yml")
  }
  networks_advanced {
    name = docker_network.lab.name
  }
}

resource "docker_image" "fluent_bit" {
  name = "fluent/fluent-bit:5.2.2"
}

resource "docker_container" "fluent_bit" {
  name    = "fluent-bit"
  image   = docker_image.fluent_bit.image_id
  command = ["-c", "/fluent-bit/etc/fluent-bit.yaml"]

  upload {
    file    = "/fluent-bit/etc/fluent-bit.yaml"
    content = file("${local.monitoring}/fluent-bit.yaml")
  }
  networks_advanced {
    name = docker_network.lab.name
  }

  # The door for Docker, and the one for the lab.
  dynamic "ports" {
    for_each = [24224, 9880]

    content {
      internal = ports.value
      external = ports.value
      ip       = "127.0.0.1"
    }
  }
}

resource "docker_image" "elasticsearch" {
  name = "docker.elastic.co/elasticsearch/elasticsearch:9.6.0"
}

resource "docker_container" "elasticsearch" {
  name  = "elasticsearch"
  image = docker_image.elasticsearch.image_id
  env   = ["discovery.type=single-node", "xpack.security.enabled=false", "ES_JAVA_OPTS=-Xms1g -Xmx1g"]

  networks_advanced {
    name = docker_network.lab.name
  }
  ports {
    internal = 9200
    external = 9200
    ip       = "127.0.0.1"
  }
}

resource "docker_image" "grafana" {
  name = "grafana/grafana:13.4.1"
}

resource "docker_container" "grafana" {
  name         = "grafana"
  image        = docker_image.grafana.image_id
  env          = ["GF_SECURITY_ADMIN_PASSWORD=${var.password}", "GF_AUTH_ANONYMOUS_ENABLED=true", "GF_USERS_DEFAULT_THEME=light"]
  wait         = true
  wait_timeout = 90

  healthcheck {
    test     = ["CMD-SHELL", "curl -sf http://localhost:3000/api/health"]
    interval = "2s"
    retries  = 40
  }
  networks_advanced {
    name = docker_network.lab.name
  }
  ports {
    internal = 3000
    external = 3000
    ip       = "127.0.0.1"
  }
}

resource "grafana_data_source" "prometheus" {
  uid        = "prometheus"
  name       = "Prometheus"
  type       = "prometheus"
  url        = "http://prometheus:9090"
  is_default = true

  json_data_encoded = jsonencode({ timeInterval = "5s" })
  depends_on        = [docker_container.grafana]
}

# After Prometheus, never at the same time: Grafana makes the first one it gets its default, and then the wrong one could win.
resource "grafana_data_source" "elasticsearch" {
  uid  = "elasticsearch"
  name = "Elasticsearch"
  type = "elasticsearch"
  url  = "http://elasticsearch:9200"

  json_data_encoded = jsonencode({ index = "moving-day", timeField = "@timestamp", logMessageField = "Message", logLevelField = "LogLevel" })
  depends_on        = [grafana_data_source.prometheus]
}

resource "grafana_dashboard" "moving_day" {
  config_json = file("${local.monitoring}/dashboard.json")
  depends_on  = [grafana_data_source.prometheus, grafana_data_source.elasticsearch]
}
