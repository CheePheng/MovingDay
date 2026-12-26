resource "azurerm_resource_group" "main" {
  name     = "rg-${var.name}"
  location = var.location
}

# The movers sign in as this identity. There is no password that somebody could find.
resource "azurerm_user_assigned_identity" "mover" {
  name                = "id-${var.name}-mover"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
}
