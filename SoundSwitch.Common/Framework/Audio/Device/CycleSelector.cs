#nullable enable
using System;
using System.Collections.Generic;

namespace SoundSwitch.Common.Framework.Audio.Device
{
    /// <summary>
    /// Walks an ordered cycle and finds the next entry that is usable right now.
    /// Shared by the default device cycler and the App Rule hotkey pair cycle so the
    /// "only ever move to a usable entry" rule lives in one place (issue #2645).
    /// </summary>
    public static class CycleSelector
    {
        /// <summary>
        /// Walks an ordered cycle and returns the index of the next entry that is usable now.
        /// Scans forward from <paramref name="startIndex"/> (exclusive), wrapping at the end.
        /// Returns <c>null</c> when no entry is usable.
        /// </summary>
        /// <typeparam name="T">The cycle entry type.</typeparam>
        /// <param name="cycle">The ordered cycle; never modified.</param>
        /// <param name="startIndex">
        /// The index of the current entry. The scan begins at the following entry; it may be
        /// any integer (including negative or past the end) and is normalized by wrapping.
        /// </param>
        /// <param name="isUsable">Predicate deciding whether an entry can be used right now.</param>
        /// <returns>The index of the first usable entry after <paramref name="startIndex"/>, or <c>null</c>.</returns>
        public static int? NextUsableIndex<T>(IReadOnlyList<T> cycle, int startIndex, Func<T, bool> isUsable)
        {
            if (cycle == null) throw new ArgumentNullException(nameof(cycle));
            if (isUsable == null) throw new ArgumentNullException(nameof(isUsable));

            var count = cycle.Count;
            if (count == 0)
            {
                return null;
            }

            // Check the whole cycle at most once, starting at the entry after startIndex.
            for (var offset = 1; offset <= count; offset++)
            {
                var index = (int)(((long)startIndex + offset) % count);
                if (index < 0)
                {
                    index += count;
                }

                if (isUsable(cycle[index]))
                {
                    return index;
                }
            }

            return null;
        }
    }
}
