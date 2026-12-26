resource "azurerm_virtual_network" "main" {
  name                = "vnet-${var.name}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  address_space       = ["10.20.0.0/24"]
}

resource "azurerm_subnet" "movers" {
  name                 = "movers"
  resource_group_name  = azurerm_resource_group.main.name
  virtual_network_name = azurerm_virtual_network.main.name
  address_prefixes     = ["10.20.0.0/26"]

  delegation {
    name = "container-apps"

    service_delegation {
      name    = "Microsoft.App/environments"
      actions = ["Microsoft.Network/virtualNetworks/subnets/join/action"]
    }
  }
}

resource "azurerm_subnet" "servers" {
  name                 = "servers"
  resource_group_name  = azurerm_resource_group.main.name
  virtual_network_name = azurerm_virtual_network.main.name
  address_prefixes     = ["10.20.0.64/27"]
}

# The database and the files have an address inside the network, and no other one.
locals {
  servers = {
    database = { id = azurerm_mssql_server.main.id, part = "sqlServer", zone = "privatelink.database.windows.net" }
    files    = { id = azurerm_storage_account.main.id, part = "blob", zone = "privatelink.blob.core.windows.net" }
  }
}

resource "azurerm_private_dns_zone" "server" {
  for_each            = local.servers
  name                = each.value.zone
  resource_group_name = azurerm_resource_group.main.name
}

resource "azurerm_private_dns_zone_virtual_network_link" "server" {
  for_each            = local.servers
  name                = each.key
  private_dns_zone_id = azurerm_private_dns_zone.server[each.key].id
  virtual_network_id  = azurerm_virtual_network.main.id
}

resource "azurerm_private_endpoint" "server" {
  for_each            = local.servers
  name                = "pe-${var.name}-${each.key}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  subnet_id           = azurerm_subnet.servers.id

  private_service_connection {
    name                           = each.key
    private_connection_resource_id = each.value.id
    subresource_names              = [each.value.part]
    is_manual_connection           = false
  }

  private_dns_zone_group {
    name                 = each.key
    private_dns_zone_ids = [azurerm_private_dns_zone.server[each.key].id]
  }
}
