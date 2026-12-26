terraform {
  required_version = "~> 1.14"

  required_providers {
    docker = {
      source  = "kreuzwerker/docker"
      version = "~> 4.7"
    }
    grafana = {
      source  = "grafana/grafana"
      version = "~> 5.3"
    }
  }
}

provider "docker" {}

provider "grafana" {
  url  = "http://localhost:3000"
  auth = "admin:${var.password}"
}
