using MovingDay.History;

namespace MovingDay.Tests.History;

public class DoraTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_change_takes_from_its_commit_until_it_is_online()
    {
        // The changes of 10 and 20 past go online together at half past. The one of 40 past takes six minutes.
        var dora = Dora.Of([Change(0), Change(10), Change(20), Change(40)], [Online(0, 8), Online(20, 30), Online(40, 46)]);

        Assert.Equal((3, 3), (dora.Deployments, dora.Changes));
        Assert.Equal(10, dora.LeadTimeMinutes); // the middle one of 20, 10 and 6
        Assert.Equal(19, dora.MinutesBetweenDeployments); // between 22 and 16
    }

    [Fact]
    public void What_was_there_before_the_first_deployment_is_no_change()
    {
        var dora = Dora.Of([Change(0), Change(1), Change(2)], [Online(2, 60)]);

        Assert.Equal((1, 0), (dora.Deployments, dora.Changes));
        Assert.Null(dora.LeadTimeMinutes);
        Assert.Null(dora.MinutesBetweenDeployments);
    }

    [Fact]
    public void A_change_that_is_not_online_yet_does_not_count()
    {
        Assert.Equal(1, Dora.Of([Change(0), Change(10), Change(20)], [Online(0, 5), Online(10, 15)]).Changes);
    }

    [Fact]
    public void A_deployment_that_breaks_the_page_is_an_incident_until_one_works_again()
    {
        var dora = Dora.Of([Change(0), Change(10), Change(20), Change(30), Change(50)], [Online(0, 5), Online(10, 15, works: false), Online(20, 25, works: false), Online(30, 36), Online(50, 56)]);

        Assert.Equal((2, 0.4), (dora.Failed, dora.ChangeFailRate));
        Assert.Equal(21, dora.RecoveryMinutes); // from 15 past until 36 past
    }

    [Fact]
    public void A_deployment_is_rework_when_it_repairs_what_visitors_have_seen()
    {
        // One comes after a broken page. The other one repairs something that the pipeline hadn't noticed.
        var dora = Dora.Of([Change(0), Change(10), Change(20), Change(30, "Fix: the phone number is a link again"), Change(40)], [Online(0, 5), Online(10, 15, works: false), Online(20, 25), Online(30, 35), Online(40, 45)]);

        Assert.Equal(0.4, dora.ReworkRate);
    }

    [Fact]
    public void What_only_visitors_could_notice_counts_against_the_release_before_its_repair()
    {
        // The visit right after the release of 15 past had found nothing. The repair is online at 35 past.
        var dora = Dora.Of([Change(0), Change(10), Change(30, "Fix: 116 files have arrived")], [Online(0, 5), Online(10, 15), Online(30, 35)]);

        Assert.Equal((1, 20), (dora.Failed, dora.RecoveryMinutes));
    }

    [Fact]
    public void Without_incidents_there_is_no_time_of_recovery()
    {
        var dora = Dora.Of([Change(0), Change(10)], [Online(0, 5), Online(10, 15)]);

        Assert.Equal((0, 0.0, 0.0), (dora.Failed, dora.ChangeFailRate, dora.ReworkRate));
        Assert.Null(dora.RecoveryMinutes);
    }

    [Fact]
    public void The_same_commit_once_more_is_no_deployment_unless_it_repairs_something()
    {
        var twice = Dora.Of([Change(0), Change(10)], [Online(0, 5), Online(10, 15), Online(10, 25)]);
        var repaired = Dora.Of([Change(0), Change(10)], [Online(0, 5), Online(10, 15, works: false), Online(10, 25)]);

        Assert.Equal((2, 1, 5), (twice.Deployments, twice.Changes, twice.LeadTimeMinutes));
        Assert.Equal((3, 1, 15, 10), (repaired.Deployments, repaired.Changes, repaired.LeadTimeMinutes, repaired.RecoveryMinutes));
    }

    static Commit Change(int minute, string subject = "Page: another colour") => new($"{minute}", Noon.AddMinutes(minute), subject);

    static Deployment Online(int change, int minute, bool works = true) => new($"{change}", Noon.AddMinutes(minute), works);
}
