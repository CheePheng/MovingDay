# terraform test
#
# These tests run against a stand-in for Azure, so they cost nothing and need no account. They show that the setup keeps its rules. They
# don't show that Azure accepts it: this setup has never been applied to a real account.

mock_provider "azurerm" {
  source = "./tests/mocks"
}

variables {
  name            = "port-otter"
  image           = "ghcr.io/cheepheng/movingday@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
  database_admins = { name = "Harbour office IT", object_id = "11111111-2222-3333-4444-555555555555" }
  on_call         = "on-call@example.com"
  alarm           = true
}

run "nothing_can_be_reached_from_the_internet" {
  command = plan

  assert {
    condition     = azurerm_mssql_server.main.public_network_access_enabled == false
    error_message = "The database has a door to the internet."
  }
  assert {
    condition     = azurerm_storage_account.main.public_network_access == "Disabled" && azurerm_storage_account.main.allow_nested_items_to_be_public == false
    error_message = "The files have a door to the internet."
  }
  assert {
    condition     = azurerm_container_app_environment.main.public_network_access == "Disabled"
    error_message = "The movers have a door to the internet."
  }
  assert {
    condition     = toset(keys(azurerm_private_endpoint.server)) == toset(["database", "files"])
    error_message = "Without a private way to the database and to the files, the movers can't reach them either."
  }
}

run "nobody_signs_in_with_a_password" {
  command = apply

  assert {
    condition     = azurerm_mssql_server.main.azuread_administrator[0].azuread_authentication_only
    error_message = "The database accepts a password."
  }
  assert {
    condition     = azurerm_storage_account.main.shared_access_key_enabled == false
    error_message = "The storage account accepts its key, and a key can get lost."
  }
  assert {
    condition     = alltrue([for job in azurerm_container_app_job.movingday : length(job.secret) == 0])
    error_message = "A job has a secret, although nothing here needs one."
  }
  assert {
    condition     = alltrue([for job in azurerm_container_app_job.movingday : !can(regex("(?i)(password|pwd|accountkey)=", join(" ", [for it in job.template[0].container[0].env : it.value])))])
    error_message = "There is a password in the settings of a job."
  }
}

run "the_movers_may_do_what_they_need_and_nothing_else" {
  command = apply

  assert {
    condition     = { for name, role in azurerm_role_assignment.mover : name => role.role_definition_name } == { files = "Storage Blob Data Contributor", export = "Storage Blob Data Reader" }
    error_message = "The movers write files and read the export. They need no other right."
  }
  assert {
    condition     = alltrue([for name, role in azurerm_role_assignment.mover : role.scope == azurerm_storage_container.main[name].id && role.scope != azurerm_storage_account.main.id])
    error_message = "A right must be for one container, not for the whole account."
  }
}

run "what_is_deleted_by_mistake_comes_back" {
  command = plan

  assert {
    condition     = azurerm_storage_account.main.blob_properties[0].versioning_enabled && azurerm_storage_account.main.blob_properties[0].delete_retention_policy[0].days >= 30
    error_message = "Files that were deleted or overwritten must be kept for 30 days."
  }
  assert {
    condition     = azurerm_mssql_database.records.short_term_retention_policy[0].retention_days >= 30
    error_message = "The database must be able to go back 30 days."
  }
  assert {
    condition     = azurerm_storage_account.main.account_replication_type != "LRS" && azurerm_mssql_database.records.storage_account_type != "Local"
    error_message = "One building isn't enough for the only copy."
  }
}

run "somebody_hears_about_costs_and_trouble" {
  command = plan

  assert {
    condition     = anytrue([for it in azurerm_consumption_budget_resource_group.main.notification : it.threshold <= 50 && contains(it.contact_emails, var.on_call)])
    error_message = "Somebody has to hear about the costs when half of the money is gone, not when all of it is."
  }
  assert {
    condition     = azurerm_monitor_scheduled_query_rules_alert_v2.move_stands_still[0].enabled && length(azurerm_monitor_action_group.on_call.email_receiver) == 1
    error_message = "Nobody hears when the move stands still."
  }
}

run "the_first_apply_leaves_out_the_alarm_and_says_so" {
  command = plan

  variables {
    alarm = false
  }

  assert {
    condition     = length(azurerm_monitor_scheduled_query_rules_alert_v2.move_stands_still) == 0
    error_message = "Azure doesn't take this alarm before there are logs, so the first apply would fail."
  }

  expect_failures = [check.somebody_hears_when_the_move_stands_still]
}

run "several_movers_work_at_the_same_time" {
  command = plan

  variables {
    movers = 5
  }

  assert {
    condition     = azurerm_container_app_job.movingday["move"].manual_trigger_config[0].parallelism == 5 && azurerm_container_app_job.movingday["check"].manual_trigger_config[0].parallelism == 1
    error_message = "Many can move, but only one checks."
  }
  assert {
    condition     = azurerm_container_app_job.movingday["move"].replica_retry_limit > 0
    error_message = "A mover that dies must be started again."
  }
}

run "an_image_is_named_by_its_content" {
  command = plan

  variables {
    image = "ghcr.io/cheepheng/movingday:latest"
  }

  expect_failures = [var.image]
}
