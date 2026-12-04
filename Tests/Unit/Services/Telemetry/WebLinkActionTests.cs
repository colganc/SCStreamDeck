using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class WebLinkActionTests
{
    private static TelemetrySnapshot Ship(string name, string className, string manufacturer) =>
        new(new Dictionary<string, IReadOnlyDictionary<string, TelemetryValue>>
        {
            ["vehicle"] = new Dictionary<string, TelemetryValue>
            {
                [WebLinkAction.NamePath] = new(TelemetryValueKind.Text, Text: name),
                [WebLinkAction.ClassPath] = new(TelemetryValueKind.Text, Text: className),
                [WebLinkAction.ManufacturerPath] = new(TelemetryValueKind.Text, Text: manufacturer)
            }
        });

    [Theory]
    [InlineData("https://wiki.example/{ship}", "https://wiki.example/Hornet%20F7A%20Mk%20II")]
    [InlineData("wiki.example/{manufacturer}/{CLASS}", "https://wiki.example/Anvil%20Aerospace/ANVL_Hornet_F7A_Mk2")]
    [InlineData("http://wiki.example/?q={ship}+{class}", "http://wiki.example/?q=Hornet%20F7A%20Mk%20II+ANVL_Hornet_F7A_Mk2")]
    public void BuildUri_FillsTheTokensPercentEncodedAndAddsHttps(string template, string expected)
    {
        Dictionary<string, string> tokens = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ship"] = "Hornet F7A Mk II", ["class"] = "ANVL_Hornet_F7A_Mk2", ["manufacturer"] = "Anvil Aerospace"
        };

        WebLinkAction.BuildUri(template, tokens)!.AbsoluteUri.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("file:///C:/Windows/notepad.exe")]
    [InlineData("javascript://x")]
    [InlineData("ftp://wiki.example/{ship}")]
    public void BuildUri_RefusesEmptyAndNonWebAddresses(string? template) =>
        WebLinkAction.BuildUri(template, new Dictionary<string, string> { ["ship"] = "x" }).Should().BeNull();

    [Fact]
    public void Open_FillsTheTokensFromTheShip()
    {
        List<Uri> opened = [];

        WebLinkAction.Open("https://wiki.example/{ship}", Ship("Gladius", "AEGS_Gladius", "Aegis Dynamics"), opened.Add);

        opened.Select(u => u.AbsoluteUri).Should().Equal("https://wiki.example/Gladius");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Open_WorksWithoutAShipAndLeavesTheTokensEmpty(bool hasSnapshot)
    {
        List<Uri> opened = [];
        TelemetrySnapshot? snapshot = hasSnapshot ? Ship("", "", "") : null;

        WebLinkAction.Open("https://wiki.example/{ship}", snapshot, opened.Add);
        WebLinkAction.Open("https://other.example/", snapshot, opened.Add);

        opened.Select(u => u.AbsoluteUri).Should().Equal("https://wiki.example/", "https://other.example/");
    }

    [Fact]
    public void Open_OpensNothingForAnInvalidAddress()
    {
        List<Uri> opened = [];

        WebLinkAction.Open("file:///C:/Windows/notepad.exe", null, opened.Add).Should().BeNull();

        opened.Should().BeEmpty();
    }

    [Fact]
    public void UrlActionsAreLocalAndKeptWithoutAFunction()
    {
        TelemetryRule rule = new()
        {
            Actions =
            [
                new TelemetryPressAction { Url = "https://wiki.example/{ship}" },
                new TelemetryPressAction { Url = "  " },
                new TelemetryPressAction()
            ]
        };

        IReadOnlyList<TelemetryPressAction> actions = rule.GetPressActions();

        actions.Should().ContainSingle().Which.IsLocalAction.Should().BeTrue();
    }
}
