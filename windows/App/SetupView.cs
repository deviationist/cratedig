// <copyright file="SetupView.cs" company="Robert S.">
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
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     First run: sign in to Soulseek (or make an account, which is the same thing), then choose what to share. The
///     setup's screens, in the main window, before the UI. As the Mac's Setup.swift.
/// </summary>
internal sealed class SetupView : ScrollViewer
{
    private enum Step
    {
        /// <summary>"I have an account" or "I'm new": signing in and making an account are one act to Soulseek, not to people.</summary>
        Choose,
        Account,
        Sharing,
    }

    private readonly ServerController server;
    private readonly Paths paths;
    private readonly KnownFolders known;
    private readonly Action<DesktopSettings> finished;
    private readonly Action dismissed;
    private readonly AccountSignIn account;
    private readonly StackPanel column = new() { MaxWidth = 540, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(40) };

    /// <summary>Nicotine+'s account and shared folders, when it is set up on this computer.</summary>
    private readonly NicotineSettings? nicotine = ReadNicotine();

    private DesktopSettings settings;
    private Step step;
    private List<string> folders;
    private bool shareDownloads;
    private string? notice;

    /// <summary>Whether the account was made just now, for the sharing step to say so.</summary>
    private bool created;

    public SetupView(
        ServerController server,
        Paths paths,
        DesktopSettings settings,
        KnownFolders known,
        Action<DesktopSettings> finished,
        Action dismissed)
    {
        this.server = server;
        this.paths = paths;
        this.settings = settings;
        this.known = known;
        this.finished = finished;
        this.dismissed = dismissed;

        account = new AccountSignIn(server, paths, settings);

        // an account already signed in with (the app was quit at the sharing step) is not asked for again
        step = settings.HasAccount ? Step.Sharing : Step.Choose;
        folders = [.. settings.Shares];
        shareDownloads = settings.ShareDownloads;

        account.SignedIn = signedIn =>
        {
            this.settings = signedIn;
            created = account.Intent == AccountIntent.Create;
            step = Step.Sharing;
            Draw();
        };

        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Content = column;

        void Colour() => TextElement.SetForeground(this, SettingsTheme.Text);
        Colour();
        Loaded += (_, _) => SettingsTheme.Changed += Colour;
        Unloaded += (_, _) => SettingsTheme.Changed -= Colour;

        Draw();
    }

    /// <summary>Which screen is shown, for the debug bridge.</summary>
    public string StepName => step.ToString().ToLowerInvariant();

    /// <summary>
    ///     Draws the screen named <paramref name="screen"/> (<c>choose</c>, <c>signin</c>, <c>create</c> or
    ///     <c>sharing</c>), for the debug bridge: false for any other name.
    /// </summary>
    public bool Show(string screen)
    {
        switch (screen)
        {
            case "choose":
                step = Step.Choose;
                break;
            case "signin":
                account.Intent = AccountIntent.SignIn;
                step = Step.Account;
                break;
            case "create":
                account.Intent = AccountIntent.Create;
                step = Step.Account;
                break;
            case "sharing":
                step = Step.Sharing;
                break;
            default:
                return false;
        }

        Draw();
        return true;
    }

    private string SignedInAs => settings.SoulseekUsername ?? string.Empty;

    private Window? Owner => Window.GetWindow(this);

    private static NicotineSettings? ReadNicotine()
    {
        try
        {
            // by the folder Windows names, never built from the user's name
            var file = NicotineSettings.ConfigFile(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            return File.Exists(file) ? NicotineSettings.Read(File.ReadAllText(file)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private void Draw()
    {
        column.Children.Clear();
        var logo = new Image { Source = AppIcon.Image, Width = 72, Height = 72, HorizontalAlignment = HorizontalAlignment.Left };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality); // 256 pixels drawn at 72, smoothly
        column.Children.Add(logo);

        var screen = step switch
        {
            Step.Choose => ChooseStep(),
            Step.Account => AccountStep(),
            _ => SharingStep(),
        };

        foreach (var part in screen.OfType<FrameworkElement>())
        {
            column.Children.Add(new Border { Child = part, Margin = new Thickness(0, 18, 0, 0) });
        }

        ScrollToTop();
    }

    // ---- Welcome ----

    private IEnumerable<FrameworkElement?> ChooseStep()
    {
        yield return Ui.Heading("Welcome to cratedig");
        yield return Ui.Secondary("cratedig finds music on Soulseek, a network of people sharing their collections, and downloads it. You need a Soulseek account to use it. It is free.");

        var choices = new List<FrameworkElement?>();
        if (nicotine?.Username is { } name)
        {
            choices.Add(Choice(
                Ui.Forward,
                "Use my Nicotine+ account",
                $"Nicotine+ on this computer signs in as “{name}”. cratedig can use the same account, and offer to share the same folders.",
                UseNicotineAccount));
        }

        choices.Add(Choice(
            Ui.Person,
            "I have a Soulseek account",
            "Sign in with the username and password you use in Nicotine+, SoulseekQt or another Soulseek app.",
            () => Choose(AccountIntent.SignIn)));
        choices.Add(Choice(
            Ui.NewPerson,
            "I’m new to Soulseek",
            "Create a free account here, in a moment. There is no website to sign up on and no email: cratedig makes it for you.",
            () => Choose(AccountIntent.Create)));
        yield return Ui.Down(12, [.. choices]);

        var notNow = Ui.Button("Not Now", dismissed);
        notNow.ToolTip = "Open cratedig without signing in. You can sign in later in Settings.";
        yield return Ui.Ends(null, notNow);
    }

    private static FrameworkElement Choice(string glyph, string title, string detail, Action action)
    {
        var symbol = Ui.Symbol(glyph, 28);
        symbol.Width = 36;
        symbol.VerticalAlignment = VerticalAlignment.Top;
        symbol.Margin = new Thickness(0, 2, 14, 0);

        var chevron = Ui.Symbol(Ui.Chevron, 14);
        chevron.Opacity = 0.5;
        chevron.Margin = new Thickness(12, 0, 0, 0);

        var words = Ui.Down(4, Ui.Text(title, 15, bold: true), Ui.Secondary(detail));

        var row = new DockPanel();
        DockPanel.SetDock(symbol, Dock.Left);
        DockPanel.SetDock(chevron, Dock.Right);
        row.Children.Add(symbol);
        row.Children.Add(chevron);
        row.Children.Add(words);

        var button = new Button
        {
            Content = row,
            Padding = new Thickness(16),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        System.Windows.Automation.AutomationProperties.SetName(button, $"{title}. {detail}");
        button.Click += (_, _) => action();
        return button;
    }

    private void Choose(AccountIntent intent)
    {
        account.Intent = intent;
        step = Step.Account;
        Draw();
    }

    /// <summary>The account Nicotine+ signs in with, filled in: Sign In is still the user's to press, once Nicotine+ is quit.</summary>
    private void UseNicotineAccount()
    {
        account.Intent = AccountIntent.SignIn;
        account.Username = nicotine?.Username ?? string.Empty;
        account.Password = nicotine?.Password ?? string.Empty;
        step = Step.Account;
        Draw();
    }

    // ---- Sign in or Create ----

    private IEnumerable<FrameworkElement?> AccountStep()
    {
        var creating = account.Intent == AccountIntent.Create;

        yield return Ui.Heading(creating ? "Create your Soulseek account" : "Sign in to Soulseek");
        yield return Ui.Secondary(creating
            ? "Soulseek has no sign-up page. cratedig creates your account the first time it signs in with a name nobody else has."
            : "Use the username and password of your Soulseek account.");

        yield return new AccountPanel(account, choice: false, leading: () =>
        {
            var back = Ui.Button("Back", () =>
            {
                step = Step.Choose;
                Draw();
            });
            back.IsEnabled = !account.Busy;
            return back;
        });

        // said before the server first listens for other Soulseek users, which is when Windows asks
        yield return Ui.Card(Ui.Down(
            6,
            Ui.Across(8, Ui.Symbol(Ui.Shield, 16), Ui.Text("Windows may ask about “cratedig server”", 14, bold: true)),
            Ui.Secondary("The first time you sign in, Windows Firewall may ask whether “cratedig server” may accept connections. Choose Allow. Without it, other people cannot connect to you, and you find and download less.")));

        if (!creating)
        {
            yield return Ui.Explanation("Using Nicotine+ or SoulseekQt with this account? Quit it first: an account can only be signed in once at a time.");
        }
    }

    // ---- Share your music ----

    private IEnumerable<FrameworkElement?> SharingStep()
    {
        yield return Ui.Marked(
            Ui.Done,
            created ? $"Your account “{SignedInAs}” is ready, and you are signed in." : $"Signed in as “{SignedInAs}”.",
            Ui.Green);

        yield return Ui.Heading("Share your music");
        yield return Ui.Secondary("Soulseek works because everyone shares. Many people only let you download from them if you share something back.");

        var list = new List<FrameworkElement?>();
        foreach (var folder in folders)
        {
            list.Add(Ui.FolderRow(folder, "Stop sharing this folder", () =>
            {
                folders.Remove(folder);
                Draw();
            }));
        }

        FrameworkElement? fromNicotine = null;
        if (nicotine is { Shares.Count: > 0 } && !nicotine.Shares.All(share => folders.Contains(share, StringComparer.OrdinalIgnoreCase)))
        {
            var button = Ui.Button("Share What Nicotine+ Shares", ShareNicotineFolders);
            button.ToolTip = string.Join("\n", nicotine.Shares);
            fromNicotine = button;
        }

        list.Add(Ui.Across(
            10,
            Ui.Button(folders.Count == 0 ? "Choose Your Music Folder…" : "Add Another Folder…", AddFolder),
            fromNicotine));

        if (notice is not null)
        {
            list.Add(Ui.Notice(notice));
        }

        list.Add(Ui.Check("Share your downloads with others on Soulseek", shareDownloads, on =>
        {
            shareDownloads = on;
            Draw();
        }));
        yield return Ui.Down(10, [.. list]);

        yield return Ui.OnlyMusicNote();

        var skip = Ui.Button("Skip for Now", Finish);
        skip.IsEnabled = folders.Count == 0;
        yield return Ui.Ends(null, Ui.Across(
            10,
            skip,
            Ui.Button(folders.Count == 0 && !shareDownloads ? "Finish" : "Start Sharing", Finish, isDefault: true)));

        yield return Ui.Explanation("You can change what you share later, in Settings.");
    }

    private void AddFolder()
    {
        notice = FolderPicker.Add(Owner, folders, paths, server.Downloads, known);
        Draw();
    }

    /// <summary>Nicotine+'s shared folders, each through the same checks as one chosen by hand.</summary>
    private void ShareNicotineFolders()
    {
        // those shared already are not offered again, to be refused as shared already
        var offered = (nicotine?.Shares ?? []).Where(share => !folders.Contains(share, StringComparer.OrdinalIgnoreCase)).ToList();
        var refused = FolderPicker.Offer(Owner, offered, folders, paths, server.Downloads, known, decline: "Skip It");
        notice = refused.Count == 0
            ? null
            : "Not shared from Nicotine+: " + string.Join(" ", refused.Select(each => $"“{each.Name}”: {each.Reason}"));
        Draw();
    }

    private void Finish()
    {
        settings = settings.Copy();
        settings.Shares = [.. folders];
        settings.ShareDownloads = shareDownloads;
        settings.SetupComplete = true;

        try
        {
            settings.Save(paths.SettingsFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShellLog.Write($"could not keep the setup's choices: {e.Message}");
        }

        finished(settings);
    }
}
