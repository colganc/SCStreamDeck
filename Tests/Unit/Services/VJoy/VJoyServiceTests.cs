using FluentAssertions;
using Newtonsoft.Json;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.VJoy;

namespace Tests.Unit.Services.VJoy;

public sealed class VJoyServiceTests
{
    private const int AxisX = 0x30;

    private sealed class FakeDriver : IVJoyDriver
    {
        public bool IsAvailable { get; set; } = true;
        public bool CanAcquire { get; set; } = true;
        public HashSet<int> Devices { get; } = [1];
        public int Buttons { get; set; } = 32;
        public int AxisMin { get; set; }
        public int AxisMax { get; set; } = 32767;
        public HashSet<int> Axes { get; } = [AxisX, 0x31];
        public List<int> Acquired { get; } = [];
        public Dictionary<int, int> AxisValues { get; } = [];
        public List<(int Button, bool Pressed)> ButtonWrites { get; } = [];

        public bool DeviceExists(int device) => Devices.Contains(device);

        public bool Acquire(int device)
        {
            if (!CanAcquire)
            {
                return false;
            }

            Acquired.Add(device);
            return true;
        }

        public int FailWrites { get; set; }

        public void Relinquish(int device) => Acquired.Remove(device);

        public bool TryGetAxisRange(int device, int axis, out int min, out int max)
        {
            min = AxisMin;
            max = AxisMax;
            return Axes.Contains(axis);
        }

        public bool SetAxis(int device, int axis, int value)
        {
            if (FailWrites > 0)
            {
                FailWrites--;
                return false;
            }

            AxisValues[axis] = value;
            return true;
        }

        public int GetButtonCount(int device) => Buttons;

        public bool SetButton(int device, int button, bool pressed)
        {
            ButtonWrites.Add((button, pressed));
            return true;
        }
    }

    private static VJoyAction Axis(string mode, double? value, string axis = "x") =>
        new() { Target = "axis", Axis = axis, Mode = mode, Value = value };

    private static VJoyAction Button(string mode, int button = 3) =>
        new() { Target = "button", Button = button, Mode = mode };

    [Fact]
    public void Apply_SetsAxisAsPercentOfTheDeviceRange()
    {
        FakeDriver driver = new() { AxisMin = 1, AxisMax = 32769 };
        VJoyService service = new(driver);

        service.Apply(Axis("set", 100)).Should().BeTrue();
        driver.AxisValues[AxisX].Should().Be(32769);

        service.Apply(Axis("set", 0)).Should().BeTrue();
        driver.AxisValues[AxisX].Should().Be(1);
    }

    [Fact]
    public void Apply_NudgesFromTheLastValueStartingAtCenterAndClamps()
    {
        FakeDriver driver = new() { AxisMax = 1000 };
        VJoyService service = new(driver);

        service.Apply(Axis("increase", 10));
        driver.AxisValues[AxisX].Should().Be(600, "an axis that was never set starts at the center");

        service.Apply(Axis("decrease", 30));
        driver.AxisValues[AxisX].Should().Be(300);

        service.Apply(Axis("increase", 100));
        driver.AxisValues[AxisX].Should().Be(1000);
    }

    [Fact]
    public void Overlay_ExposesTheLastSetValuesAsAttributesAndChangedFiresOnWrites()
    {
        VJoyService service = new(new FakeDriver { AxisMax = 1000 });
        int changes = 0;
        service.Changed += () => changes++;

        TelemetrySnapshot? original = TelemetrySnapshot.Empty;
        service.Overlay(original).Should().BeSameAs(original, "nothing was set yet");

        service.Apply(Axis("set", 25)).Should().BeTrue();
        service.Apply(Axis("increase", 10, "ry")).Should().BeFalse("the device has no RY axis");
        service.Apply(Button("on", 5));
        service.Apply(Button("off", 6));
        changes.Should().Be(3);

        TelemetrySnapshot snapshot = service.Overlay(null)!;
        snapshot.TryGetValue("vjoy.1.x", out TelemetryValue x).Should().BeTrue();
        x.Number.Should().Be(25);
        snapshot.TryGetValue("vjoy.1.button5", out TelemetryValue on).Should().BeTrue();
        on.Boolean.Should().BeTrue();
        snapshot.TryGetValue("vjoy.1.button6", out TelemetryValue off).Should().BeTrue();
        off.Boolean.Should().BeFalse();
        snapshot.TryGetValue("vjoy.1.y", out _).Should().BeFalse("never set");
    }

    [Fact]
    public void GetFields_ListsTheAxesAndButtonsOfTheConfiguredDevices()
    {
        FakeDriver driver = new() { Buttons = 2 };
        driver.Devices.Add(3);
        VJoyService service = new(driver);

        service.GetFields().Select(f => f.Path).Should().Equal(
            "vjoy.1.x", "vjoy.1.y", "vjoy.1.button1", "vjoy.1.button2",
            "vjoy.3.x", "vjoy.3.y", "vjoy.3.button1", "vjoy.3.button2");

        driver.Devices.Clear();
        service.GetFields().Should().BeEmpty("vJoy has no devices");
    }

    [Fact]
    public void Apply_ToggleAndSetButtons()
    {
        FakeDriver driver = new();
        VJoyService service = new(driver);

        service.Apply(Button("toggle"));
        service.Apply(Button("toggle"));
        service.Apply(Button("on"));
        service.Apply(Button("off"));

        driver.ButtonWrites.Select(w => w.Pressed).Should().Equal(true, false, true, false);
    }

    [Fact]
    public async Task RunAsync_PulseAndHoldPressThenRelease()
    {
        FakeDriver driver = new();
        VJoyService service = new(driver);

        (await service.RunAsync(Button("pulse"))).Should().BeTrue();
        (await service.RunAsync(Button("hold", 4))).Should().BeTrue();

        driver.ButtonWrites.Should().Equal((3, true), (3, false), (4, true), (4, false));
    }

    [Fact]
    public void Apply_FailsWithoutChangingAnythingWhenTheDeviceCannotBeUsed()
    {
        FakeDriver missingAxis = new();
        missingAxis.Axes.Clear();
        new VJoyService(missingAxis).Apply(Axis("set", 50)).Should().BeFalse("the device has no such axis");

        FakeDriver fewButtons = new() { Buttons = 2 };
        new VJoyService(fewButtons).Apply(Button("on")).Should().BeFalse();
        fewButtons.ButtonWrites.Should().BeEmpty();

        new VJoyService(new FakeDriver { IsAvailable = false }).Apply(Axis("set", 50)).Should().BeFalse();
        new VJoyService(new FakeDriver { CanAcquire = false }).Apply(Axis("set", 50)).Should().BeFalse();
        new VJoyService(new FakeDriver()).Apply(new VJoyAction { Target = "axis", Axis = "nope" }).Should().BeFalse();
    }

    [Fact]
    public void Apply_ReacquiresTheDeviceWhenAWriteFails()
    {
        FakeDriver driver = new();
        VJoyService service = new(driver);
        service.Apply(Axis("set", 50)).Should().BeTrue();

        driver.FailWrites = 1;
        service.Apply(Axis("set", 100)).Should().BeTrue();
        driver.AxisValues[AxisX].Should().Be(32767);
        driver.Acquired.Should().Equal(1);

        driver.FailWrites = 2;
        service.Apply(Axis("set", 0)).Should().BeFalse();
    }

    [Fact]
    public void Apply_RetriesAcquireAfterAnEarlierFailure()
    {
        FakeDriver driver = new() { CanAcquire = false };
        VJoyService service = new(driver);
        service.Apply(Axis("set", 50)).Should().BeFalse();

        driver.CanAcquire = true;
        service.Apply(Axis("set", 50)).Should().BeTrue();
    }

    [Fact]
    public void Dispose_RelinquishesAcquiredDevices()
    {
        FakeDriver driver = new();
        VJoyService service = new(driver);
        service.Apply(Axis("set", 50));
        driver.Acquired.Should().Equal(1);

        service.Dispose();

        driver.Acquired.Should().BeEmpty();
    }

    [Fact]
    public void VJoyAction_ValidityAndDefaults()
    {
        new VJoyAction { Axis = "RZ" }.IsValid.Should().BeTrue("axis is the default target and names are case-insensitive");
        new VJoyAction { Axis = "RZ" }.EffectiveMode.Should().Be("set");
        new VJoyAction { Target = "button", Button = 1 }.EffectiveMode.Should().Be("pulse");
        new VJoyAction { Target = "button", Button = 1, Mode = "increase" }.EffectiveMode.Should().Be("pulse");
        new VJoyAction { Target = "button", Button = 129 }.IsValid.Should().BeFalse();
        new VJoyAction { Target = "button" }.IsValid.Should().BeFalse();
        new VJoyAction { Axis = "x", Device = 17 }.IsValid.Should().BeFalse();
        new VJoyAction { Axis = "w" }.IsValid.Should().BeFalse();
    }

    [Fact]
    public void GetPressActions_KeepsValidVJoyActionsOnly()
    {
        TelemetryRule rule = JsonConvert.DeserializeObject<TelemetryRule>(
            """
            {"actions": [
              {"vjoy": {"device": 2, "target": "axis", "axis": "y", "mode": "increase", "value": 5}},
              {"vjoy": {"target": "button"}},
              {"function": "v_toggle_lights"}
            ]}
            """)!;

        IReadOnlyList<TelemetryPressAction> actions = rule.GetPressActions();

        actions.Select(a => a.IsVJoyAction).Should().Equal(true, false);
        actions[0].VJoy!.EffectiveDevice.Should().Be(2);
    }
}
