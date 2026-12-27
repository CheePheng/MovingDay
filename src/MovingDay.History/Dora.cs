namespace MovingDay.History;

/// <param name="Commit">The newest commit that went online with it.</param>
/// <param name="Works">Whether a visit to the live page right afterwards found everything working.</param>
public sealed record Deployment(string Commit, DateTimeOffset At, bool Works);

/// <summary>
/// The five numbers of dora.dev, for this project's page. A number is null when there's nothing to measure yet.
/// </summary>
/// <param name="Changes">Commits that went online after the first deployment.</param>
/// <param name="LeadTimeMinutes">From a commit until it was online and worked: the middle one of all changes.</param>
/// <param name="MinutesBetweenDeployments">The middle one, too.</param>
/// <param name="RecoveryMinutes">From a deployment that broke something until one that repaired it: the middle one.</param>
/// <param name="Failed">Deployments that broke the page, and those that were followed by a repair of something visitors had already seen.</param>
/// <param name="ReworkRate">Deployments that repaired something.</param>
public sealed record DoraReport(
    int Deployments,
    int Changes,
    double? LeadTimeMinutes,
    double? MinutesBetweenDeployments,
    double? RecoveryMinutes,
    int Failed,
    double ChangeFailRate,
    double ReworkRate);

public static class Dora
{
    /// <summary>A repair of something that the visit after a deployment hadn't noticed says so itself.</summary>
    const string Repair = "Fix: ";

    /// <param name="commits">The oldest one first.</param>
    /// <param name="attempts">The oldest one first. The same commit once more is no deployment, unless it repairs something.</param>
    public static DoraReport Of(IReadOnlyList<Commit> commits, IReadOnlyList<Deployment> attempts)
    {
        var deployments = attempts.Where((attempt, i) => i == 0 || attempt.Commit != attempts[i - 1].Commit || !attempts[i - 1].Works).ToArray();
        var places = commits.Select((commit, place) => (commit.Id, place)).ToDictionary(pair => pair.Id, pair => pair.place);
        var leadTimes = new List<double>();
        var pauses = new List<double>();
        var recoveries = new List<double>();
        var (failed, rework) = (0, 0);
        DateTimeOffset? brokenSince = null;
        var online = -1; // the place of the newest commit that visitors have

        for (var i = 0; i < deployments.Length; i++)
        {
            var deployment = deployments[i];
            if (i > 0) pauses.Add((deployment.At - deployments[i - 1].At).TotalMinutes);

            var place = places[deployment.Commit];
            var news = i == 0 ? [] : commits.Skip(online + 1).Take(place - online).ToArray();

            // Nobody has written down since when visitors saw the mistake. So it counts against the release before.
            if (brokenSince is null && news.Any(commit => commit.Subject.StartsWith(Repair, StringComparison.Ordinal))) (failed, brokenSince) = (failed + 1, deployments[i - 1].At);
            if (brokenSince is not null) rework++;

            if (!deployment.Works)
            {
                failed++;
                brokenSince ??= deployment.At;
                if (i == 0) online = place;
                continue;
            }
            if (brokenSince is { } since) recoveries.Add((deployment.At - since).TotalMinutes);
            brokenSince = null;
            leadTimes.AddRange(news.Select(commit => (deployment.At - commit.At).TotalMinutes));
            online = Math.Max(online, place);
        }

        return new(
            deployments.Length,
            leadTimes.Count,
            Middle(leadTimes),
            Middle(pauses),
            Middle(recoveries),
            failed,
            Share(failed, deployments.Length),
            Share(rework, deployments.Length));
    }

    static double Share(int part, int all) => all == 0 ? 0 : (double)part / all;

    static double? Middle(List<double> values)
    {
        if (values.Count == 0) return null;
        values.Sort();
        return (values[(values.Count - 1) / 2] + values[values.Count / 2]) / 2;
    }
}
