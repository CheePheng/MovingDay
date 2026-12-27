resource "azurerm_log_analytics_workspace" "main" {
  name                = "log-${var.name}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  sku                 = "PerGB2018"
  retention_in_days   = 90
}

resource "azurerm_monitor_action_group" "on_call" {
  name                = "ag-${var.name}"
  resource_group_name = azurerm_resource_group.main.name
  short_name          = "moving-day"

  email_receiver {
    name          = "on-call"
    email_address = var.on_call
  }
}

# The same question as in the lab: does the move go on? It is slower here, and it doesn't hear it when all movers are gone. That shows in
# the state of the job.
resource "azurerm_monitor_scheduled_query_rules_alert_v2" "move_stands_still" {
  count                = var.alarm ? 1 : 0
  name                 = "alert-${var.name}-move-stands-still"
  resource_group_name  = azurerm_resource_group.main.name
  location             = azurerm_resource_group.main.location
  scopes               = [azurerm_log_analytics_workspace.main.id]
  description          = "The movers get no answer, and no record has moved for five minutes. https://github.com/CheePheng/MovingDay/blob/main/docs/when-the-move-stands-still.md"
  enabled              = true
  severity             = 1
  evaluation_frequency = "PT1M"
  window_duration      = "PT5M"

  criteria {
    query                   = <<-KQL
      ContainerAppConsoleLogs_CL
      | where ContainerGroupName_s startswith "job-${var.name}-move"
      | extend line = parse_json(Log_s)
      | summarize Moved = countif(tostring(line.State.Step) == "moved"), NoAnswer = countif(tostring(line.LogLevel) == "Warning")
      | where Moved == 0 and NoAnswer > 0
    KQL
    time_aggregation_method = "Count"
    operator                = "GreaterThan"
    threshold               = 0
  }

  action {
    action_groups = [azurerm_monitor_action_group.on_call.id]
  }
}

# So that nobody forgets the second apply.
check "somebody_hears_when_the_move_stands_still" {
  assert {
    condition     = var.alarm
    error_message = "There is no alarm yet. When the job prepare has run, apply again with alarm = true, and only then start the job move."
  }
}

resource "azurerm_consumption_budget_resource_group" "main" {
  name              = "budget-${var.name}"
  resource_group_id = azurerm_resource_group.main.id
  amount            = var.budget
  time_grain        = "Monthly"

  time_period {
    start_date = var.first_month
  }

  dynamic "notification" {
    for_each = [50, 90]

    content {
      operator       = "GreaterThanOrEqualTo"
      threshold      = notification.value
      threshold_type = "Actual"
      contact_emails = [var.on_call]
    }
  }
}
