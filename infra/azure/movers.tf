resource "azurerm_container_app_environment" "main" {
  name                           = "cae-${var.name}"
  resource_group_name            = azurerm_resource_group.main.name
  location                       = azurerm_resource_group.main.location
  infrastructure_subnet_id       = azurerm_subnet.movers.id
  internal_load_balancer_enabled = true
  public_network_access          = "Disabled"
  logs_destination               = "log-analytics"
  log_analytics_workspace_id     = azurerm_log_analytics_workspace.main.id

  workload_profile {
    name                  = "Consumption"
    workload_profile_type = "Consumption"
  }
}

locals {
  # Somebody starts them one after the other: az containerapp job start
  jobs = {
    prepare = { args = ["prepare"], movers = 1 }
    move    = { args = ["move", "blob:export"], movers = var.movers }
    check   = { args = ["check", "blob:export", "/tmp/report.json"], movers = 1 }
  }
}

resource "azurerm_container_app_job" "movingday" {
  for_each                     = local.jobs
  name                         = "job-${var.name}-${each.key}"
  resource_group_name          = azurerm_resource_group.main.name
  location                     = azurerm_resource_group.main.location
  container_app_environment_id = azurerm_container_app_environment.main.id
  workload_profile_name        = "Consumption"

  # A mover that dies is started again, and finds out for itself what is left.
  replica_retry_limit        = 10
  replica_timeout_in_seconds = 6 * 60 * 60

  manual_trigger_config {
    parallelism              = each.value.movers
    replica_completion_count = each.value.movers
  }

  identity {
    type         = "UserAssigned"
    identity_ids = [azurerm_user_assigned_identity.mover.id]
  }

  template {
    container {
      name   = "movingday"
      image  = var.image
      args   = each.value.args
      cpu    = 1
      memory = "2Gi"

      env {
        name  = "MOVINGDAY_SQL"
        value = "Server=tcp:${azurerm_mssql_server.main.fully_qualified_domain_name},1433;Database=${azurerm_mssql_database.records.name};Authentication=Active Directory Managed Identity;User Id=${azurerm_user_assigned_identity.mover.client_id};Encrypt=True"
      }
      env {
        name  = "MOVINGDAY_FILES"
        value = trimsuffix(azurerm_storage_account.main.primary_blob_endpoint, "/")
      }
      env {
        name  = "AZURE_CLIENT_ID"
        value = azurerm_user_assigned_identity.mover.client_id
      }
    }
  }
}
