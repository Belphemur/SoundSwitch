#nullable enable
using MessagePack;

using SoundSwitch.IPC.Pipe.Messages.GetActiveDevices;
using SoundSwitch.IPC.Pipe.Messages.GetProfileList;
using SoundSwitch.IPC.Pipe.Messages.GetSwitchableDevices;
using SoundSwitch.IPC.Pipe.Messages.Microphone;
using SoundSwitch.IPC.Pipe.Messages.Mute;
using SoundSwitch.IPC.Pipe.Messages.OpenSettings;
using SoundSwitch.IPC.Pipe.Messages.TriggerProfile;
using SoundSwitch.IPC.Pipe.Messages.TriggerSwitch;

namespace SoundSwitch.IPC.Pipe.Messages;

[MessagePackObject]
[UnionTag<OpenSettingsRequest>(0)]
[UnionTag<OpenSettingsResponse>(1)]
[UnionTag<TriggerProfileRequest>(2)]
[UnionTag<TriggerSwitchRequest>(3)]
[UnionTag<GetProfileListRequest>(4)]
[UnionTag<TriggerProfileResponse>(5)]
[UnionTag<TriggerSwitchResponse>(6)]
[UnionTag<GetProfileListResponse>(7)]
[UnionTag<MuteRequest>(8)]
[UnionTag<MicrophoneStateResponse>(9)]
[UnionTag<MicrophoneStateRequest>(10)]
[UnionTag<GetActiveDevicesRequest>(11)]
[UnionTag<GetActiveDevicesResponse>(12)]
[UnionTag<GetSwitchableDevicesRequest>(13)]
[UnionTag<GetSwitchableDevicesResponse>(14)]
[UnionTag<ErrorResponse>(15)]
public interface IPipeMessage
{
}
