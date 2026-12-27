using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using MovingDay.Azure;
using MovingDay.Moving;
using MovingDay.Runner;

if (args is not (["prepare"] or ["move", _] or ["check", _, _]))
{
    Console.Error.WriteLine("""
        movingday prepare                    makes the database, its tables and the container for the files
        movingday move <export>              moves the records of the old office
        movingday check <export> <report>    compares every record and every file, and writes the result into a file

        The export of the old server lies in a folder, or in a container of the storage account: blob:<name>

        MOVINGDAY_SQL            the connection to the database
        MOVINGDAY_FILES          the storage account: its address, or a connection string
        MOVINGDAY_CONTAINER      the container for the files (files)
        MOVINGDAY_WORKERS        how many records move at the same time (4)
        MOVINGDAY_METRICS_PORT   where Prometheus can fetch the numbers during a move (9100)
        MOVINGDAY_STAY_SECONDS   how long to stay after the move, so that Prometheus gets the last numbers (0)
        """);
    return 2;
}

// When it is told to stop, it lets go at once. What wasn't finished will be done again, as after a power cut.
using var stop = new CancellationTokenSource();
using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, LetGo);
using var sigint = PosixSignalRegistration.Create(PosixSignal.SIGINT, LetGo);

using var logs = LoggerFactory.Create(logging => logging.AddJsonConsole(console => (console.UseUtcTimestamp, console.TimestampFormat) = (true, "yyyy-MM-dd'T'HH:mm:ss.fff'Z'")));
var log = logs.CreateLogger("movingday");
var home = new AzureHome(new AzureAddress(Setting("SQL"), Setting("FILES"), Setting("CONTAINER", "files")));
var metrics = new RunnerMetrics(home);
var commands = new Commands(home, metrics, log);
switch (args)
{
    case ["move", var export]:
        using (metrics.Serve(Number("METRICS_PORT", "9100")))
        {
            var code = await commands.RunAsync(it => it.MoveAsync(Read(export), Number("WORKERS", "4"), stop.Token));
            await Task.Delay(TimeSpan.FromSeconds(Number("STAY_SECONDS", "0")), stop.Token);
            return code;
        }

    case ["check", var export, var report]:
        return await commands.RunAsync(it => it.CheckAsync(Read(export), report, stop.Token));

    default:
        await new Patience().AskAsync(async () => { await home.PrepareAsync(stop.Token); return true; }, () => log.LogWarning("The servers don't answer yet."), stop.Token);
        log.LogInformation("Prepared: the tables and the container for the files are there"); // Azure needs a first line in the log before it takes an alarm
        return 0;
}

void LetGo(PosixSignalContext signal)
{
    signal.Cancel = true;
    stop.Cancel();
}

static OldOffice Read(string export) => export.StartsWith("blob:", StringComparison.Ordinal)
    ? OldContainer.Read(StorageAccount.Container(Setting("FILES"), export["blob:".Length..]))
    : OldFolder.Read(export);

static string Setting(string name, string? otherwise = null) =>
    Environment.GetEnvironmentVariable($"MOVINGDAY_{name}") ?? otherwise ?? throw new InvalidOperationException($"MOVINGDAY_{name} is not set.");

static int Number(string name, string otherwise) => int.Parse(Setting(name, otherwise), CultureInfo.InvariantCulture);
