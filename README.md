# Moving Day

**The office moves. Nothing gets lost.** Try it: **https://cheepheng.github.io/MovingDay/**

![A record in the old Lotus Notes window on the left, its copy in the new database on the right, and the checker between them has found a fee that is wrong.](docs/page.png)

Port Otter's harbour office has kept its records in Lotus Notes since 1998. This program moves them into SQL Server and Azure Blob Storage,
and checks that every record has arrived, and every file that can still be opened. On the page you can watch it, pull the plug in the
middle, damage a copy, and see whether the checker notices.

The harbour is made up. The program is real: the same C# library runs in your browser and on GitHub. After a push, 41,000 records move there
into a real SQL Server while movers are killed and the database loses its power. The numbers of the newest run that passed are
[on the page](https://cheepheng.github.io/MovingDay/#/results), and their history is on the branch
[`proof`](https://github.com/CheePheng/MovingDay/tree/proof).

## How it keeps its promise

- **The packing list comes from the old server itself, not from the export.** An export can leave a record out without a word. A comparison
  that starts with the export would never notice. What is in the export but not on the list has to arrive, too.
- **A record moves in one piece.** Its files go first, stored under the hash of their content. Then one transaction saves the record,
  everything that belongs to it, and the tick on the packing list. So a mover can be killed at any moment, and any number of them can run at
  the same time. [`Mover.cs`](src/MovingDay.Core/Moving/Mover.cs), [`AzureHome.cs`](src/MovingDay.Azure/AzureHome.cs)
- **What can't be read is a question, never a guess.** "31.02.2001" waits for a person, and the answer is kept beside the old words. A field
  that the program doesn't know goes into a table of its own, and anything else that it doesn't know is a question, too.
  [`Converter.cs`](src/MovingDay.Core/Moving/Converter.cs)
- **The checker reads the old records with its own code.** Otherwise it could make the same mistake as the movers. Only the list and the
  office's answers are read by the same code.
  [`Checking/`](src/MovingDay.Core/Checking)
- **And the checker is checked.** The lab hides 22 kinds of accidents among all the records, and a test changes every single value of 600
  records, one at a time. [`Accidents.cs`](src/MovingDay.Core/Checking/Accidents.cs)

## What happens after a push

If several pushes wait, GitHub takes the newest one. [The workflow](.github/workflows/ci.yml) puts nothing online unless all of this has
passed:

| Job | What it does |
| --- | --- |
| Tests | runs all tests, those for the database on a real SQL Server and on Azurite, Microsoft's stand-in for Azure's storage |
| Setup | checks the Terraform files, the alarms, the scripts and this workflow, and looks for secrets and unsafe settings (Trivy) |
| Weaknesses | reads the code with CodeQL. What it finds doesn't stop a release: GitHub tells the owner |
| Lab | sets up the servers with Terraform, moves 40,000 records and then the changes, kills movers and the database, waits for the alarm, hides accidents |
| Replay | goes back to every new `Test:` and `Code:` commit and runs the tests of that day: red before the code, green after it. A rule without this proof doesn't stop a release: the page names it |
| Online | plays the whole story in a browser, puts the page online, plays it again there, and writes the result down |

## Run it yourself

The page and all tests that need no server, with the [.NET 10 SDK](https://dotnet.microsoft.com/download):

```sh
dotnet test
dotnet run --project src/MovingDay.Page    # http://localhost:5000
```

The big move needs Linux, Docker, [Terraform](https://developer.hashicorp.com/terraform/install), Node.js and `jq`:

```sh
export LAB_PASSWORD="Aa1$(openssl rand -hex 16)"
scripts/lab/1-start.sh 40000     # the servers, and the old office
scripts/lab/2-saturday.sh        # movers are killed
scripts/lab/3-sunday.sh          # the database loses its power
scripts/lab/4-accidents.sh       # who checks the checker?
```

Grafana is then at http://localhost:3000.

## Look around

| Folder | |
| --- | --- |
| `src/MovingDay.Core` | reads the old export, converts, moves and checks. No database and no network, so a browser can run it |
| `src/MovingDay.Azure` | the new home, in SQL Server (EF Core) and Blob Storage |
| `src/MovingDay.Runner` | the program for a server: `movingday prepare`, `move`, `check` |
| `src/MovingDay.Page` | the page (Blazor WebAssembly) |
| `src/MovingDay.History` | reads this repo's own history: tests before code, and [DORA's five numbers](https://dora.dev/guides/dora-metrics/) |
| `infra/lab`, `scripts/lab` | the servers of the lab, and what is done to them |
| `infra/azure` | the setup for Azure, which has never been applied to a real account |
| `monitoring`, `docs` | the alarm with its tests, the dashboard, the logs, and [what to do when the alarm rings](docs/when-the-move-stands-still.md) |

## What isn't real

- The records are made up, in the format that HCL describes for exports from Notes (DXL). They have never been on a real Notes server.
- The setup in `infra/azure` is validated and tested in every run, but it has never been applied to a real account. That would cost money.
- The page keeps its new database in the memory of your browser.

[MIT licence](LICENSE)
