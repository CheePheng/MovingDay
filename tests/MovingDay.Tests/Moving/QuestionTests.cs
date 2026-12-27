using MovingDay.Moving;
using MovingDay.Notes;
using MovingDay.Records;
using static MovingDay.Notes.NotesItem;

namespace MovingDay.Tests.Moving;

public class QuestionTests
{
    const string Rosa = "CN=Rosa Lindqvist/OU=Harbour/O=PortOtter";
    static readonly DateTimeOffset Today = new(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void What_can_not_be_read_becomes_a_question_and_all_of_them_come_at_once()
    {
        var conversion = new Converter().Convert(Old.Document("Permit", Of("DateFrom", "31.02.2001"), Of("DateTo", "01.06.2001"), Of("Fee", "free of charge")));

        Assert.Null(conversion.Record);
        Assert.Equal(
            [new Question(Old.Id, "DateFrom", "31.02.2001", Why.UnclearDate), new Question(Old.Id, "Fee", "free of charge", Why.UnclearAmount)],
            conversion.Questions);
    }

    [Fact]
    public void An_answer_is_used_and_kept_beside_the_old_words()
    {
        var permit = Assert.IsType<BerthPermit>(Convert(Old.Document("Permit", Of("DateFrom", "31.02.2001"), Of("Fee", "free of charge")),
            Answer("DateFrom", "31.02.2001", "28.02.2001"), Answer("Fee", "free of charge", "0.00")));

        Assert.Equal((new DateOnly(2001, 2, 28), 0m), (permit.StartsOn, permit.Fee));
        Assert.Equal(
            [new Decision("DateFrom", "31.02.2001", "28.02.2001", Rosa, Today), new Decision("Fee", "free of charge", "0.00", Rosa, Today)],
            permit.Decisions);
    }

    [Fact]
    public void To_leave_a_field_empty_is_an_answer_too()
    {
        var permit = Assert.IsType<BerthPermit>(Convert(Old.Document("Permit", Of("DateFrom", "31.02.2001")), Answer("DateFrom", "31.02.2001", "")));

        Assert.Null(permit.StartsOn);
        Assert.Equal("31.02.2001", permit.Decisions.Single().OldText);
    }

    [Fact]
    public void An_answer_that_can_not_be_read_either_is_asked_again()
    {
        Assert.Single(new Converter([Answer("DateFrom", "31.02.2001", "sometime in March")]).Convert(Old.Document("Permit", Of("DateFrom", "31.02.2001"))).Questions);
    }

    [Fact]
    public void An_answer_about_other_words_is_no_answer()
    {
        // On Saturday the fee was “as agreed”, and Rosa said what that means. On Sunday somebody wrote something else there.
        var permit = Old.Document("Permit", Of("Fee", "nothing, he paid with fish"));

        Assert.Equal([new Question(Old.Id, "Fee", "nothing, he paid with fish", Why.UnclearAmount)], new Converter([Answer("Fee", "as agreed", "1250")]).Convert(permit).Questions);
    }

    [Fact]
    public void Two_questions_about_the_same_text_get_an_answer_each()
    {
        var letter = Convert(Old.Document("Letter", Old.Body("<par>Look: <picture/> and <embeddedview/></par>")), Answer("Body", "picture", "Leave it out"), Answer("Body", "embeddedview", "Nobody needs it"));

        Assert.Equal([("picture", "Leave it out"), ("embeddedview", "Nobody needs it")], letter.Decisions.Select(decision => (decision.OldText, decision.NewText)));
    }

    [Fact]
    public void An_answer_that_names_neither_of_the_two_versions_is_asked_again()
    {
        var (first, second) = TwoVersions();
        var mistyped = new Converter([Answer("Version", "", $"{Guid.NewGuid():N}")], new Dictionary<Guid, Guid> { [second.Id] = first.Id });

        Assert.All([first, second], version => Assert.Equal([new Question(first.Id, "Version", "", Why.TwoVersions)], mistyped.Convert(version).Questions));
    }

    [Fact]
    public void Two_versions_of_a_record_both_wait_until_somebody_says_which_one_counts()
    {
        var (first, second) = TwoVersions();
        var others = new Dictionary<Guid, Guid> { [second.Id] = first.Id };

        var open = new Converter([], others);
        Assert.Equal([new Question(first.Id, "Version", "", Why.TwoVersions)], open.Convert(first).Questions);
        Assert.Equal([new Question(first.Id, "Version", "", Why.TwoVersions)], open.Convert(second).Questions);

        var answered = new Converter([Answer("Version", "", second.Id.ToString("N"))], others);
        Assert.Equal((second.Id, null), (answered.Convert(first).Record!.ReplacedBy, answered.Convert(second).Record!.ReplacedBy));
        Assert.Null(answered.Convert(second).Record!.AnswerTo);
    }

    [Fact]
    public void A_record_that_was_cut_long_ago_moves_only_when_somebody_agrees()
    {
        var cut = Old.Document("Letter") with { IsTruncated = true };

        Assert.Equal([new Question(Old.Id, "Record", "", Why.CutInTheOldDatabase)], new Converter().Convert(cut).Questions);
        Assert.Equal("Move what is left", Convert(cut, Answer("Record", "", "Move what is left")).Decisions.Single().NewText);
    }

    [Fact]
    public void A_file_that_can_not_be_opened_is_a_question()
    {
        var document = Old.Document("Letter") with { Files = [new("plan.wpd", "plan.wpd", default, IsReadable: false), new("tides.txt", "tides.txt", "high"u8.ToArray())] };

        Assert.Equal([new Question(Old.Id, "File plan.wpd", "plan.wpd", Why.UnreadableFile)], new Converter().Convert(document).Questions);

        var letter = Convert(document, Answer("File plan.wpd", "plan.wpd", "Leave it out"));
        Assert.Equal(["tides.txt"], letter.Files.Select(file => file.Name));
        Assert.Equal("plan.wpd", letter.Decisions.Single().OldText);
    }

    [Fact]
    public void Something_unknown_in_the_text_is_a_question()
    {
        var document = Old.Document("Letter", Old.Body("<par>Look: <picture><gif>R0lG</gif></picture></par>"));

        Assert.Equal([new Question(Old.Id, "Body", "picture", Why.UnknownContent)], new Converter().Convert(document).Questions);
    }

    [Fact]
    public void A_form_that_nobody_told_us_about_is_a_question_and_the_answer_names_another_form()
    {
        var document = Old.Document("Fax Cover", Of("SendTo", "Harbour Kuala Seriti"));

        Assert.Equal([new Question(Old.Id, "Form", "Fax Cover", Why.UnknownForm)], new Converter().Convert(document).Questions);
        Assert.Equal("Harbour Kuala Seriti", Assert.IsType<Letter>(Convert(document, Answer("Form", "Fax Cover", "Letter"))).Recipient);
    }

    [Fact]
    public void A_date_without_a_time_is_no_moment()
    {
        var document = Old.Document("Incident Report", Of("HappenedAt", Old.Day(2012, 3, 11)));

        Assert.Equal([new Question(Old.Id, "HappenedAt", "20120311", Why.UnclearDate)], new Converter().Convert(document).Questions);

        var incident = Assert.IsType<Incident>(Convert(document, Answer("HappenedAt", "20120311", "20120311T220000,00+08")));
        Assert.Equal(new DateTimeOffset(2012, 3, 11, 22, 0, 0, TimeSpan.FromHours(8)), incident.HappenedAt);
    }

    [Fact]
    public void Two_values_in_a_field_for_one_are_a_question()
    {
        Assert.Equal(
            [new Question(Old.Id, "Boat", "Zoë; Zoë II", Why.MoreThanOneValue), new Question(Old.Id, "Fee", "10; 20", Why.MoreThanOneValue)],
            new Converter().Convert(Old.Document("Permit", Of("Boat", "Zoë", "Zoë II"), Of("Fee", 10m, 20m))).Questions);
    }

    [Fact]
    public void A_field_that_the_new_form_does_not_have_is_kept()
    {
        var letter = Convert(Old.Document("Letter",
            Of("Subject", "Moorings"), Of("Remarks", "ask Rosa", "again"), Of("Pages", 3m), Of("FiledOn", Old.Day(2012, 3, 15)), Of("Empty", ""), Of("$Revisions", Old.Day(2012, 3, 14))));

        Assert.Equal([new OtherField("Remarks", "ask Rosa; again"), new OtherField("Pages", "3"), new OtherField("FiledOn", "20120315")], letter.OtherFields);
    }

    [Fact]
    public void Formatted_text_in_a_field_that_the_new_form_does_not_have_is_a_question()
    {
        var document = Old.Document("Letter", Old.Body("<par>Dear Ben</par>"), Old.Body("<par>don't tell Ben</par>") with { Name = "Comments" });

        Assert.Equal([new Question(Old.Id, "Comments", "don't tell Ben", Why.UnknownContent)], new Converter().Convert(document).Questions);
    }

    [Fact]
    public void The_text_still_names_a_file_that_was_left_out()
    {
        var document = Old.Document("Letter", Old.Body("<par><attachmentref name='plan.wpd'/> and <attachmentref name='tides.txt'/></par>")) with
        {
            Files = [new("plan.wpd", "plan.wpd", default, IsReadable: false), new("tides.txt", "tides.txt", "high"u8.ToArray())],
        };

        Assert.Equal("<p>plan.wpd and <a href=\"file:1\">tides.txt</a></p>", Convert(document, Answer("File plan.wpd", "plan.wpd", "Leave it out")).Body);
    }

    [Fact]
    public void A_moment_needs_a_time_zone()
    {
        // Without one, the answer would mean another moment on every computer.
        var document = Old.Document("Incident Report", Of("HappenedAt", Old.Day(2012, 3, 11)));

        Assert.Single(new Converter([Answer("HappenedAt", "20120311", "2012-03-11T22:00")]).Convert(document).Questions);
        Assert.Equal(
            new DateTimeOffset(2012, 3, 11, 22, 0, 0, TimeSpan.FromHours(8)),
            Assert.IsType<Incident>(Convert(document, Answer("HappenedAt", "20120311", "2012-03-11T22:00+08:00"))).HappenedAt);
    }

    static (NotesDocument First, NotesDocument Second) TwoVersions()
    {
        var first = Old.Document("Letter");
        return (first, first with { Id = Old.OtherId, Parent = first.Id, IsConflict = true });
    }

    static OfficeRecord Convert(NotesDocument document, params Answer[] answers)
    {
        var conversion = new Converter(answers).Convert(document);
        Assert.Empty(conversion.Questions);
        return conversion.Record!;
    }

    static Answer Answer(string field, string oldText, string text) => new(Old.Id, field, oldText, text, Rosa, Today);
}
