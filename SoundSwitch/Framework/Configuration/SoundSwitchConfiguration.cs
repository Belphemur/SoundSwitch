/********************************************************************
 * Copyright (C) 2015-2017 Antoine Aflalo
 *
 * This program is free software; you can redistribute it and/or
 * modify it under the terms of the GNU General Public License
 * as published by the Free Software Foundation; either version 2
 * of the License, or (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 ********************************************************************/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

using SoundSwitch.Audio.Manager.Interop.Enum;

using Newtonsoft.Json;

using Serilog;

using SoundSwitch.Audio.Manager;
using SoundSwitch.Common.Framework.Audio.Device;
using SoundSwitch.Framework.Banner;
using SoundSwitch.Framework.Banner.BannerDisplayInfo;
using SoundSwitch.Framework.Banner.BannerPosition;
using SoundSwitch.Framework.Banner.BannerPosition.Position;
using SoundSwitch.Framework.Banner.MicrophoneMute;
using SoundSwitch.Framework.Banner.MicrophoneMute.Type;
using SoundSwitch.Framework.DeviceCyclerManager;
using SoundSwitch.Framework.NotificationManager;
using SoundSwitch.Framework.Profile;
using SoundSwitch.Framework.Profile.Trigger;
using SoundSwitch.Framework.Theme;
using SoundSwitch.Framework.TrayIcon.IconChanger;
using SoundSwitch.Framework.TrayIcon.IconDoubleClick;
using SoundSwitch.Framework.TrayIcon.TooltipInfoManager;
using SoundSwitch.Framework.Updater;
using SoundSwitch.Framework.Updater.Remind;
using SoundSwitch.Framework.WinApi.Keyboard;
using SoundSwitch.Localization.Factory;
using SoundSwitch.Model;

namespace SoundSwitch.Framework.Configuration;

public class SoundSwitchConfiguration : ISoundSwitchConfiguration
{
    // Basic Settings
    public bool FirstRun { get; set; } = true;
    public IconChanger SwitchIcon { get; set; } = IconChanger.None;
    public IconDoubleClick IconDoubleClick { get; set; } = IconDoubleClick.SwitchPlaybackDevice;

    // Audio Settings
    public bool ChangeCommunications { get; set; } = true;
    public bool SwitchForegroundProgram { get; set; }

    /// <summary>
    /// Is keep volume enabled
    /// </summary>
    public bool KeepVolumeEnabled { get; set; } = false;

    /// <summary>
    /// Is the quick menu showed when using a hotkey
    /// </summary>
    public bool QuickMenuEnabled { get; set; } = false;
    public TooltipInfoType TooltipInfo { get; set; } = TooltipInfoType.Playback;
    public DeviceCyclerType CyclerType { get; set; } = DeviceCyclerType.Available;

    // Update Settings
    public uint UpdateCheckInterval { get; set; } = 3600 * 24; // 24 hours
    public UpdateMode UpdateMode { get; set; } = UpdateMode.Notify;
    public bool IncludeBetaVersions { get; set; } = false;

    /// <summary>
    /// Is telemetry enabled
    /// </summary>
    public bool Telemetry { get; set; } = true;

    // Language Settings
    public Language Language { get; set; } = new LanguageFactory().GetWindowsLanguage();

    // Appearance Settings
    /// <summary>
    /// Which theme the application follows: the Windows app mode, or forced light/dark.
    /// </summary>
    public ThemeMode ThemeMode { get; set; } = ThemeMode.System;

    // Notification Settings
    public bool NotificationAdvancedMode { get; set; }
    public NotificationType SwitchDeviceNotification { get; set; } = NotificationType.BannerNotification;
    public NotificationType SwitchProfileNotification { get; set; } = NotificationType.NoNotification;
    public NotificationType MicrophoneMuteNotification { get; set; } = NotificationType.NoNotification;
    public BannerPosition BannerPosition { get; set; } = BannerPosition.TopLeft;
    public Point CustomBannerPosition { get; set; } = Point.Empty;
    public bool HasCustomBannerPosition { get; set; }
    public MicrophoneMute MicrophoneMuteBanner { get; set; } = MicrophoneMute.Persistent;
    public MicrophoneMute MicrophoneUnmuteBanner { get; set; } = MicrophoneMute.None;
    public string CustomNotificationFilePath { get; set; }
    public TimeSpan BannerOnScreenTime { get; set; } = TimeSpan.FromSeconds(3);
    public int BannerOpacityPercentage { get; set; } = 100;
    public int MaxNumberNotification { get; set; } = 5;
    public bool NotifyUsingPrimaryScreen { get; set; }
    public string BannerMonitorDeviceName { get; set; }
    public int BannerBackgroundArgb { get; set; } = Color.Black.ToArgb();
    public int BannerScalePercentage { get; set; } = 100;
    public BannerStyle BannerStyle { get; set; } = BannerStyle.Normal;
    public BannerDisplayInfo BannerDisplayInfo { get; set; } = BannerDisplayInfo.FullDisplay;

    [Obsolete("Replaced by " + nameof(MicrophoneMutePersistent))]
    public bool PersistentMuteNotification { get; set; }

    // Profile Settings
    public HashSet<Profile.Profile> Profiles { get; set; } = new();
    public HashSet<string> SelectedPlaybackDeviceListId { get; } = new();
    public HashSet<string> SelectedRecordingDeviceListId { get; } = new();
    public HashSet<DeviceInfo> SelectedDevices { get; set; } = new();
    public HotKey PlaybackHotKey { get; set; } = new(Keys.F11, HotKey.ModifierKeys.Alt | HotKey.ModifierKeys.Control);
    public HotKey RecordingHotKey { get; set; } = new(Keys.F7, HotKey.ModifierKeys.Alt | HotKey.ModifierKeys.Control);
    public HotKey MuteRecordingHotKey { get; set; } = new(Keys.M, HotKey.ModifierKeys.Control | HotKey.ModifierKeys.Alt);

    /// <summary>
    /// Recording endpoint controlled by the global mute action. Null uses the Windows default input.
    /// The full device snapshot is persisted because endpoint ids change after driver updates and
    /// re-enumeration; it lets the device be matched by stable path or unique name.
    /// </summary>
    public DeviceInfo MuteRecordingDevice { get; set; }

    public bool LimitMuteBannersToTarget { get; set; } = true;

    /// <summary>
    ///     The mute action applies to every active capture endpoint instead of the configured
    ///     target or the Windows default input. The stored <see cref="MuteRecordingDevice" /> is
    ///     kept dormant while this is set, so switching back restores the single-device selection.
    /// </summary>
    public bool MuteAllMicrophones { get; set; }

    /// <inheritdoc />
    public HashSet<Model.AppSoundRule> AppSoundRules { get; set; } = new();

    /// <inheritdoc />
    public Model.AssignmentLedgerCollection AssignmentLedger { get; set; } = new();

    [Obsolete("Feature has been removed")]
    public bool AutoAddNewConnectedDevices { get; set; } = false;
    
    public DateTime LastDonationNagTime { get; set; }

    [JsonIgnore]
    public TimeSpan TimeBetweenDonateNag { get; set; } = TimeSpan.FromDays(90);

    [Obsolete]
    public bool KeepSystrayIcon { get; set; }

    
    [Obsolete]
    public HashSet<ProfileSetting> ProfileSettings { get; set; } = new();

    public ReleasePostponed Postponed { get; set; }

    /// <summary>
    /// Fields of the config that got migrated
    /// </summary>
    public HashSet<string> MigratedFields { get; } = new();

    public Guid UniqueInstallationId { get; set; } = Guid.NewGuid();

    // Needed by Interface
    [JsonIgnore]
    public string FileLocation { get; set; }

    /// <summary>
    /// Migrate configuration to a new schema
    /// <summary>
    /// Apply schema migrations to the persisted configuration and record which migrations were performed.
    /// </summary>
    /// <returns>`true` if any migration changes were applied, `false` otherwise.</returns>
    public bool Migrate()
    {
        var migrated = false;

        if (!Enum.IsDefined(BannerStyle))
        {
            BannerStyle = BannerStyle.Normal;
            migrated = true;
        }

        if (SelectedPlaybackDeviceListId.Count > 0)
        {
            SelectedDevices.UnionWith(
                SelectedPlaybackDeviceListId.Select((s => new DeviceInfo("", s, EDataFlow.eRender, false, DateTime.UtcNow))));
            SelectedPlaybackDeviceListId.Clear();
            migrated = true;
        }

        if (SelectedRecordingDeviceListId.Count > 0)
        {
            SelectedDevices.UnionWith(
                SelectedRecordingDeviceListId.Select((s => new DeviceInfo("", s, EDataFlow.eCapture, false, DateTime.UtcNow))));
            SelectedRecordingDeviceListId.Clear();
            migrated = true;
        }

        migrated |= Model.AppSoundRuleMigrator.Migrate(AppSoundRules);

        if (SwitchDeviceNotification == NotificationType.ToastNotification)
        {
            SwitchDeviceNotification = NotificationType.BannerNotification;
            migrated = true;
        }

        if (SwitchDeviceNotification == NotificationType.CustomNotification)
        {
            SwitchDeviceNotification = NotificationType.SoundNotification;
            migrated = true;
        }

        if (!MigratedFields.Contains("SplitNotificationSettings"))
        {
            // Legacy configurations had a single notification type; initialize the split settings from it.
            var wasLegacySplitSettings = !NotificationAdvancedMode
                                         && SwitchProfileNotification == NotificationType.NoNotification
                                         && MicrophoneMuteNotification == NotificationType.NoNotification;
            if (wasLegacySplitSettings)
            {
                SwitchProfileNotification = SwitchDeviceNotification;
                MicrophoneMuteNotification = SwitchDeviceNotification;
                migrated = true;
            }

            MigratedFields.Add("SplitNotificationSettings");
            migrated = true;
        }
#pragma warning disable 612
#pragma warning disable CS0618 // Type or member is obsolete
        if (!PersistentMuteNotification && !MigratedFields.Contains(nameof(PersistentMuteNotification)))
        {
            MicrophoneMuteBanner = MicrophoneMute.None;
            MigratedFields.Add(nameof(PersistentMuteNotification));
            migrated = true;
        }
        if (!MigratedFields.Contains(nameof(KeepSystrayIcon)))
        {
            SwitchIcon = KeepSystrayIcon ? IconChanger.None : IconChanger.Always;
            MigratedFields.Add(nameof(KeepSystrayIcon));
            migrated = true;
        }

        if (!MigratedFields.Contains(nameof(ProfileSettings) + "_final"))
        {
            Profiles = ProfileSettings
                .Select(setting =>
                {
                    var profile = new Profile.Profile
                    {
                        AlsoSwitchDefaultDevice = setting.AlsoSwitchDefaultDevice,
                        Communication = null,
                        Playback = setting.Playback,
                        Name = setting.ProfileName,
                        Recording = setting.Recording
                    };
                    if (setting.HotKey != null)
                    {
                        profile.Triggers.Add(new Trigger(TriggerFactory.Enum.HotKey)
                        {
                            HotKey = setting.HotKey
                        });
                    }

                    if (!string.IsNullOrEmpty(setting.ApplicationPath))
                    {
                        profile.Triggers.Add(new Trigger(TriggerFactory.Enum.Process)
                        {
                            ApplicationPath = setting.ApplicationPath
                        });
                    }

                    return profile;
                })
                .ToHashSet();
            MigratedFields.Add(nameof(ProfileSettings) + "_final");
            migrated = true;
        }

        if (!MigratedFields.Contains(nameof(LastDonationNagTime)))
        {
            LastDonationNagTime = DateTime.UtcNow - TimeSpan.FromDays(10);
            MigratedFields.Add(nameof(LastDonationNagTime));
            migrated = true;
        }

        if (!MigratedFields.Contains($"{nameof(SwitchForegroundProgram)}_force_off"))
        {
            SwitchForegroundProgram = false;
            MigratedFields.Add($"{nameof(SwitchForegroundProgram)}_force_off");
            migrated = true;
        }

        if (!MigratedFields.Contains("CleanupSelectedDevices"))
        {
            SelectedDevices = SelectedDevices.DistinctBy(info => info.NameClean).ToHashSet();
            MigratedFields.Add("CleanupSelectedDevices");
            migrated = true;
        }

        if (!MigratedFields.Contains("CleanupProfilesForeground"))
        {
            foreach (var profile in Profiles)
            {
                profile.SwitchForegroundApp = false;
            }

            MigratedFields.Add("CleanupProfilesForeground");
            migrated = true;
        }

        if (!MigratedFields.Contains(nameof(HasCustomBannerPosition)))
        {
            // Configurations from before the flag existed only stored the point, so a non-empty
            // one is a placement the user chose. Deriving the flag from it keeps their custom
            // position instead of dropping them back to the centre of the screen.
            if (!CustomBannerPosition.IsEmpty)
            {
                HasCustomBannerPosition = true;
            }

            MigratedFields.Add(nameof(HasCustomBannerPosition));
            migrated = true;
        }

        if (Environment.OSVersion.Version.Major < 10 && !MigratedFields.Contains("ProfileWin7"))
        {
            Profiles = Profiles.Select(profile =>
                {
                    profile.SwitchForegroundApp = false;
                    return profile;
                })
                .ToHashSet();
            MigratedFields.Add("ProfileWin7");
            migrated = true;
        }

        var switchForegroundFix = $"{nameof(SwitchForegroundProgram)}_fix";
        if (!MigratedFields.Contains(switchForegroundFix) && (SwitchForegroundProgram || Profiles.Any(profile => profile.SwitchForegroundApp)))
        {
            AudioSwitcher.Instance.ResetProcessDeviceConfiguration();
            MigratedFields.Add(switchForegroundFix);
            migrated = true;
        }

        return migrated;
#pragma warning restore 612
#pragma warning restore CS0618 // Type or member is obsolete
    }

    public void Save()
    {
        Log.Debug("Saving configuration {configuration}", this);
        ConfigurationManager.SaveConfiguration(this);
    }

    public override string ToString()
    {
        return $"{GetType().Name}({FileLocation})";
    }
}
