using System.Globalization;
using System.Text.Json;
using MovingDay.Azure;
using MovingDay.Lab;
using MovingDay.Moving;
using MovingDay.Office;

// The lab makes the old office, and later it breaks some of the copies on purpose. The program that moves the records can do neither.
switch (args)
{
    case ["make", var folder, var records, var seed]:
        // On Saturday the whole office moves. By Sunday people have answered the questions, and the office has kept working in the meantime.
        var saturday = InventedOffice.Big(Number(records), Number(seed));
        var sunday = saturday.Later(changed: Number(records) / 10, added: Number(records) / 40);
        OldFolder.Write(Path.Combine(folder, "saturday"), saturday.Export());
        OldFolder.Write(Path.Combine(folder, "sunday"), sunday.Export());
        OldFolder.WriteAnswers(Path.Combine(folder, "sunday"), sunday.Answers);
        Console.WriteLine($"Saturday: {saturday.Records.Count} records. Sunday: {sunday.Records.Count} records, {sunday.Answers.Count} answers.");
        return 0;

    case ["upload", var folder, var container]:
        await OldContainer.UploadAsync(folder, StorageAccount.Container(Setting("FILES"), container), CancellationToken.None);
        return 0;

    case ["break", var folder, var each, var report]:
        var home = new AzureHome(new AzureAddress(Setting("SQL"), Setting("FILES"), "files"));
        var result = await Breaker.BreakAsync(OldFolder.Read(folder), home, new AzureVandal(home), Number(each), new Random(1), CancellationToken.None);
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(result, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }) + "\n");
        Console.WriteLine($"{result.Broken} accidents of {result.Kinds} kinds among {result.Records} records: {result.Found} found, {result.FalseAlarms} false alarms.");
        return result.Found == result.Broken && result.FalseAlarms == 0 ? 0 : 1;

    default:
        Console.Error.WriteLine("lab make <folder> <records> <seed>\nlab upload <folder> <container>\nlab break <folder> <times> <report>");
        return 2;
}

static string Setting(string name) => Environment.GetEnvironmentVariable($"MOVINGDAY_{name}") ?? throw new InvalidOperationException($"MOVINGDAY_{name} is not set.");

static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
