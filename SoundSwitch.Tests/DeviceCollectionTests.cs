using System;
using System.Linq;

using FluentAssertions;

using NUnit.Framework;

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Collection;
using SoundSwitch.Common.Framework.Audio.Device;

namespace SoundSwitch.Tests;

/// <summary>
/// The user's device selection must keep two identical units apart: Windows numbers the second
/// one ("2- "), NameClean strips that number, so only the endpoint id tells them apart.
/// </summary>
[TestFixture]
public class DeviceCollectionTests
{
    private const string FirstId = "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}";
    private const string SecondId = "{0.0.0.00000000}.{22222222-2222-2222-2222-222222222222}";

    private static DeviceInfo Dongle(string prefix, string id) =>
        new($"Speakers ({prefix}UGREEN BT501)", id, EDataFlow.eRender, true, DateTime.UtcNow);

    private static readonly DeviceInfo First = Dongle("", FirstId);
    private static readonly DeviceInfo Second = Dongle("2- ", SecondId);

    [Test]
    public void IdenticalUnits_ShareNameClean()
    {
        Second.NameClean.Should().Be(First.NameClean);
    }

    [Test]
    public void Contains_IdenticalUnitNotSelected_ReturnsFalse()
    {
        var selected = new DeviceCollection<DeviceInfo>(new[] { First });

        selected.Contains(First).Should().BeTrue();
        selected.Contains(Second).Should().BeFalse();
    }

    [TestCase(FirstId, SecondId)]
    [TestCase(SecondId, FirstId)]
    public void Remove_OneOfTwoIdenticalUnits_KeepsTheOther(string removedId, string keptId)
    {
        var selected = new DeviceCollection<DeviceInfo>(new[] { First, Second });

        selected.Remove(removedId == FirstId ? First : Second).Should().BeTrue();

        selected.Select(device => device.Id).Should().Equal(keptId);
    }

    private static DeviceReadOnlyCollection<DeviceInfo> Live(params DeviceInfo[] devices) => new(devices, EDataFlow.eRender);

    [TestCase(FirstId, SecondId)]
    [TestCase(SecondId, FirstId)]
    public void RemoveResolvingTo_OneOfTwoIdenticalUnits_KeepsTheOther(string removedId, string keptId)
    {
        var selected = new DeviceCollection<DeviceInfo>(new[] { First, Second });

        selected.RemoveResolvingTo(removedId == FirstId ? First : Second, Live(First, Second)).Should().BeTrue();

        selected.Select(device => device.Id).Should().Equal(keptId);
    }

    [Test]
    public void RemoveResolvingTo_DeviceStoredUnderPreviousId_RemovesIt()
    {
        // The only unit came back under a new id: it shows as selected through the name match,
        // so unselecting it has to drop the entry saved under the old id.
        var selected = new DeviceCollection<DeviceInfo>(new[] { First });

        selected.RemoveResolvingTo(Second, Live(Second)).Should().BeTrue();

        selected.Should().BeEmpty();
    }

    [TestCase(FirstId)]
    [TestCase(SecondId)]
    public void IntersectWith_OneOfTwoIdenticalUnitsSelected_ReturnsOnlyThatUnit(string selectedId)
    {
        var selected = new DeviceCollection<DeviceInfo>(new[] { selectedId == FirstId ? First : Second });

        Live(First, Second).IntersectWith(selected).Select(device => device.Id).Should().Equal(selectedId);
    }
}
