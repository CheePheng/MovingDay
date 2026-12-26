using System.Text.Json.Serialization;

namespace MovingDay.Page.Story;

/// <summary>What the newest run on GitHub has found out. Its workflow puts these numbers beside the page, and nobody edits them.</summary>
public sealed record LabResults(DateTimeOffset At, string Run, Saturday Saturday, Interrupted Interrupted, Sunday Sunday, AccidentCount Accidents, int Tests, History History);

public sealed record LastCheck(bool Complete, int Records, int Files, int Facts, int Different, int Missing, int Held);

public sealed record Saturday(int Kills, LastCheck Check);

/// <param name="Records">Records whose file was stored when their mover died, but that weren't saved themselves.</param>
public sealed record Interrupted(int Records, InterruptedRecord? Example);

public sealed record InterruptedRecord(IReadOnlyList<LogLine> Steps);

public sealed record LogLine(long At, string Who, string What);

/// <summary>The outage. All durations are in seconds.</summary>
public sealed record Sunday(double AlarmAfter, double OffFor, double MovesAgainAfter, IReadOnlyList<Moment> Timeline, LastCheck Check);

/// <param name="Cause">What the alarm gave as its reason.</param>
public sealed record Moment(long At, string What, string? Cause);

public sealed record AccidentCount(int Kinds, int Broken, int Found, int FalseAlarms);

public sealed record History(TestsFirst Replay, Releases Dora, DateTimeOffset? Since, DateTimeOffset? Until);

public sealed record TestsFirst(int Behaviours, int Proven, IReadOnlyList<string> NotProven);

/// <summary>The five numbers of dora.dev. Null means that there has been nothing to measure yet.</summary>
public sealed record Releases(int Deployments, int Changes, double? LeadTimeMinutes, double? MinutesBetweenDeployments, double? RecoveryMinutes, int Failed, double ReworkRate);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LabResults))]
public sealed partial class ResultsJson : JsonSerializerContext;
