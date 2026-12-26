using System.Text.RegularExpressions;

namespace MovingDay.Page.Views;

/// <summary>Turns the links in the text of a moved record into links of this page.</summary>
static partial class NewHtml
{
    public static string Of(string body) => FileLink().Replace(RecordLink().Replace(body, link => $"href=\"#/record/{Guid.Parse(link.Groups[1].Value):N}\""), "<span class=\"file\">$1</span>");

    [GeneratedRegex("href=\"record:([0-9a-fA-F-]+)\"")]
    private static partial Regex RecordLink();

    [GeneratedRegex("<a href=\"file:\\d+\">(.*?)</a>")]
    private static partial Regex FileLink();
}
