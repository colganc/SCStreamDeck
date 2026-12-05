using FluentAssertions;
using SCStreamDeck.Services.Core;

namespace Tests.Unit.Services.Core;

public sealed class DeprecatedKeyRegistryTests
{
    [Fact]
    public void GetKeys_OrdersByTypeThenPosition()
    {
        DeprecatedKeyRegistry registry = new();
        registry.Register(new object(), new DeprecatedKeyInfo("Toggle Key", 1, 0, null));
        registry.Register(new object(), new DeprecatedKeyInfo("Adaptive Key", 2, 1, "a"));
        registry.Register(new object(), new DeprecatedKeyInfo("Adaptive Key", 0, 3, "b"));

        registry.GetKeys().Select(k => k.Function).Should().Equal("b", "a", null);
    }

    [Fact]
    public void Unregister_OfReplacedInstance_KeepsTheNewInstance()
    {
        DeprecatedKeyRegistry registry = new();
        object oldKey = new();
        object newKey = new();
        DeprecatedKeyInfo info = new("Toggle Key", 0, 0, null);

        registry.Register(oldKey, info);
        registry.Register(newKey, info);
        registry.Unregister(oldKey);

        registry.GetKeys().Should().ContainSingle();
    }

    [Fact]
    public void Changed_FiresOnlyWhenTheListChanges()
    {
        DeprecatedKeyRegistry registry = new();
        object key = new();
        DeprecatedKeyInfo info = new("Adaptive Key", 0, 0, "x");
        int changes = 0;
        registry.Changed += () => changes++;

        registry.Register(key, info);
        registry.Register(key, info with { });
        registry.Register(key, info with { Function = "y" });
        registry.Unregister(key);
        registry.Unregister(key);

        changes.Should().Be(3);
    }
}
