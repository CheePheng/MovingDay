# The setup for Azure

Everything that the move would need in Azure, as Terraform: a serverless SQL database, a storage account, three movers as jobs, a private
network around them, logs, an alarm and a budget.

**It has never been applied to a real account.** In every run on GitHub it is validated, tested against a stand-in for Azure
([`tests/`](tests/rules.tftest.hcl)) and scanned for weaknesses. The move itself has run against a SQL Server and Microsoft's storage emulator,
which [`infra/lab`](../lab) sets up. So the first `apply` will probably still find something.

```sh
terraform init
terraform test
```

## If somebody wants to use it

1. `terraform apply`, with a name of your own, the digest of the image, the group that looks after the database, and an e-mail address.
2. Tell the database who the movers are. A member of that group does it, from inside the network, in the database `records`:

   ```sql
   CREATE USER [id-<name>-mover] FROM EXTERNAL PROVIDER;
   ALTER ROLE db_owner ADD MEMBER [id-<name>-mover];
   ```

   They need this right because they make the tables. After the move, take it away again.
3. Put the export of the old server into the container `export`: `list.csv`, `*.dxl`, and later `answers.json`.
4. Start the job `prepare`. It makes the tables, and the first logs.
5. `terraform apply` again, now with `alarm = true`. Azure takes an alarm that looks into the logs every minute
   [only when there are logs](https://learn.microsoft.com/en-us/azure/azure-monitor/alerts/alerts-create-log-alert-rule). Until then, every
   `apply` warns that there is no alarm.
6. Start the job `move`, and after it `check`. When `check` ends well, nothing has been lost.
