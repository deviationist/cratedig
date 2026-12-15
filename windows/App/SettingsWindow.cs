// <copyright file="SettingsWindow.cs" company="Robert S.">
//           ▄▄▄▄     ▄▄▄▄     ▄▄▄▄
//     ▄▄▄▄▄▄█  █▄▄▄▄▄█  █▄▄▄▄▄█  █
//     █__ --█  █__ --█    ◄█  -  █
//     █▄▄▄▄▄█▄▄█▄▄▄▄▄█▄▄█▄▄█▄▄▄▄▄█
//   ┍━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━ ━━━━ ━  ━┉   ┉     ┉
//   │ Copyright (c) 2026 Robert S.
//   │
//   │ This program is free software: you can redistribute it and/or modify
//   │ it under the terms of the GNU Affero General Public License as published
//   │ by the Free Software Foundation, version 3.
//   │
//   │ This program is distributed in the hope that it will be useful,
//   │ but WITHOUT ANY WARRANTY; without even the implied warranty of
//   │ MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//   │ GNU Affero General Public License for more details.
//   │
//   │ You should have received a copy of the GNU Affero General Public License
//   │ along with this program.  If not, see https://www.gnu.org/licenses/.
//   │
//   │ This program is distributed with Additional Terms pursuant to Section 7
//   │ of the AGPLv3.  See the LICENSE file in the root directory of this
//   │ project for the complete terms and conditions.
//   │
//   │ https://slskd.org
//   │
//   ├╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌╌ ╌ ╌╌╌╌ ╌
//   │ SPDX-FileCopyrightText: 2026 Robert S.
//   │ SPDX-License-Identifier: AGPL-3.0-only
//   ╰───────────────────────────────────────────╶──── ─ ─── ─  ── ──┈  ┈
// </copyright>

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Cratedig.Desktop;
using Microsoft.Win32;

namespace Cratedig.Shell;

/// <summary>What Settings needs of the app around it.</summary>
/// <param name="Paths">The app's folders.</param>
/// <param name="Server">The server, to sign in with and to ask what it has.</param>
/// <param name="Known">Windows' folders, for the folder rules.</param>
/// <param name="Apply">The settings, saved: the server is started again with them.</param>
/// <param name="AccountChanged">The settings, once an account was signed in with here.</param>
/// <param name="AppearanceChanged">The appearance chosen: applied as it is chosen, not with Apply.</param>
/// <param name="KeepRunningChanged">Whether closing the window leaves the app running: applied as it is chosen too.</param>
/// <param name="OpenAdvanced">The server's own settings page, in the main window.</param>
/// <param name="LogOut">Asks, then forgets the account.</param>
/// <param name="CheckForUpdatesChanged">
///     Whether the app looks for a new version once a day: applied as it is chosen too. Null where this copy has no
///     updater (one not installed by Setup.exe), and then General has no Updates section.
/// </param>
internal sealed record SettingsHost(
    Paths Paths,
    ServerController Server,
    KnownFolders Known,
    Action<DesktopSettings> Apply,
    Action<DesktopSettings> AccountChanged,
    Action<string> AppearanceChanged,
    Action<bool> KeepRunningChanged,
    Action OpenAdvanced,
    Action LogOut,
    Action<bool>? CheckForUpdatesChanged = null);

/// <summary>
///     Settings (Ctrl+comma): the account, what is shared, where downloads go, conversion and the network, a tab each.
///     The same choices the first-run setup makes, and more, to change later; one set of changes across the tabs,
///     applied together. As the Mac's SettingsWindow.swift.
/// </summary>
internal sealed partial class SettingsWindow : Window
{
    /// <summary>The tab last open, to open again: Settings reopens where it was left.</summary>
    private static SettingsTab lastTab = SettingsTab.General;

    private readonly SettingsHost host;
    private readonly AccountSignIn account;
    private readonly TabControl tabs = new();
    private readonly Dictionary<SettingsTab, ScrollViewer> pages = [];
    private readonly Button applyButton;
    private readonly Button revertButton;
    private readonly TextBlock applyNote = Ui.Secondary("cratedig reconnects for a moment to apply this.");

    /// <summary>The settings as saved, tidied, and as the form has them.</summary>
    private DesktopSettings saved;
    private DesktopSettings draft;

    private bool changingAccount;
    private bool closed;
    private string? notice;
    private string? downloadsNotice;
    private string newRoom = string.Empty;

    /// <summary>The DJ players the server knows, for Conversion.</summary>
    private IReadOnlyList<ConversionProfile> profiles = [];

    /// <summary>The settings shown here that <c>slskd.yml</c> overrides, with the value the server has: keyed by setting.</summary>
    private Dictionary<string, string> overrides = [];

    public SettingsWindow(SettingsHost host, DesktopSettings settings)
    {
        this.host = host;
        saved = settings.Tidied(host.Paths.Downloads);
        draft = saved.Copy();
        changingAccount = !settings.HasAccount;

        account = new AccountSignIn(host.Server, host.Paths, settings) { Username = string.Empty };

        // signing in here is choosing to run the app without the setup's first screens; its sharing step still comes
        // when no folder is shared, since many people turn away a downloader who shares nothing
        account.SignedIn = signedIn =>
        {
            var kept = signedIn.Copy();
            var complete = kept.Shares.Count > 0;
            kept.SetupComplete = complete;
            Keep(kept);

            foreach (var each in new[] { saved, draft })
            {
                each.SoulseekUsername = kept.SoulseekUsername;
                each.SoulseekPassword = kept.SoulseekPassword;
                each.SetupComplete = complete;
            }

            changingAccount = false;
            account.Update(saved);
            this.host.AccountChanged(saved.Copy());
            Rebuild();
        };

        Title = "cratedig Settings";
        Width = 660;
        Height = 640;
        MinWidth = 600;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = AppIcon.Image;
        ShowInTaskbar = true;
        SettingsTheme.Dress(this);

        foreach (var tab in Enum.GetValues<SettingsTab>())
        {
            var page = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            pages[tab] = page;
            tabs.Items.Add(new TabItem { Header = tab.ToString(), Content = page, Tag = tab });
        }

        tabs.SelectionChanged += (sender, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, tabs) && tabs.SelectedItem is TabItem { Tag: SettingsTab tab })
            {
                lastTab = tab;
            }
        };

        // the bar that applies what changed, under every tab, since a change made on one is applied with those made
        // on the others
        revertButton = Ui.Button("Revert", Revert);
        applyButton = Ui.Button("Apply", Save);
        var bar = new Border
        {
            Padding = new Thickness(20, 12, 20, 14),
            Child = Ui.Ends(applyNote, Ui.Across(10, revertButton, applyButton)),
        };

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(tabs);
        Content = root;

        Rebuild();
        _ = AskServerAsync();
    }

    /// <summary>
    ///     What W6 puts in the Network tab: how the port stands with the router and the firewall. Asked each time the
    ///     tab is drawn; nothing is shown while it is not set, or where it gives nothing.
    /// </summary>
    public static Func<FrameworkElement?>? NetworkPanel { get; set; }

    /// <summary>The open tab, for the debug bridge.</summary>
    public SettingsTab Tab => tabs.SelectedItem is TabItem { Tag: SettingsTab tab } ? tab : SettingsTab.General;

    /// <summary>Whether the form differs from what is saved.</summary>
    public bool HasChanges => !draft.Tidied(host.Paths.Downloads).SameAs(saved);

    private bool MeasuresTempo => File.Exists(host.Paths.TempoTool);

    /// <summary>Where downloads go, as the form has it: the setting, not where the server writes this moment (a test's own folder would read as a change).</summary>
    private string Downloads => string.IsNullOrWhiteSpace(draft.DownloadsFolder) ? host.Paths.Downloads : draft.DownloadsFolder;

    private IntPtr Handle => new System.Windows.Interop.WindowInteropHelper(this).Handle;

    /// <summary>Opens on <paramref name="tab"/>, or the tab it was last left on, in front.</summary>
    public void ShowTab(SettingsTab? tab)
    {
        Select(tab ?? lastTab);
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    /// <summary>The Account tab with the choice of account open: sign in with another, or make one.</summary>
    public void ChangeAccount()
    {
        changingAccount = true;
        Rebuild();
        ShowTab(SettingsTab.Account);
    }

    private void Select(SettingsTab tab)
    {
        tabs.SelectedItem = tabs.Items.OfType<TabItem>().First(item => item.Tag is SettingsTab each && each == tab);
        lastTab = tab;
    }

    /// <summary>The players from the server, which keeps the list, and what it has now, to say where slskd.yml overrides a setting shown here.</summary>
    private async Task AskServerAsync()
    {
        try
        {
            var api = host.Server.Api;
            profiles = await api.ConversionProfilesAsync();
            if (await api.OptionsAsync() is { } options)
            {
                using var document = JsonDocument.Parse(options);
                overrides = saved.Overridden(document.RootElement);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            ShellLog.Write($"Settings could not read the server's options: {e.Message}");
        }

        if (!closed)
        {
            Rebuild();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        closed = true;
        base.OnClosed(e);
    }

    // ---- the form ----

    /// <summary>Something in the form changed that draws no differently: only the bar follows.</summary>
    private void Touched()
    {
        var changed = HasChanges;
        applyNote.Visibility = changed ? Visibility.Visible : Visibility.Hidden;
        applyButton.IsEnabled = changed;
        revertButton.IsEnabled = changed;
    }

    /// <summary>Draws every tab from the form as it is, each where it was scrolled to.</summary>
    private void Rebuild()
    {
        foreach (var (tab, page) in pages)
        {
            var offset = page.VerticalOffset;
            var content = tab switch
            {
                SettingsTab.General => General(),
                SettingsTab.Account => AccountTab(),
                SettingsTab.Sharing => Sharing(),
                SettingsTab.Downloads => DownloadsTab(),
                SettingsTab.Conversion => ConversionTab(),
                _ => Network(),
            };

            page.Content = new StackPanel { Children = { content }, MaxWidth = 720, Margin = new Thickness(20, 18, 20, 4) };
            if (offset > 0)
            {
                _ = Dispatcher.InvokeAsync(() => page.ScrollToVerticalOffset(offset), DispatcherPriority.Loaded);
            }
        }

        Touched();
    }

    private static StackPanel Page(params FrameworkElement?[] sections)
    {
        var page = new StackPanel();
        foreach (var section in sections.OfType<FrameworkElement>())
        {
            page.Children.Add(section);
        }

        return page;
    }

    private FrameworkElement? Overridden(string setting) => Ui.Override(overrides, setting);

    private void Save()
    {
        var next = draft.Tidied(host.Paths.Downloads);

        // what the app itself keeps in the file meanwhile is not taken back
        if (DesktopSettings.Load(host.Paths.SettingsFile) is { } onDisk)
        {
            next.TrayNoticeShown |= onDisk.TrayNoticeShown;
            next.SkippedVersion = onDisk.SkippedVersion;
            next.LastUpdateCheck = onDisk.LastUpdateCheck;
        }

        if (!Keep(next))
        {
            return;
        }

        saved = next;
        draft = saved.Copy();
        account.Update(saved);
        notice = null;
        downloadsNotice = null;
        Rebuild();
        host.Apply(saved.Copy());

        // what the new server has, once it answers
        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(6));
            await AskServerAsync();
        });
    }

    private bool Keep(DesktopSettings settings)
    {
        try
        {
            settings.Save(host.Paths.SettingsFile);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dialogs.Tell(Handle, "cratedig could not keep your settings", e.Message);
            return false;
        }
    }

    private void Revert()
    {
        draft = saved.Copy();
        newRoom = string.Empty;
        notice = null;
        downloadsNotice = null;
        Rebuild();
    }

    // ---- General ----

    private FrameworkElement General()
    {
        FrameworkElement KeepRow(string title, int? days, Action<int?> changed)
            => Ui.Row(title, Ui.Choice(DesktopSettings.KeepDays.Select(each => (SettingsWords.Keep(each), each)), days, value =>
            {
                changed(value);
                Touched();
            }));

        return Page(
            Ui.Section(
                "Appearance",
                Ui.Radios(
                    "cratedig-appearance",
                    [("Same as Windows", "system"), ("Light", "light"), ("Dark", "dark")],
                    saved.AppearanceChosen,
                    appearance =>
                    {
                        // applied as it is chosen, not with Apply: it changes how the app looks, and nothing the
                        // server does
                        saved.Appearance = appearance;
                        draft.Appearance = appearance;
                        host.AppearanceChanged(appearance);
                    })),

            // what closing the window does: the app stays in the notification area, or quits
            Ui.Section(
                "Window",
                Ui.Check("Keep running in the notification area when the window is closed", saved.KeepRunning, on =>
                {
                    // applied as it is chosen, as the appearance is: it is about the app's window, and nothing the
                    // server does
                    saved.KeepRunning = on;
                    draft.KeepRunning = on;
                    host.KeepRunningChanged(on);
                }),
                Ui.Explanation("Downloads, uploads and watched searches carry on while the window is closed. Turned off, closing the window quits cratedig.")),

            // whether the app looks for a new version on its own; only an installed copy has an updater
            host.CheckForUpdatesChanged is { } updatesChanged
                ? Ui.Section(
                    "Updates",
                    Ui.Check("Check for updates automatically", saved.CheckForUpdates, on =>
                    {
                        // applied as it is chosen, as keeping running is: nothing the server does
                        saved.CheckForUpdates = on;
                        draft.CheckForUpdates = on;
                        updatesChanged(on);
                    }),
                    Ui.Explanation("Once a day cratedig looks for a new version, and asks before installing one. Turned off, Check for Updates in the menu of cratedig’s icon still looks when you ask."))
                : null,

            // how long the lists keep what is finished: only the lists, no file is deleted
            Ui.Section(
                "Lists",
                KeepRow("Keep finished downloads", draft.KeepDownloadsDays, days => draft.KeepDownloadsDays = days),
                Overridden("keepDownloadsDays"),
                KeepRow("Keep finished uploads", draft.KeepUploadsDays, days => draft.KeepUploadsDays = days),
                Overridden("keepUploadsDays"),
                KeepRow("Keep searches", draft.KeepSearchesDays, days => draft.KeepSearchesDays = days),
                Overridden("keepSearchesDays"),
                Ui.Explanation("How long each stays in its list before it is taken off. Only the list: a downloaded file stays where it is.")),

            // the filter search results open with: a starting value, which the page's filter box changes for the
            // search on screen, and its Save as default for this app's page
            SearchBoxSection(),
            SearchFilterSection(),

            // whether they show, and how, is Windows' to say: its own page, a click away
            Ui.Section(
                "Notifications",
                Ui.Row(
                    "Downloads that finish, messages, and being signed out of Soulseek, while the window is closed or in the background.",
                    Ui.Button("Notification Settings…", () => OpenWindowsSettings("ms-settings:notifications")))),

            // the server's own settings page, for troubleshooting
            Ui.Section(
                "Advanced",
                Ui.Row("The server’s own settings, its files, events and logs.", Ui.Button("Open Advanced…", host.OpenAdvanced))));
    }

    // the box a search is typed in: emptied by each search, and whether it offers the last phrase back
    private FrameworkElement SearchBoxSection()
        => Ui.Section(
            "Search box",
            Ui.Check("Offer the last search back, with Tab", draft.RecallLastPhrase, on =>
            {
                draft.RecallLastPhrase = on;
                Rebuild();
            }),
            Overridden("recallLastPhrase"),
            Ui.Explanation(draft.RecallLastPhrase
                ? "A search empties the box. The emptied box shows the last search in grey, and Tab puts it back, to search again with a word changed."
                : "A search empties the box, and nothing is offered back."));

    private FrameworkElement SearchFilterSection()
    {
        var filter = new TextBox
        {
            Text = draft.SearchDefaultFilter ?? DesktopSettings.PresetSearchFilter,
            MinWidth = 360,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            ToolTip = "No filter, when left empty",
        };
        System.Windows.Automation.AutomationProperties.SetName(filter, "Default search filter");

        var hideImages = Ui.Button("Hide Images", () =>
        {
            draft.SearchDefaultFilter = null;
            Rebuild();
        });
        hideImages.ToolTip = "Go back to cratedig’s own: images hidden";
        hideImages.IsEnabled = filter.Text.Trim() != DesktopSettings.PresetSearchFilter;

        filter.TextChanged += (_, _) =>
        {
            draft.SearchDefaultFilter = filter.Text;
            hideImages.IsEnabled = filter.Text.Trim() != DesktopSettings.PresetSearchFilter;
            Touched();
        };

        return Ui.Section(
            "Search results",
            Ui.Down(4, Ui.Text("Default search filter", 13), Ui.Across(10, filter, hideImages)),
            Overridden("searchDefaultFilter"),
            Ui.Explanation("The filter new searches open with, in the filter box’s own words: -.jpg hides files ending in .jpg, islossless keeps lossless files only. Empty opens them unfiltered. Save as default beside the filter box, in the window, wins over this."));
    }

    /// <summary>A page of Windows' own Settings: only ever one of the app's own fixed addresses.</summary>
    private static void OpenWindowsSettings(string address)
    {
        try
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception e)
        {
            ShellLog.Write($"could not open Windows' settings: {e.Message}");
        }
    }

    // ---- Account ----

    private FrameworkElement AccountTab()
    {
        FrameworkElement soulseek;
        if (changingAccount)
        {
            soulseek = Ui.Section("Soulseek", new AccountPanel(account, choice: true, leading: () =>
                string.IsNullOrEmpty(saved.SoulseekUsername) || account.Busy
                    ? null
                    : Ui.Button("Cancel", () =>
                    {
                        changingAccount = false;
                        Rebuild();
                    })));
        }
        else
        {
            soulseek = Ui.Section(
                "Soulseek",
                Ui.Row("Signed in to Soulseek as", Ui.Text(saved.SoulseekUsername ?? string.Empty, bold: true)),
                Ui.Across(
                    10,
                    Ui.Button("Sign In with a Different Account…", () =>
                    {
                        changingAccount = true;
                        Rebuild();
                    }),
                    Ui.Button("Log Out…", host.LogOut)));
        }

        var description = new TextBox
        {
            Text = draft.ProfileDescription ?? string.Empty,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinLines = 3,
            MaxLines = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            ToolTip = "cratedig’s own, when left empty",
        };
        System.Windows.Automation.AutomationProperties.SetName(description, "Description");
        description.TextChanged += (_, _) =>
        {
            draft.ProfileDescription = description.Text;
            Touched();
        };

        FrameworkElement picture;
        if (draft.ProfilePicture is { } path && LoadPicture(path) is { } image)
        {
            picture = Ui.Across(
                10,
                new Border
                {
                    Width = 40,
                    Height = 40,
                    CornerRadius = new CornerRadius(6),
                    Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill },
                },
                Ui.Button("Remove", () =>
                {
                    draft.ProfilePicture = null;
                    Rebuild();
                }),
                Ui.Button("Choose…", ChooseProfilePicture));
        }
        else
        {
            picture = Ui.Across(10, Ui.Secondary("None"), Ui.Button("Choose…", ChooseProfilePicture));
        }

        var rooms = new List<FrameworkElement?>();
        foreach (var room in draft.Rooms)
        {
            var symbol = Ui.Symbol(Ui.Chat, 16);
            symbol.Opacity = 0.72;
            rooms.Add(Ui.Ends(
                Ui.Across(10, symbol, Ui.Text(room)),
                Ui.SymbolButton(Ui.Remove, "Stop joining this room", () =>
                {
                    draft.Rooms.Remove(room);
                    Rebuild();
                })));
        }

        var roomName = new TextBox { Text = newRoom, MinWidth = 260, ToolTip = "Room name" };
        System.Windows.Automation.AutomationProperties.SetName(roomName, "Room name");
        var add = Ui.Button("Add", AddRoom);
        add.IsEnabled = newRoom.Trim().Length > 0;
        roomName.TextChanged += (_, _) =>
        {
            newRoom = roomName.Text;
            add.IsEnabled = newRoom.Trim().Length > 0;
        };
        roomName.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                e.Handled = true;
                AddRoom();
            }
        };
        rooms.Add(Ui.Across(10, roomName, add));
        rooms.Add(Overridden("rooms"));
        rooms.Add(Ui.Explanation("Chat rooms joined each time cratedig starts."));

        return Page(
            soulseek,
            Ui.Section(
                "Your profile",
                Ui.Down(4, Ui.Text("Description", 13), description),
                Overridden("profileDescription"),
                Ui.Row("Picture", picture),
                Ui.Explanation("What other Soulseek users see when they look at your profile. A small picture is best: it is sent to everyone who looks.")),
            Ui.Section("Rooms", [.. rooms]));
    }

    private static BitmapImage? LoadPicture(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            // read whole and let go of, so the file can be replaced while it is shown
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.DecodePixelWidth = 80;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or UriFormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A picture for the profile, copied into the app's folder: the original can then move or go.</summary>
    private void ChooseProfilePicture()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose the picture other Soulseek users see on your profile",
            Filter = "Pictures (*.jpg;*.jpeg;*.png;*.gif)|*.jpg;*.jpeg;*.png;*.gif",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var extension = Path.GetExtension(dialog.FileName).TrimStart('.').ToLowerInvariant();
        if (extension is not ("jpg" or "jpeg" or "png" or "gif"))
        {
            return;
        }

        var copy = Path.Combine(host.Paths.Home, $"profile-picture.{extension}");
        try
        {
            foreach (var old in new[] { "jpg", "jpeg", "png", "gif" }.Select(each => Path.Combine(host.Paths.Home, $"profile-picture.{each}")))
            {
                File.Delete(old);
            }

            File.Copy(dialog.FileName, copy, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Dialogs.Tell(Handle, "cratedig could not use that picture", e.Message);
            return;
        }

        draft.ProfilePicture = copy;
        Rebuild();
    }

    private void AddRoom()
    {
        var room = newRoom.Trim();
        if (room.Length == 0 || room.Contains(';') || draft.Rooms.Contains(room))
        {
            return;
        }

        draft.Rooms.Add(room);
        newRoom = string.Empty;
        Rebuild();
    }

    // ---- Sharing ----

    private FrameworkElement Sharing()
    {
        var rows = new List<FrameworkElement?>();
        foreach (var folder in draft.Shares)
        {
            rows.Add(Ui.FolderRow(folder, "Stop sharing this folder", () =>
            {
                draft.Shares.Remove(folder);
                Rebuild();
            }));
        }

        rows.Add(Ui.Across(0, Ui.Button("Add a Folder…", () =>
        {
            notice = FolderPicker.Add(this, draft.Shares, host.Paths, Downloads, host.Known);
            Rebuild();
        })));

        if (notice is not null)
        {
            rows.Add(Ui.Notice(notice));
        }

        rows.Add(Ui.Check("Share your downloads with others on Soulseek", draft.ShareDownloads, on =>
        {
            draft.ShareDownloads = on;
            Touched();
        }));
        rows.Add(Ui.OnlyMusicNote());

        return Page(Ui.Section("Shared folders", [.. rows]));
    }

    // ---- Downloads ----

    private FrameworkElement DownloadsTab()
    {
        var where = Ui.Secondary(Downloads);
        where.TextWrapping = TextWrapping.NoWrap;
        where.TextTrimming = TextTrimming.CharacterEllipsis;
        where.ToolTip = Downloads;
        where.MaxWidth = 340;

        var savedDownloads = string.IsNullOrWhiteSpace(saved.DownloadsFolder) ? host.Paths.Downloads : saved.DownloadsFolder;
        var moved = !string.Equals(WindowsPath.Normalize(Downloads), WindowsPath.Normalize(savedDownloads), StringComparison.OrdinalIgnoreCase);

        var retries = draft.DownloadRetries ?? 3;

        return Page(
            Ui.Section(
                "Finished downloads",
                Ui.Row("Finished downloads go to", where),
                Ui.Ends(
                    Ui.Across(
                        10,
                        Ui.Button("Change…", ChooseDownloads),
                        Ui.Button("Use Downloads ▸ cratedig", () =>
                        {
                            downloadsNotice = null;
                            draft.DownloadsFolder = null;
                            Rebuild();
                        })),
                    Ui.Button("Show in Explorer", () =>
                    {
                        if (Directory.Exists(Downloads))
                        {
                            Explorer.Show(new FolderTarget.Open(Downloads));
                        }
                    })),
                downloadsNotice is null ? null : Ui.Notice(downloadsNotice),
                moved ? Ui.Explanation("New downloads go to the new folder. Downloads already finished stay where they are.") : null),

            Ui.Section(
                "Removing downloads",
                Ui.Check("Delete the file when a download is removed", draft.DeleteFileOnRemoval, on =>
                {
                    draft.DeleteFileOnRemoval = on;
                    Rebuild();
                }),
                Overridden("deleteFileOnRemoval"),
                Ui.Explanation(draft.DeleteFileOnRemoval
                    ? "Removing a download from the list deletes its file from your downloads folder too, after asking, naming the files. A file you moved elsewhere is not touched."
                    : "Removing a download only takes it off the list: its file stays where it is.")),

            Ui.Section(
                "When a download fails",
                Ui.Row("Try again up to", Ui.Stepper("Try again up to", retries, 1, 10, times => times == 1 ? "1 time" : string.Create(CultureInfo.InvariantCulture, $"{times} times"), times =>
                {
                    draft.DownloadRetries = times;
                    Touched();
                })),
                Overridden("downloadRetries"),
                Ui.Explanation("A download that fails, because the other user went away or the connection dropped, is tried again, waiting longer each time.")),

            MeasuresTempo
                ? Ui.Section(
                    "BPM",
                    Ui.Check("Write the measured BPM into downloads that have none", draft.WriteBpm, on =>
                    {
                        draft.WriteBpm = on;
                        Rebuild();
                    }),
                    Overridden("writeBpm"),
                    Ui.Explanation(draft.WriteBpm
                        ? "A download whose file has no BPM tag gets the measured tempo, in whole beats, for DJ software that reads it. A BPM tag already there is never changed, and nothing is written while the file is being uploaded, converted or played."
                        : "The measured BPM is shown in cratedig only. Files are left as they are."))
                : null);
    }

    private void ChooseDownloads()
    {
        var folder = FolderPicker.One(this, "Choose where finished downloads go", WindowsPath.Parent(Downloads));
        if (folder is null)
        {
            return;
        }

        switch (SharedFolders.CheckDownloads(folder, draft.Shares, host.Paths, host.Known, WindowsFolders.Disk))
        {
            case FolderVerdict.Refuse refuse:
                downloadsNotice = refuse.Reason;
                break;
            case FolderVerdict.Confirm confirm:
                downloadsNotice = confirm.Reason;
                break;
            default:
                downloadsNotice = null;
                draft.DownloadsFolder = folder;
                break;
        }

        Rebuild();
    }

    // ---- Network ----

    private FrameworkElement Network()
    {
        // W6's: how the port stands with the router and the firewall
        FrameworkElement? status = null;
        try
        {
            status = NetworkPanel?.Invoke();
        }
        catch (Exception e)
        {
            ShellLog.Write($"the network panel failed: {e.Message}");
        }

        var listen = (draft.ListenPort ?? Ports.ListenFirst).ToString(CultureInfo.InvariantCulture);

        var speed = new List<FrameworkElement?>
        {
            Ui.Row("People who can download from you at once", Ui.Stepper("People who can download from you at once", draft.UploadSlots ?? 10, 1, 30, slots => slots.ToString(CultureInfo.InvariantCulture), slots =>
            {
                draft.UploadSlots = slots;
                Touched();
            })),
            Overridden("uploadSlots"),
            Ui.Check("Limit downloads at once", draft.DownloadSlots is not null, on =>
            {
                draft.DownloadSlots = on ? 3 : null;
                Rebuild();
            }),
        };

        if (draft.DownloadSlots is int slots)
        {
            speed.Add(Ui.Row("Download at most", Ui.Stepper("Download at most", slots, 1, 30, count => string.Create(CultureInfo.InvariantCulture, $"{count} at once"), count =>
            {
                draft.DownloadSlots = count;
                Touched();
            })));
        }

        speed.Add(Overridden("downloadSlots"));
        speed.Add(Ui.Check("Limit upload speed", draft.UploadSpeedLimit is not null, on =>
        {
            draft.UploadSpeedLimit = on ? 1000 : null;
            Rebuild();
        }));
        if (draft.UploadSpeedLimit is int up)
        {
            speed.Add(SpeedField("Upload at most", up, value => draft.UploadSpeedLimit = value));
        }

        speed.Add(Overridden("uploadSpeedLimit"));
        speed.Add(Ui.Check("Limit download speed", draft.DownloadSpeedLimit is not null, on =>
        {
            draft.DownloadSpeedLimit = on ? 5000 : null;
            Rebuild();
        }));
        if (draft.DownloadSpeedLimit is int down)
        {
            speed.Add(SpeedField("Download at most", down, value => draft.DownloadSpeedLimit = value));
        }

        speed.Add(Overridden("downloadSpeedLimit"));
        speed.Add(Ui.Explanation("Sharing generously keeps Soulseek working, and many people only let you download if you do. Limit uploads only if they slow your connection down."));

        return Page(
            Ui.Section(
                "Connection",
                Ui.Check("Open Soulseek’s port on my router automatically", draft.OpenPort, on =>
                {
                    draft.OpenPort = on;
                    Touched();
                }),
                status,
                Ui.Explanation($"Other people connect to you on port {listen}. With it open, you find more and more people can download from you. cratedig asks the router with UPnP or NAT-PMP, and closes the port again when it quits.")),

            Ui.Section(
                "Searching",
                Ui.Check("Help other users search", draft.HelpOthersSearch, on =>
                {
                    draft.HelpOthersSearch = on;
                    Touched();
                }),
                Overridden("helpOthersSearch"),
                Ui.Explanation("Passes other users’ searches on to people connected through you, as Soulseek asks of every app. It costs a laptop some battery and traffic; off, your own files are still searched by everyone.")),

            Ui.Section("Speed", [.. speed]));
    }

    /// <summary>A speed limit in KiB/s, shown with what that is in the units people know.</summary>
    private FrameworkElement SpeedField(string title, int kib, Action<int> changed)
    {
        var megabits = Ui.Secondary($"({SettingsWords.Megabits(kib)})");
        var field = new TextBox { Text = kib.ToString(CultureInfo.InvariantCulture), Width = 90, TextAlignment = TextAlignment.Right, MaxLength = 7 };
        System.Windows.Automation.AutomationProperties.SetName(field, $"{title}, in KB/s");
        field.TextChanged += (_, _) =>
        {
            // digits only; anything else typed is left out of the number, not of the field, until the field is left
            if (int.TryParse(field.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                changed(Math.Max(value, 1));
                megabits.Text = $"({SettingsWords.Megabits(Math.Max(value, 1))})";
                Touched();
            }
        };
        field.LostFocus += (_, _) =>
        {
            if (!int.TryParse(field.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 1)
            {
                Rebuild();
            }
        };

        return Ui.Row(title, Ui.Across(6, field, Ui.Text("KB/s"), megabits));
    }
}
