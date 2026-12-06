// <copyright file="SettingsControls.cs" company="Robert S.">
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
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Cratedig.Shell;

/// <summary>
///     The pieces the setup's screens and Settings' tabs are made of, in code as the rest of the app's windows are:
///     sections, rows, the lines under a setting, and the few controls with a value.
/// </summary>
internal static class Ui
{
    /// <summary>Windows' own symbols: Segoe Fluent Icons on Windows 11, Segoe MDL2 Assets on Windows 10 (the same code points).</summary>
    public static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public const string Folder = "";
    public const string Remove = "";
    public const string Add = "";
    public const string Warning = "";
    public const string Done = "";
    public const string Person = "";
    public const string NewPerson = "";
    public const string Forward = "";
    public const string Chevron = "";
    public const string Shield = "";
    public const string Chat = "";
    public const string Refused = "";

    public static readonly Brush Orange = Brushes.DarkOrange;
    public static readonly Brush Red = new SolidColorBrush(Color.FromRgb(0xE0, 0x4F, 0x4F));
    public static readonly Brush Green = new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x5A));

    public static TextBlock Text(string text, double size = 14, bool bold = false, double opacity = 1)
        => new()
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Opacity = opacity,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };

    /// <summary>A screen's heading.</summary>
    public static TextBlock Heading(string text) => Text(text, 28, bold: true);

    /// <summary>Text that explains, quieter than what it explains.</summary>
    public static TextBlock Secondary(string text) => Text(text, 14, opacity: 0.72);

    /// <summary>A line under a setting that says what it does.</summary>
    public static TextBlock Explanation(string text) => Text(text, 12.5, opacity: 0.72);

    public static TextBlock Symbol(string glyph, double size = 16, Brush? brush = null)
    {
        var symbol = new TextBlock { Text = glyph, FontFamily = Symbols, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
        if (brush is not null)
        {
            symbol.Foreground = brush;
        }

        return symbol;
    }

    /// <summary>A symbol and what it marks, in one colour: a refusal, a problem, a success.</summary>
    public static FrameworkElement Marked(string glyph, string text, Brush brush)
    {
        var symbol = Symbol(glyph, 16, brush);
        symbol.VerticalAlignment = VerticalAlignment.Top;
        symbol.Margin = new Thickness(0, 2, 8, 0);

        var words = Text(text);
        words.Foreground = brush;

        var row = new DockPanel();
        DockPanel.SetDock(symbol, Dock.Left);
        row.Children.Add(symbol);
        row.Children.Add(words);
        return row;
    }

    /// <summary>Why something was not done, in orange.</summary>
    public static FrameworkElement Notice(string text) => Marked(Refused, text, Orange);

    /// <summary>Under a setting <c>slskd.yml</c> overrides; nothing where it does not.</summary>
    public static FrameworkElement? Override(IReadOnlyDictionary<string, string> overrides, string setting)
        => overrides.TryGetValue(setting, out var value) ? Marked(Warning, Cratedig.Desktop.SettingsWords.Override(value), Orange) : null;

    public static Button Button(string label, Action click, bool isDefault = false)
    {
        var button = new Button { Content = label, Padding = new Thickness(14, 5, 14, 5), IsDefault = isDefault, VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A small button that is a symbol, named for a screen reader and in its tooltip.</summary>
    public static Button SymbolButton(string glyph, string name, Action click)
    {
        var button = new Button
        {
            Content = Symbol(glyph, 14),
            Padding = new Thickness(8, 5, 8, 5),
            ToolTip = name,
            VerticalAlignment = VerticalAlignment.Center,
        };
        System.Windows.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    public static CheckBox Check(string label, bool on, Action<bool> changed)
    {
        var box = new CheckBox { Content = Text(label), IsChecked = on, VerticalContentAlignment = VerticalAlignment.Center };
        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
        return box;
    }

    /// <summary>One of a few, in a drop-down list.</summary>
    public static ComboBox Choice<T>(IEnumerable<(string Label, T Value)> items, T selected, Action<T> changed, string? name = null)
    {
        var box = new ComboBox { MinWidth = 190, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (label, value) in items)
        {
            var item = new ComboBoxItem { Content = label, Tag = value };
            box.Items.Add(item);
            if (EqualityComparer<T>.Default.Equals(value, selected))
            {
                box.SelectedItem = item;
            }
        }

        if (name is not null)
        {
            System.Windows.Automation.AutomationProperties.SetName(box, name);
        }

        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is ComboBoxItem item)
            {
                changed((T)item.Tag!);
            }
        };
        return box;
    }

    /// <summary>One of a few, side by side.</summary>
    public static FrameworkElement Radios<T>(string group, IEnumerable<(string Label, T Value)> items, T selected, Action<T> changed, bool enabled = true)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, IsEnabled = enabled };
        foreach (var (label, value) in items)
        {
            var radio = new RadioButton
            {
                Content = label,
                GroupName = group,
                IsChecked = EqualityComparer<T>.Default.Equals(value, selected),
                Margin = new Thickness(0, 0, 18, 0),
            };
            radio.Checked += (_, _) => changed(value);
            row.Children.Add(radio);
        }

        return row;
    }

    /// <summary>A number with a button either side, between <paramref name="min"/> and <paramref name="max"/>.</summary>
    public static FrameworkElement Stepper(string name, int value, int min, int max, Func<int, string> words, Action<int> changed)
    {
        var current = Math.Clamp(value, min, max);
        var shown = Text(words(current));
        shown.MinWidth = 70;
        shown.TextAlignment = TextAlignment.Right;
        shown.Margin = new Thickness(0, 0, 8, 0);

        RepeatButton Step(string glyph, string what, int by)
        {
            var button = new RepeatButton { Content = Symbol(glyph, 11), Padding = new Thickness(9, 6, 9, 6), ToolTip = what };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{name}: {what}");
            button.Click += (_, _) =>
            {
                var next = Math.Clamp(current + by, min, max);
                if (next != current)
                {
                    current = next;
                    shown.Text = words(current);
                    changed(current);
                }
            };
            return button;
        }

        return Across(0, shown, Step(Remove, "fewer", -1), Step(Add, "more", 1));
    }

    /// <summary>A label at the left and its control at the right.</summary>
    public static FrameworkElement Row(string label, FrameworkElement control)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var words = Text(label);
        words.Margin = new Thickness(0, 0, 16, 0);
        if (control is Control named && string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(named)))
        {
            System.Windows.Automation.AutomationProperties.SetName(named, label);
        }

        control.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(control, 1);
        grid.Children.Add(words);
        grid.Children.Add(control);
        return grid;
    }

    /// <summary>Things side by side, <paramref name="gap"/> apart.</summary>
    public static StackPanel Across(double gap, params FrameworkElement?[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var item in items.OfType<FrameworkElement>())
        {
            item.Margin = new Thickness(row.Children.Count == 0 ? 0 : gap, 0, 0, 0);
            row.Children.Add(item);
        }

        return row;
    }

    /// <summary>Things at the left, and things at the right of the same line.</summary>
    public static FrameworkElement Ends(FrameworkElement? left, FrameworkElement? right)
    {
        var row = new DockPanel { LastChildFill = false };
        if (right is not null)
        {
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);
        }

        if (left is not null)
        {
            DockPanel.SetDock(left, Dock.Left);
            row.Children.Add(left);
        }

        return row;
    }

    /// <summary>Things one under the other, <paramref name="gap"/> apart; nulls are left out.</summary>
    public static StackPanel Down(double gap, params FrameworkElement?[] items)
    {
        var column = new StackPanel();
        foreach (var item in items.OfType<FrameworkElement>())
        {
            column.Children.Add(new Border { Child = item, Margin = new Thickness(0, column.Children.Count == 0 ? 0 : gap, 0, 0) });
        }

        return column;
    }

    /// <summary>A box that sets its content apart: a section of Settings, a note in the setup.</summary>
    public static Border Card(FrameworkElement content)
        => new()
        {
            Child = content,
            Padding = new Thickness(16, 14, 16, 14),
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(0x1C, 0x80, 0x80, 0x80)),
        };

    /// <summary>A section of a Settings tab: its title, and its rows in a box.</summary>
    public static FrameworkElement Section(string? title, params FrameworkElement?[] rows)
    {
        var section = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
        if (title is not null)
        {
            var heading = Text(title, 14, bold: true);
            heading.Margin = new Thickness(2, 0, 0, 8);
            section.Children.Add(heading);
        }

        section.Children.Add(Card(Down(12, rows)));
        return section;
    }

    /// <summary>A folder in a list: its name, where it is, and a way to take it off the list.</summary>
    public static FrameworkElement FolderRow(string folder, string removeName, Action remove)
    {
        var normalized = Cratedig.Desktop.WindowsPath.Normalize(folder);
        var name = Text(Cratedig.Desktop.SharedFolders.DisplayName(normalized));
        name.Margin = new Thickness(10, 0, 10, 0);

        var where = Text(Cratedig.Desktop.WindowsPath.Parent(normalized) ?? string.Empty, opacity: 0.55);
        where.TextWrapping = TextWrapping.NoWrap;
        where.TextTrimming = TextTrimming.CharacterEllipsis;
        where.ToolTip = normalized;

        var symbol = Symbol(Folder, 16);
        symbol.Opacity = 0.72;
        var button = SymbolButton(Remove, removeName, remove);

        var row = new DockPanel();
        DockPanel.SetDock(symbol, Dock.Left);
        DockPanel.SetDock(name, Dock.Left);
        DockPanel.SetDock(button, Dock.Right);
        row.Children.Add(symbol);
        row.Children.Add(name);
        row.Children.Add(button);
        row.Children.Add(where);
        return row;
    }

    /// <summary>What sharing does and does not send, said where the user chooses what to share.</summary>
    public static FrameworkElement OnlyMusicNote()
    {
        var symbol = Symbol(Shield, 16);
        var title = Text("Only music leaves your computer", 14, bold: true);
        return Card(Down(
            6,
            Across(8, symbol, title),
            Secondary("cratedig shares audio files, and the cover pictures beside them. Documents, photos, playlists, hidden files and everything else in these folders stay private, and folders with no music in them are not shown at all. Others see the names of the folders from the one you chose downward, never where it is on your computer.")));
    }
}
