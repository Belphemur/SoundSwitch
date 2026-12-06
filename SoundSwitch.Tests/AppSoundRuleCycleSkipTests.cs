using System;
using System.Collections.Generic;

using FluentAssertions;

using NUnit.Framework;

using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Model;
using SoundSwitch.Services;

namespace SoundSwitch.Tests;

/// <summary>
/// Pins the App Rule hotkey cycle decision (issue #2645, ADR
/// docs/design/app-rules/2026-12-05-cycle-active-devices.md): a press applies the next
/// pair whose device is available now, skipping disconnected pairs and wrapping around;
/// neither a fully unavailable cycle nor a no-process press moves the cursor.
/// </summary>
[TestFixture]
public class AppSoundRuleCycleSkipTests
{
    private static AppSoundRuleDevicePair Pair(string name) => new()
    {
        Playback = new DeviceInfo($"{name} speakers", $"{name}-id", EDataFlow.eRender, false, DateTime.UtcNow)
    };

    /// <summary>
    /// Calls the manager's cycle decision with <paramref name="cursor"/> meaning "the pair
    /// to try next" (0 on a fresh rule) and only <paramref name="usable"/> pairs available.
    /// </summary>
    private static (int? Index, int NextCursor) Select(
        IReadOnlyList<AppSoundRuleDevicePair> pairs,
        int cursor,
        int matchCount,
        params AppSoundRuleDevicePair[] usable)
    {
        var usableSet = new HashSet<AppSoundRuleDevicePair>(usable);
        var index = AppSoundLockManager.SelectNextUsablePairIndex(pairs, cursor, matchCount, usableSet.Contains, out var nextCursor);
        return (index, nextCursor);
    }

    [Test]
    public void FirstPress_AppliesTheFirstPair()
    {
        // 2026-10-22 ADR section 6.3: the first press applies pair 0.
        var a = Pair("a");
        var b = Pair("b");

        var (index, nextCursor) = Select(new[] { a, b }, cursor: 0, matchCount: 1, a, b);

        index.Should().Be(0);
        nextCursor.Should().Be(1);
    }

    [Test]
    public void DisconnectedNextPair_IsSkipped_AndCursorAdvancesPastTheUsablePair()
    {
        // The #2645 scenario: the pair at the cursor points at a disconnected device.
        var a = Pair("a");
        var disconnected = Pair("disconnected");
        var c = Pair("c");
        var d = Pair("d");
        var pairs = new[] { a, disconnected, c, d };

        var (index, nextCursor) = Select(pairs, cursor: 1, matchCount: 1, a, c, d);

        // The disconnected pair is skipped; c is applied and the cursor moves past it to d.
        index.Should().Be(2);
        nextCursor.Should().Be(3);
    }

    [Test]
    public void WrapAround_FromTheLastPairToTheFirst()
    {
        var a = Pair("a");
        var b = Pair("b");
        var disconnected = Pair("disconnected");
        var pairs = new[] { a, b, disconnected };

        // The last pair is unavailable, so the walk wraps to the first one.
        var (index, nextCursor) = Select(pairs, cursor: 2, matchCount: 1, a);

        index.Should().Be(0);
        nextCursor.Should().Be(1);
    }

    [Test]
    public void NoneUsable_LeavesTheCursorUnchanged()
    {
        var a = Pair("a");
        var b = Pair("b");

        var (index, nextCursor) = Select(new[] { a, b }, cursor: 1, matchCount: 1);

        index.Should().BeNull();
        nextCursor.Should().Be(1);
    }

    [Test]
    public void NoProcessMatch_LeavesTheCursorUnchanged()
    {
        var a = Pair("a");
        var b = Pair("b");

        // Devices are available, but nobody is running: the no-process path must not move
        // the cycle, so the next press starts where this one would have.
        var (index, nextCursor) = Select(new[] { a, b }, cursor: 1, matchCount: 0, a, b);

        index.Should().BeNull();
        nextCursor.Should().Be(1);
    }

    [Test]
    public void EmptyPairList_ReturnsNull()
    {
        var (index, nextCursor) = Select(Array.Empty<AppSoundRuleDevicePair>(), cursor: 0, matchCount: 1);

        index.Should().BeNull();
        nextCursor.Should().Be(0);
    }

    [Test]
    public void ConsecutivePresses_VisitEachPairOnceThenWrap()
    {
        var a = Pair("a");
        var b = Pair("b");
        var c = Pair("c");
        var pairs = new[] { a, b, c };

        var first = Select(pairs, cursor: 0, matchCount: 1, a, b, c);
        var second = Select(pairs, cursor: first.NextCursor, matchCount: 1, a, b, c);
        var third = Select(pairs, cursor: second.NextCursor, matchCount: 1, a, b, c);

        first.Index.Should().Be(0);
        second.Index.Should().Be(1);
        third.Index.Should().Be(2);
        third.NextCursor.Should().Be(0);
    }
}
