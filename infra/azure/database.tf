resource "azurerm_mssql_server" "main" {
  name                          = "sql-${var.name}"
  resource_group_name           = azurerm_resource_group.main.name
  location                      = azurerm_resource_group.main.location
  version                       = "12.0"
  minimum_tls_version           = "1.2"
  public_network_access_enabled = false

  azuread_administrator {
    login_username              = var.database_admins.name
    object_id                   = var.database_admins.object_id
    azuread_authentication_only = true
  }
}

resource "azurerm_mssql_database" "records" {
  name      = "records"
  server_id = azurerm_mssql_server.main.id

  # It grows while the movers work, and it sleeps when nobody needs it.
  sku_name                    = "GP_S_Gen5_4"
  min_capacity                = 0.5
  auto_pause_delay_in_minutes = 60
  max_size_gb                 = 32
  storage_account_type        = "Geo"

  short_term_retention_policy {
    retention_days = 35
  }

  lifecycle {
    prevent_destroy = true
  }
}

# Some records are private. Who has looked at what is written down, too.
resource "azurerm_mssql_server_extended_auditing_policy" "main" {
  server_id              = azurerm_mssql_server.main.id
  log_monitoring_enabled = true
}

resource "azurerm_monitor_diagnostic_setting" "audit" {
  name                       = "audit"
  target_resource_id         = "${azurerm_mssql_server.main.id}/databases/master"
  log_analytics_workspace_id = azurerm_log_analytics_workspace.main.id

  enabled_log {
    category = "SQLSecurityAuditEvents"
  }
}
