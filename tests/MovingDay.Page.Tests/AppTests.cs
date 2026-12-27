using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace MovingDay.Page.Tests;

/// <summary>
/// The move lives in this page's memory, so a link that replaces the page would throw it away. And if the page is shown inside a frame,
/// GitHub refuses to open there.
/// </summary>
public class AppTests : BunitContext
{
    [Theory]
    [InlineData("#/")]
    [InlineData("#/how")]
    [InlineData("#/results")]
    public void A_link_that_leads_away_opens_in_a_tab_of_its_own(string tab)
    {
        Services.AddSingleton(new HttpClient(new TestResultsTests.Server(TestResultsTests.Sample)) { BaseAddress = new Uri("http://localhost/") });
        Services.GetRequiredService<NavigationManager>().NavigateTo(tab);
        var app = Render<App>();
        app.WaitForAssertion(() => Assert.DoesNotContain("One moment", app.Markup));

        AssertTabOfItsOwn(app.FindAll("a"));
    }

    [Fact]
    public void So_does_a_link_that_is_there_before_the_program_has_loaded()
    {
        var html = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html"));

        AssertTabOfItsOwn(new HtmlParser().ParseDocument(html).QuerySelectorAll("#app a"));
    }

    static void AssertTabOfItsOwn(IEnumerable<IElement> links)
    {
        var away = links.Where(link => link.GetAttribute("href") is { } address && !address.StartsWith('#')).ToList();
        Assert.NotEmpty(away);
        Assert.All(away, link => Assert.True(link.GetAttribute("target") == "_blank", link.OuterHtml));
    }
}
