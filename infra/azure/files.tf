# trivy:ignore:AZU-0057 It looks for the old kind of log. The new kind is below.
# trivy:ignore:AZU-0060 Microsoft keeps the key. An own key protects only if somebody looks after it for twenty years.
resource "azurerm_storage_account" "main" {
  name                            = replace(var.name, "-", "")
  resource_group_name             = azurerm_resource_group.main.name
  location                        = azurerm_resource_group.main.location
  account_tier                    = "Standard"
  account_replication_type        = "GRS"
  min_tls_version                 = "TLS1_2"
  public_network_access           = "Disabled"
  shared_access_key_enabled       = false
  allow_nested_items_to_be_public = false

  # Encrypted twice, with two different methods.
  infrastructure_encryption_enabled = true

  network_rules {
    default_action = "Deny"
    bypass         = ["AzureServices"]
  }

  blob_properties {
    versioning_enabled = true

    delete_retention_policy {
      days = 30
    }

    container_delete_retention_policy {
      days = 30
    }
  }

  lifecycle {
    prevent_destroy = true
  }
}

# As with the database: who has looked at what is written down.
resource "azurerm_monitor_diagnostic_setting" "files" {
  name                       = "audit"
  target_resource_id         = "${azurerm_storage_account.main.id}/blobServices/default"
  log_analytics_workspace_id = azurerm_log_analytics_workspace.main.id

  dynamic "enabled_log" {
    for_each = ["StorageRead", "StorageWrite", "StorageDelete"]

    content {
      category = enabled_log.value
    }
  }
}

# The export of the old server, and the files of the new home.
resource "azurerm_storage_container" "main" {
  for_each           = toset(["export", "files"])
  name               = each.key
  storage_account_id = azurerm_storage_account.main.id
}

resource "azurerm_role_assignment" "mover" {
  for_each             = { export = "Storage Blob Data Reader", files = "Storage Blob Data Contributor" }
  scope                = azurerm_storage_container.main[each.key].id
  role_definition_name = each.value
  principal_id         = azurerm_user_assigned_identity.mover.principal_id
  principal_type       = "ServicePrincipal"
}
