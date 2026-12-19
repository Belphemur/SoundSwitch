/********************************************************************
 * Copyright (C) 2015 Jeroen Pelgrims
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

#pragma warning disable CS8632
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

using Serilog;

using SoundSwitch.Audio.Manager;
using SoundSwitch.Audio.Manager.Interop.Enum;
using SoundSwitch.Framework;
using SoundSwitch.Framework.Audio;
using SoundSwitch.Framework.Configuration;
using SoundSwitch.Framework.Profile.UI;
using SoundSwitch.Framework.TrayIcon.IconChanger;
using SoundSwitch.Framework.TrayIcon.IconChanger.Changer;
using SoundSwitch.Framework.TrayIcon.IconDoubleClick;
using SoundSwitch.Framework.TrayIcon.TooltipInfoManager;
using SoundSwitch.Framework.Updater;
using SoundSwitch.Framework.Telemetry;
using SoundSwitch.Framework.Updater.Releases;
using SoundSwitch.Framework.Updater.Remind;
using SoundSwitch.Framework.WinApi;
using SoundSwitch.Localization;
using SoundSwitch.Localization.Factory;
using SoundSwitch.Model;
using SoundSwitch.Properties;
using SoundSwitch.UI.Forms;
using SoundSwitch.UI.Menu.Util;
using SoundSwitch.Util;

using TimerForm = System.Windows.Forms.Timer;

namespace SoundSwitch.UI.Component;

public sealed class TrayIcon : IDisposable
{
    private static readonly Bitmap ResourceUpdateBitmap = Resources.Update;
    private static readonly Bitmap ResourceSettingsSmallBitmap = Resources.SettingsSmall;
    private static readonly Bitmap ResourcePlaybackDevicesBitmap = Resources.PlaybackDevices;
    private static readonly Bitmap ResourceMixerBitmap = Resources.Mixer;
    private static readonly Bitmap ResourceGitHubHelpBitmap = Resources.GitHubMark16;
    private static readonly Bitmap ResourceDiscordCommunityBitmap = Resources.DiscordMarkBlue16;
    private static readonly Bitmap ResourceDonateBitmap = Resources.Heart16;
    private static readonly Bitmap ResourceExitBitmap = Resources.exit;
    private static readonly Icon ResourceUpdateIconBitmap = Resources.UpdateIcon;
    private static readonly Icon SoundSwitchLogoIcon = Resources.Switch_SoundWave;

    private readonly ContextMenuStrip _selectionMenu = new();
    private readonly ContextMenuStrip _settingsMenu = new();
    private readonly PostponeService _postponeService = new();

    private readonly SynchronizationContext _context =
        SynchronizationContext.Current ?? new SynchronizationContext();

    public NotifyIcon NotifyIcon { get; } = new()
    {
        Visible = true,
        Text = Application.ProductName
    };

    private readonly TooltipInfoManager _tooltipInfoManager;
    private readonly ProfileTrayIconBuilder _profileTrayIconBuilder;
    private readonly TooltipInfoFactory _tooltipInfoFactory;
    private readonly IDeviceService _deviceService;
    private readonly IAppSettings _appSettings;
    private readonly INotificationSettings _notificationSettings;
    private readonly IAppInfrastructure _infrastructure;
    private readonly IconDoubleClickFactory _iconDoubleClickFactory;

    private ToolStripMenuItem _updateMenuItem;
    private TimerForm _animationTimer;
    private SettingsForm _settingsForm;
    private readonly Lazy<UpdateDownloadForm> _updateDownloadForm;
    private readonly MethodInfo? _showContextMenu;

    private bool _inDoubleClick;
    private DateTime _lastClick;
    private readonly TimerForm _clickTimer;
    private const int ClickDetectionIntervalMs = 250;

    public TrayIcon(IDeviceService deviceService, IAppSettings appSettings, INotificationSettings notificationSettings, IAppInfrastructure infrastructure)
    {
        _deviceService = deviceService;
        _appSettings = appSettings;
        _notificationSettings = notificationSettings;
        _infrastructure = infrastructure;
        _clickTimer = new TimerForm { Interval = ClickDetectionIntervalMs };
        _clickTimer.Tick += NotifyIcon_MouseClick;

        _updateDownloadForm = new Lazy<UpdateDownloadForm>(() =>
        {
            UpdateDownloadForm form = null;
            _context.Send(_ => { form = UpdateDownloadForm.Factory(_appSettings); }, null);
            return form;
        });
        //Localization
        var rightToLeft = new LanguageFactory().Get(_appSettings.Language).IsRightToLeft ? RightToLeft.Yes : RightToLeft.No;
        _selectionMenu.RightToLeft = rightToLeft;
        _settingsMenu.RightToLeft = rightToLeft;

        UpdateIcon();
        _showContextMenu = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        // One tooltip factory per process, owned by the tray icon: constructing it builds
        // the tooltip implementations, each subscribing to DefaultDeviceChanged and to
        // endpoint volume notifications. Sharing it with Settings keeps that lifecycle
        // bounded exactly as the pre-refactor static list was (review finding: a factory
        // per Settings open leaked one set of subscriptions per open).
        _tooltipInfoFactory = new TooltipInfoFactory(_deviceService);
        _tooltipInfoManager = new TooltipInfoManager(NotifyIcon, _tooltipInfoFactory);
        // Pass the infrastructure façade itself, not its ProfileManager: the manager's DI
        // factory resolves this tray icon (ShowError), so dereferencing it here would
        // re-enter Lazy<ProfileManager> mid-construction. The builder resolves it lazily
        // when the menu is built, after the bootstrapper constructed both.
        _profileTrayIconBuilder = new ProfileTrayIconBuilder(_infrastructure);
        _iconDoubleClickFactory = new IconDoubleClickFactory(_deviceService, _infrastructure);

        SetUpdateMenuItem(AppConfigs.Configuration.UpdateMode);
        NotifyIcon.ContextMenuStrip = _settingsMenu;

        PopulateSettingsMenu();

        _selectionMenu.Items.Add(TrayIconStrings.noDevicesSelected, ResourceSettingsSmallBitmap, (sender, e) => ShowSettings());
        NotifyIcon.MouseDown += NotifyIcon_MouseDown;

        SetEventHandlers();
        _tooltipInfoManager.SetIconText();
    }

    private void NotifyIcon_MouseDown(object sender, MouseEventArgs e)
    {
        Log.Debug("Click on systray icon: {times} {button}", e.Clicks, e.Button);

        if (e.Button != MouseButtons.Left) return;

        if (_appSettings.IconDoubleClick == IconDoubleClick.None)
        {
            _inDoubleClick = false;
            _clickTimer.Stop();
            NotifyIcon_MouseClick(sender, e);
            return;
        }

        if (_inDoubleClick)
        {
            var doubleClickMaxTime = TimeSpan.FromMilliseconds(ClickDetectionIntervalMs);
            _inDoubleClick = false;

            // If double click is valid, respond
            if (DateTime.Now - _lastClick < doubleClickMaxTime)
            {
                _clickTimer.Stop();
                NotifyIcon_MouseDoubleClick();
            }

            return;
        }

        // Double click was invalid, restart
        _clickTimer.Stop();
        _clickTimer.Start();
        _lastClick = DateTime.Now;
        _inDoubleClick = true;
    }

    private void NotifyIcon_MouseDoubleClick()
    {
        _iconDoubleClickFactory.ExecuteAction(_appSettings.IconDoubleClick, this);
    }

    private void NotifyIcon_MouseClick(object sender, EventArgs e)
    {
        // Clear double click watcher and timer
        _inDoubleClick = false;
        _clickTimer.Stop();

        if (_updateMenuItem.Tag != null && !_postponeService.ShouldPostpone((AppRelease)_updateMenuItem.Tag))
        {
            OnUpdateClick(sender, e);
            return;
        }

        UpdateDeviceSelectionList();
        NotifyIcon.ContextMenuStrip = _selectionMenu;
        _showContextMenu.Invoke(NotifyIcon, null);

        NotifyIcon.ContextMenuStrip = _settingsMenu;
    }


    private void SetUpdateMenuItem(UpdateMode mode)
    {
        _updateMenuItem = new ToolStripMenuItem(mode == UpdateMode.Never ? TrayIconStrings.forceCheckForUpdate : TrayIconStrings.noUpdate, ResourceUpdateBitmap, OnUpdateClick);
    }

    public void Dispose()
    {
        _selectionMenu.Dispose();
        _settingsMenu.Dispose();
        NotifyIcon.Icon?.Dispose();

        NotifyIcon.Dispose();
        _updateMenuItem.Dispose();
        if (_updateDownloadForm.IsValueCreated)
            _updateDownloadForm.Value.Dispose();
    }

    public void ReplaceIcon(Icon newIcon)
    {
        var oldIcon = NotifyIcon.Icon;
        _context.Send(icon => { NotifyIcon.Icon = (Icon)icon; }, (Icon)newIcon.Clone());
        try
        {
            oldIcon?.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void UpdateIcon()
    {
        new IconChangerFactory(_deviceService).Get(AppConfigs.Configuration.SwitchIcon).ChangeIcon(this);
    }

    private void PopulateSettingsMenu()
    {
        var applicationDirectory = Path.GetDirectoryName(ApplicationPath.Executable);
        Debug.Assert(applicationDirectory != null, "applicationDirectory != null");
        _settingsMenu.Items.Clear();
        _settingsMenu.Items.Add(Application.ProductName + ' ' + AssemblyUtils.GetReleaseState() + " (" + Application.ProductVersion + ")", SoundSwitchLogoIcon.ToBitmap(),
            (sender, e) => About.Factory(_appSettings).Show());
        _settingsMenu.Items.Add(_updateMenuItem);
        _settingsMenu.Items.Add(new ToolStripSeparator());
        _settingsMenu.Items.Add(TrayIconStrings.playbackDevices, ResourcePlaybackDevicesBitmap,
            (sender, e) => { Process.Start(new ProcessStartInfo("control", "mmsys.cpl sounds")); });
        _settingsMenu.Items.Add(TrayIconStrings.volumeMixer, ResourceMixerBitmap,
            (sender, e) => { Process.Start(new ProcessStartInfo("sndvol.exe")); });
        _settingsMenu.Items.Add(SettingsStrings.resetAudioDevices, Resources.resetAudioDevice.ToBitmap(),
            (sender, e) => { AudioSwitcher.Instance.ResetProcessDeviceConfiguration(); });
        _settingsMenu.Items.Add(TrayIconStrings.settings, ResourceSettingsSmallBitmap,
            (sender, e) => ShowSettings());
        _settingsMenu.Items.Add(new ToolStripSeparator());
        _settingsMenu.Items.Add(TrayIconStrings.help, ResourceGitHubHelpBitmap,
            SettingsForm.GitHubHelpLink_LinkClicked);
        _settingsMenu.Items.Add(TrayIconStrings.community, ResourceDiscordCommunityBitmap,
            SettingsForm.DiscordCommunityLink_LinkClicked);
        _settingsMenu.Items.Add(TrayIconStrings.donate, ResourceDonateBitmap,
            SettingsForm.DonateLink_LinkClicked);
        _settingsMenu.Items.Add(new ToolStripSeparator());
        _settingsMenu.Items.Add(TrayIconStrings.quit, ResourceExitBitmap, (sender, e) => Application.Exit());

        RoundedCorner.RoundCorner(_settingsMenu.Handle, RoundedCorner.DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND);
    }

    private void OnUpdateClick(object sender, EventArgs eventArgs)
    {
        if (_updateMenuItem.Tag == null)
        {
            _appSettings.CheckForUpdate(UpdateCheckTrigger.Manual);
            return;
        }

        if (_updateDownloadForm.Value.Visible)
        {
            _updateDownloadForm.Value.Focus();
            return;
        }

        StopAnimationIconUpdate();
        NotifyIcon.BalloonTipClicked -= OnUpdateClick;
        _context.Send(_ => { _updateDownloadForm.Value.DownloadRelease((AppRelease)_updateMenuItem.Tag); }, null);
    }

    private void SetEventHandlers()
    {
        _infrastructure.ErrorTriggered += (sender, @event) =>
        {
            if (@event.Exception is NoDevicesException)
                ShowNoDevices();
            else
            {
                Log.Warning(@event.Exception, "Exception managed");
                ShowError(@event.Exception.Message, @event.Exception.GetType().Name);
            }
        };
        _deviceService.DefaultDeviceChanged += (sender, audioChangeEvent) =>
        {
            var iconChanger = new IconChangerFactory(_deviceService).Get(AppConfigs.Configuration.SwitchIcon);
            if (iconChanger is IconChangerMuteState)
            {
                // The mute-state type keys off the tracked microphone's state, not the default
                // device: the device-driven overload is a no-op for it. Re-read the live state
                // when the default communication microphone changed so a device swap repaints.
                if (audioChangeEvent.Device.Type == EDataFlow.eCapture && audioChangeEvent.Role == ERole.eCommunications)
                    QueueMuteStateIconUpdate();
                return;
            }

            iconChanger.ChangeIcon(this, audioChangeEvent.Device, (ERole)audioChangeEvent.Role);
        };
        _deviceService.DefaultMicMuteChanged += (sender, args) =>
        {
            if (AppConfigs.Configuration.SwitchIcon != IconChanger.MuteState)
                return;

            // Mute events are raised from thread-pool tasks (DeviceFullInfo fires them
            // via Task.Run), so rapid toggles can be handled out of order.
            QueueMuteStateIconUpdate();
        };
        _deviceService.MuteTargetChanged += (sender, args) =>
        {
            if (AppConfigs.Configuration.SwitchIcon != IconChanger.MuteState)
                return;

            // The tracked microphone changed (configured target edited, or a device
            // arrival/removal re-resolved it, possibly on a worker thread).
            QueueMuteStateIconUpdate();
        };
        _appSettings.NewVersionReleased += (sender, @event) =>
        {
            switch (@event.UpdateMode)
            {
                case UpdateMode.Never:
                    TelemetryService.TrackUpdateAvailable(UpdateMode.Never);
                    _context.Send(_ => _updateDownloadForm.Value.DownloadRelease(@event.AppRelease), null);
                    break;
                case UpdateMode.Notify:
                    TelemetryService.TrackUpdateAvailable(UpdateMode.Notify);
                    _context.Send(_ => { NewReleaseAvailable(sender, @event); }, null);
                    break;
            }
        };
        _appSettings.UpdateModeChanged += (_, mode) =>
        {
            SetUpdateMenuItem(mode);
            PopulateSettingsMenu();
        };
        WindowsAPIAdapter.SystemThemeChanged += (_, _) =>
        {
            if (AppConfigs.Configuration.SwitchIcon is IconChanger.ThemeBased or IconChanger.MuteState)
            {
                UpdateIcon();
            }
        };
        NotifyIcon.MouseMove += (sender, args) => { _tooltipInfoManager.SetIconText(); };
    }

    /// <summary>
    /// Queues a mute-state icon repaint. The live mute state is re-read on the UI thread
    /// together with the paint, and the icon mode is re-checked there: whatever order the
    /// triggering events arrive in (thread-pool mute callbacks, resume workers, settings
    /// edits) and whatever the user does while they are in flight, the last queued update
    /// always paints the tracked microphone's current state for the selected icon mode.
    /// </summary>
    private void QueueMuteStateIconUpdate()
    {
        _context.Post(_ =>
        {
            if (AppConfigs.Configuration.SwitchIcon != IconChanger.MuteState)
                return;

            new IconChangerFactory(_deviceService).Get(AppConfigs.Configuration.SwitchIcon).ChangeIcon(this);
        }, null);
    }

    private void NewReleaseAvailable(object sender, UpdateChecker.NewReleaseEvent newReleaseEvent)
    {
        _updateMenuItem.Text = string.Format(TrayIconStrings.updateAvailable, newReleaseEvent.AppRelease.ReleaseVersion);
        if (_postponeService.ShouldPostpone(newReleaseEvent.AppRelease))
        {
            Log.Information("Release {release} has been postponed", newReleaseEvent.AppRelease);
            return;
        }

        _updateMenuItem.Tag = newReleaseEvent.AppRelease;
        StartAnimationIconUpdate();
        NotifyIcon.BalloonTipClicked += OnUpdateClick;
        NotifyIcon.ShowBalloonTip(3000, string.Format(TrayIconStrings.versionAvailable, newReleaseEvent.AppRelease.ReleaseVersion), newReleaseEvent.AppRelease.Name + '\n' + TrayIconStrings.clickToUpdate,
            ToolTipIcon.Info);
    }

    /// <summary>
    /// Make the icon flicker between default Icon and Update icon
    /// Used to notify the user of an update
    /// </summary>
    private void StartAnimationIconUpdate()
    {
        if (_animationTimer == null)
        {
            _animationTimer = new TimerForm() { Interval = 1000 };
            var tick = 0;
            _animationTimer.Tick += (sender, args) =>
            {
                ReplaceIcon(tick == 0
                    ? SoundSwitchLogoIcon
                    : ResourceUpdateIconBitmap);
                tick = ++tick % 2;
            };
        }

        _animationTimer.Start();
    }

    /// <summary>
    /// Stop the animation of the Icon and reset the icon
    /// </summary>
    private void StopAnimationIconUpdate()
    {
        if (_animationTimer == null)
            return;

        _animationTimer.Stop();
        UpdateIcon();
    }

    public void ShowSettings()
    {
        _context.Send(state =>
        {
            if (_settingsForm != null)
                _settingsForm.BringToFront();
            else
            {
                _settingsForm = SettingsForm.Factory(_deviceService, _appSettings, _notificationSettings, _infrastructure, _tooltipInfoFactory);
                _settingsForm.FormClosed += (object sender, FormClosedEventArgs e) =>
                    _settingsForm = null;
                _settingsForm.Show();
            }
        }, null);
    }

    /// <summary>
    ///     Sets the names of devices that show up in the menu
    /// </summary>
    public void UpdateDeviceSelectionList()
    {
        Log.Information("Set tray icon menu devices");
        _selectionMenu.Items.Clear();
        var playbackDevices = _deviceService.AvailablePlaybackDevices.ToArray();
        var recordingDevices = _deviceService.AvailableRecordingDevices.ToArray();
        var profiles = _profileTrayIconBuilder.GetMenuItems().ToArray();

        if (profiles.Length > 0)
        {
            _selectionMenu.Items.AddRange(profiles);
            _selectionMenu.Items.Add(new ToolStripSeparator());
        }

        if (playbackDevices.Length < 0 &&
            recordingDevices.Length < 0)
        {
            Log.Information("Device list empty");
            return;
        }

        using var defaultPlayback = AudioSwitcher.Instance.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eConsole);
        _selectionMenu.Items.AddRange(playbackDevices.Select(info => new ToolStripDeviceItem(DeviceClicked, info, info.Id == defaultPlayback?.Id)).ToArray());

        if (recordingDevices.Length > 0)
        {
            using var defaultRecording = AudioSwitcher.Instance.GetDefaultAudioEndpoint(EDataFlow.eCapture, ERole.eConsole);

            _selectionMenu.Items.Add(new ToolStripSeparator());
            _selectionMenu.Items.AddRange(recordingDevices.Select(info => new ToolStripDeviceItem(DeviceClicked, info, info.Id == defaultRecording?.Id)).ToArray());
        }

        RoundedCorner.RoundCorner(_selectionMenu.Handle, RoundedCorner.DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND);
    }

    private void DeviceClicked(object sender, EventArgs e)
    {
        try
        {
            var item = (ToolStripDeviceItem)sender;
            _deviceService.SetActiveDevice(item.AudioDevice);
        }
        catch (Exception)
        {
            // ignore
        }
    }

    /// <summary>
    /// Notification for when there are no devices configured
    /// </summary>
    public void ShowNoDevices()
    {
        Log.Warning("No devices available");
        NotifyIcon.ShowBalloonTip(3000,
            TrayIconStrings.configurationNeeded,
            TrayIconStrings.configurationNeededExplanation, ToolTipIcon.Warning);
    }

    /// <summary>
    /// Shows an error message
    /// </summary>
    /// <param name="errorMessage"></param>
    /// <param name="errorTitle"></param>
    public void ShowError(string errorMessage, string errorTitle)
    {
        NotifyIcon.ShowBalloonTip(3000,
            $"{Application.ProductName}: {errorTitle}",
            errorMessage, ToolTipIcon.Error);
    }
}
