using FluentAssertions;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class WebLinkTests
{
    private static readonly DateTime s_now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static TelemetrySnapshot Ship(string name, string className, string manufacturer) =>
        new(new Dictionary<string, IReadOnlyDictionary<string, TelemetryValue>>
        {
            ["vehicle"] = new Dictionary<string, TelemetryValue>
            {
                [WebLinkEvaluator.NamePath] = new(TelemetryValueKind.Text, Text: name),
                [WebLinkEvaluator.ClassPath] = new(TelemetryValueKind.Text, Text: className),
                [WebLinkEvaluator.ManufacturerPath] = new(TelemetryValueKind.Text, Text: manufacturer)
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

        WebLinkEvaluator.BuildUri(template, tokens)!.AbsoluteUri.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("file:///C:/Windows/notepad.exe")]
    [InlineData("javascript://x")]
    [InlineData("ftp://wiki.example/{ship}")]
    public void BuildUri_RefusesEmptyAndNonWebAddresses(string? template) =>
        WebLinkEvaluator.BuildUri(template, new Dictionary<string, string> { ["ship"] = "x" }).Should().BeNull();

    [Fact]
    public void TheKeyIsAvailableWithAShipAndPressingOpensTheAddress()
    {
        List<Uri> opened = [];
        WebLinkEvaluator evaluator = new(opened.Add);
        TelemetryDisplaySettings display = new()
        {
            Url = "https://wiki.example/{ship}",
            AvailableRule = new TelemetryRule { Text = "{manufacturer}\n{class}" }
        };

        TelemetryEvaluation none = evaluator.Evaluate(display, null, TelemetrySchema.Bundled, s_now);
        none.Text.Should().Be("Web");
        none.Match.Rule.Should().BeSameAs(display.DefaultRule);
        evaluator.OnKeyPressed();
        opened.Should().BeEmpty();

        TelemetryEvaluation available = evaluator.Evaluate(
            display, Ship("Gladius", "AEGS_Gladius", "Aegis Dynamics"), TelemetrySchema.Bundled, s_now);
        available.Text.Should().Be("Aegis Dynamics\nAEGS_Gladius");
        available.Match.Rule.Should().BeSameAs(display.AvailableRule);
        available.Match.Index.Should().NotBe(none.Match.Index);
        evaluator.OnKeyPressed();
        opened.Select(u => u.AbsoluteUri).Should().Equal("https://wiki.example/Gladius");

        evaluator.Evaluate(display, null, TelemetrySchema.Bundled, s_now);
        evaluator.OnKeyPressed();
        opened.Should().HaveCount(1);
    }

    [Fact]
    public void TheDefaultTextOfTheAvailableLookShowsTheShipName()
    {
        WebLinkEvaluator evaluator = new(_ => { });

        TelemetryEvaluation result = evaluator.Evaluate(
            new TelemetryDisplaySettings(), Ship("Gladius", "AEGS_Gladius", "Aegis"), TelemetrySchema.Bundled, s_now);

        result.Text.Should().Be("Web\nGladius");
    }
}
