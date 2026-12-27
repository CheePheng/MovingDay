# CLAUDE.md

Moving Day moves the records of an invented harbour office out of Lotus Notes into SQL Server and Azure Blob Storage, and proves
that every record and every file arrived. The mover and the checker are one C# library. It runs in the visitor's browser (Blazor
WebAssembly), and on GitHub against a real SQL Server and Azure's storage emulator. It is an independent, open-source showcase
project. Status, decisions and what is next: `TASKS.md`. Keep it up to date as you work.

## Hard rules

- **Test first.** Every behaviour is two commits: `Test: …`, which fails, then `Code: …`, which passes. Run the test and see it fail
  before you commit it. GitHub replays the whole history, so never squash, amend or reorder commits. Work that has no test of its own
  (texts, styles, settings) starts with neither word. A repair of something that visitors have already seen starts with `Fix: …`, with a
  test before it if it has one: the release before it then counts as a failed one.
- **Straight to main**, in small commits. Every push that passes goes online by itself.
- No real companies or people in code, copy or data. Port Otter Harbour Office, its records and its staff are invented, and the page
  says so. Lotus Notes, Azure and SQL Server are named only as the technology they are.
- Every number the page or the README publishes comes from a real run, with its date and where it ran. Never invent, round up or
  hand-edit a result, and don't claim what hasn't run yet. The Azure setup in `infra/azure` has never been applied to a real account:
  say so wherever it appears.
- The checker never uses the mover's code to read or convert a record. Otherwise both would make the same mistake.
- Plain words on the page: the readers are not engineers. Technical detail goes behind "For engineers".
- Keep personal context out of tracked files.
- Ordinary pushes need no asking (a push that passes goes online by itself). Ask the owner before a force push, a
  secret or a spend. Commits use the noreply address in this repo's git config.

## Layout

- `src/MovingDay.Core/`: reads the old export, converts, moves and checks. No database, no network, so the browser can run it.
- `src/MovingDay.Azure/`: the new home, in SQL Server (EF Core) and Blob Storage.
- `src/MovingDay.Runner/`: the program for the server (`movingday prepare|move|check`), with its metrics and logs.
- `src/MovingDay.Page/`: the demo.
- `src/MovingDay.History/`: reads this repo's own history (DORA's numbers, tests before code).
- `tests/MovingDay.Lab/`: makes the big office and breaks copies on purpose. Every other folder in `tests/` holds the tests of one project.
- `infra/`: Terraform. `lab/` is applied in every run on GitHub, `azure/` is only tested. `monitoring/`: alarms, logs and the dashboard.
- `scripts/`: what the workflow runs. `lab/` is the big move, `replay.sh` the history, `proof.sh` keeps results on the branch `proof`,
  `browser/` plays the page's story. `docs/`: what to do when the alarm rings.

## Environment (Windows dev machine)

- .NET SDK 10. No Docker, no SQL Server: what needs them runs on GitHub. Portable tools are in `.tools/`, never committed.
- Before finishing: `dotnet format --verify-no-changes`, `dotnet build`, `dotnet test`. LF line endings. After a change to the page, play its
  story: publish it, serve it, and `BROWSER=msedge node scripts/browser/visit.mjs <address>`.
