using System.Text.Json;

using SoundSwitch.Audio.Manager;
using SoundSwitch.Audio.Manager.Interop.Enum;

// Test-only endpoint control. Unlike the app CLI this does not need a running
// SoundSwitch instance, and explicit endpoint operations never fall back to the default.
try
{
    var list = args.Length == 1 && args[0] == "list";
    var snapshot = args.Length == 1 && args[0] == "snapshot";
    var get = args.Length == 2 && args[0] == "get";
    var set = args.Length == 3 && args[0] == "set";
    if (!list && !snapshot && !get && !set)
        throw new ArgumentException("Usage: list | snapshot | get <endpoint-id> | set <endpoint-id> <true|false>");
    if (!list && !snapshot && string.IsNullOrWhiteSpace(args[1]))
        throw new ArgumentException("An explicit endpoint ID is required.");
    var switcher = AudioSwitcher.Instance;
    if (list)
    {
        // Every active capture endpoint — the same set the all-microphones toggle acts on — so a
        // caller can snapshot the whole mute layout by endpoint ID and restore it afterwards.
        var endpoints = switcher.GetAudioDevices(EDataFlow.eCapture, EDeviceState.Active)
                        ?? throw new InvalidOperationException("Enumerating the capture endpoints failed.");
        try
        {
            var states = endpoints.Select(endpoint => switcher.InteractWithDevice(endpoint, device =>
            {
                bool? muted = null;
                string? error = null;
                try
                {
                    if (device.EndpointVolume == null)
                        error = "Microphone volume control is unavailable.";
                    else
                        muted = device.EndpointVolume.Mute;
                }
                catch (Exception exception)
                {
                    error = exception.Message;
                }

                return new { id = device.Id, name = device.FriendlyName, isUsb = device.IsUsb, isMuted = muted, error };
            })).ToArray();
            Console.WriteLine(JsonSerializer.Serialize(states));
            return 0;
        }
        finally
        {
            foreach (var endpoint in endpoints)
                endpoint.Dispose();
        }
    }

    var muted = set && bool.Parse(args[2]);
    using var microphone = snapshot
        ? switcher.GetDefaultAudioDevice(EDataFlow.eCapture, ERole.eCommunications)
        : switcher.GetDevice(args[1]);
    if (microphone == null || microphone.DataFlow != EDataFlow.eCapture || microphone.State != EDeviceState.Active)
        throw new InvalidOperationException("The requested microphone is unavailable; no other endpoint will be changed.");

    var result = switcher.InteractWithDevice(microphone, device =>
    {
        var volume = device.EndpointVolume ?? throw new InvalidOperationException("Microphone volume control is unavailable.");
        if (set) volume.Mute = muted;
        return new { id = device.Id, name = device.FriendlyName, isUsb = device.IsUsb, isMuted = volume.Mute };
    });
    Console.WriteLine(JsonSerializer.Serialize(result));
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}
