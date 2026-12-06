using System;
using System.Collections.Generic;

using FluentAssertions;

using NUnit.Framework;

using SoundSwitch.Common.Framework.Audio.Device;

namespace SoundSwitch.Tests;

/// <summary>
/// The shared cycle walker used by the device cycler and the App Rule hotkey cycle:
/// scan forward from the current entry (exclusive), wrap at the end, skip unusable entries.
/// </summary>
[TestFixture]
public class CycleSelectorTests
{
    private static readonly IReadOnlyList<string> Cycle = new[] { "a", "b", "c" };

    private static Func<string, bool> Usable(params string[] entries)
    {
        var usable = new HashSet<string>(entries);
        return entry => usable.Contains(entry);
    }

    [Test]
    public void NextUsableIndex_ScansForwardExclusive()
    {
        // The start entry is usable too, but the walk must move past it to the next one.
        CycleSelector.NextUsableIndex(Cycle, 0, Usable("a", "b")).Should().Be(1);
    }

    [Test]
    public void NextUsableIndex_SkipsUnusableEntries()
    {
        CycleSelector.NextUsableIndex(Cycle, 0, Usable("c")).Should().Be(2);
    }

    [Test]
    public void NextUsableIndex_WrapsAround()
    {
        CycleSelector.NextUsableIndex(Cycle, 2, Usable("a")).Should().Be(0);
    }

    [Test]
    public void NextUsableIndex_NoneUsable_ReturnsNull()
    {
        CycleSelector.NextUsableIndex(Cycle, 0, _ => false).Should().BeNull();
    }

    [Test]
    public void NextUsableIndex_StartIndexPastEnd_Wraps()
    {
        // 7 normalizes to entry 1; the scan starts at entry 2 and wraps to entry 0.
        CycleSelector.NextUsableIndex(Cycle, 7, Usable("a")).Should().Be(0);
    }

    [Test]
    public void NextUsableIndex_StartIndexOnlyUsable_FallsBackAfterFullWrap()
    {
        // Only the current entry is usable: it is returned after a complete wrap, never first.
        CycleSelector.NextUsableIndex(Cycle, 1, Usable("b")).Should().Be(1);
    }

    [TestCase(0, 1)]
    [TestCase(1, 2)]
    [TestCase(2, 0)]
    public void NextUsableIndex_AllUsable_MatchesDeviceCyclerRingAdvance(int currentIndex, int expectedNext)
    {
        // ADeviceCycler advances to the entry after the current default, wrapping at the end.
        CycleSelector.NextUsableIndex(Cycle, currentIndex, _ => true).Should().Be(expectedNext);
    }

    [Test]
    public void NextUsableIndex_CurrentNotInCycle_StartsAtFirst()
    {
        // The old SkipWhile(...).FirstOrDefault() ?? audioDevices[0] fallback used when the
        // current default isn't part of the list: -1 starts the walk at the first entry.
        CycleSelector.NextUsableIndex(Cycle, -1, _ => true).Should().Be(0);
    }

    [Test]
    public void NextUsableIndex_EmptyList_ReturnsNull()
    {
        CycleSelector.NextUsableIndex(Array.Empty<string>(), 0, _ => true).Should().BeNull();
    }
}
