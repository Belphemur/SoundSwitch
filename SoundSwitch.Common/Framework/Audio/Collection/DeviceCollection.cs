using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

using SoundSwitch.Common.Framework.Audio.Device;

namespace SoundSwitch.Common.Framework.Audio.Collection;

/// <summary>
/// Devices keyed by their endpoint id. Identical units share a <see cref="DeviceInfo.NameClean"/>,
/// so membership never relies on the name: recognizing a stored device whose id changed needs the
/// live devices, see <see cref="DeviceReadOnlyCollection{T}.Match"/>.
/// </summary>
public class DeviceCollection<T> : ICollection<T> where T : DeviceInfo
{
    private readonly Dictionary<string, T> _byId = new();

    public DeviceCollection(IEnumerable<T> deviceInfos)
    {
        foreach (var item in deviceInfos)
        {
            if (item == null)
            {
                continue;
            }

            _byId[item.Id] = item;
        }
    }

    public IEnumerator<T> GetEnumerator()
    {
        return _byId.Values.OrderBy(info => info.DiscoveredAt).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    public void Add(T item)
    {
        if (item == null)
        {
            throw new ArgumentNullException();
        }

        _byId[item.Id] = item;
    }

    public void Clear()
    {
        _byId.Clear();
    }

    public bool Contains(T item)
    {
        if (item == null)
        {
            throw new ArgumentNullException();
        }

        return _byId.ContainsKey(item.Id);
    }

    public void CopyTo(T[] array, int arrayIndex)
    {
        _byId.Values.CopyTo(array, arrayIndex);
    }

    public bool Remove(T item)
    {
        if (item == null)
        {
            throw new ArgumentNullException();
        }

        return _byId.Remove(item.Id);
    }

    /// <summary>
    /// Remove the device and every stored entry that resolves to it among the live devices, so an
    /// entry saved under a previous id can't keep the device selected.
    /// </summary>
    public bool RemoveResolvingTo<TLive>(TLive device, DeviceReadOnlyCollection<TLive> liveDevices) where TLive : DeviceInfo
    {
        var ids = _byId.Values
            .Where(stored => stored.Id == device.Id || liveDevices.Match(stored).Device?.Id == device.Id)
            .Select(stored => stored.Id)
            .ToList();

        foreach (var id in ids)
        {
            _byId.Remove(id);
        }

        return ids.Count > 0;
    }

    public int Count => _byId.Count;
    public bool IsReadOnly => false;
}
