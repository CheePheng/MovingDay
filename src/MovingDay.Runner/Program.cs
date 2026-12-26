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
        movingday move <folder>              moves the records of the old office in this folder
        movingday check <folder> <report>    compares every record and every file, and writes the result into a file

        MOVINGDAY_SQL            the connection to the database
        MOVINGDAY_FILES          the connection to the storage account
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
var metrics = new RunnerMetrics();
var home = new AzureHome(new AzureAddress(Setting("SQL"), Setting("FILES"), Setting("CONTAINER", "files")));
var commands = new Commands(home, metrics, log);
switch (args)
{
    case ["move", var folder]:
        using (metrics.Serve(Number("METRICS_PORT", "9100")))
        {
            var code = await commands.MoveAsync(OldFolder.Read(folder), OldFolder.ReadAnswers(folder), Number("WORKERS", "4"), stop.Token);
            await Task.Delay(TimeSpan.FromSeconds(Number("STAY_SECONDS", "0")), stop.Token);
            return code;
        }

    case ["check", var folder, var report]:
        return await commands.CheckAsync(OldFolder.Read(folder), report, stop.Token);

    default:
        await new Patience().AskAsync(async () => { await home.PrepareAsync(stop.Token); return true; }, () => log.LogWarning("The servers don't answer yet."), stop.Token);
        return 0;
}

void LetGo(PosixSignalContext signal)
{
    signal.Cancel = true;
    stop.Cancel();
}

static string Setting(string name, string? otherwise = null) =>
    Environment.GetEnvironmentVariable($"MOVINGDAY_{name}") ?? otherwise ?? throw new InvalidOperationException($"MOVINGDAY_{name} is not set.");

static int Number(string name, string otherwise) => int.Parse(Setting(name, otherwise), CultureInfo.InvariantCulture);
