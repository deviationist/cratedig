// <copyright file="SettingsConversion.cs" company="Robert S.">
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
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Cratedig.Desktop;

namespace Cratedig.Shell;

/// <summary>
///     Settings' Conversion tab: converting finished downloads (docs/audio-conversion.md). Whether Convert is offered,
///     what it converts for (a DJ player, or rules of the user's own: which file types become which format), and what
///     becomes of the copies and the originals. That a copy is never better than its source is said once, at the top.
///     As the Mac's <c>ConversionSettings</c> and <c>RuleSection</c>.
/// </summary>
internal sealed partial class SettingsWindow
{
    private const string CustomLabel = "A format of my choosing";

    private FrameworkElement ConversionTab()
    {
        var choice = draft.Conversion;
        var custom = choice.Target == ConversionSettings.Custom;

        var sections = new List<FrameworkElement?>
        {
            Ui.Section(
                null,
                Ui.Check("Offer to convert finished downloads", choice.Enabled, on =>
                {
                    choice.Enabled = on;
                    Rebuild();
                }),
                Overridden("conversionEnabled"),
                Ui.Explanation("Convert, on a finished download or a selection, makes a copy in another format, or in one a DJ player plays."),
                Ui.Explanation("A copy is never better than the file it comes from: never at a higher sample rate, bit depth or bitrate, and a lossy file (MP3, AAC, OGG, Opus, WMA) never becomes a lossless one. Every limit below is a ceiling: a file already under it keeps its own.")),

            Dimmed(Ui.Section(
                "Convert for",
                Ui.Row("Convert for", Targets()),
                custom
                    ? Ui.Explanation("Each rule converts the file types ticked in it. A type can be in one rule only, and a type in no rule is left as it is.")
                    : Ui.Explanation("Only what the player cannot play is converted, to the best it takes."),
                custom ? Overridden("conversionRules") : null)),
        };

        if (custom)
        {
            for (var index = 0; index < choice.Rules.Count; index++)
            {
                sections.Add(Dimmed(RuleSection(index + 1, choice.Rules[index].Id)));
            }

            sections.Add(Dimmed(new Border
            {
                Margin = new Thickness(0, 0, 0, 20),
                Child = Ui.Ends(null, Ui.Button("Add Rule", () =>
                {
                    choice.AddRule();
                    Rebuild();
                })),
            }));
        }

        sections.Add(Dimmed(Ui.Section(
            "As downloads finish",
            Ui.Check("Convert each download as it finishes", choice.OnCompletion, on =>
            {
                choice.OnCompletion = on;
                Touched();
            }),
            Overridden("conversionOnCompletion"),
            Ui.Explanation(custom
                ? "By the rule for its type. The Convert dialog starts each file from that rule too, and each conversion can make its own choice."
                : "For the player above. The Convert dialog starts with it too, and each conversion can make its own choice."))));

        var copies = new List<FrameworkElement?>
        {
            Ui.Row("Copies go", Ui.Choice(
                [("Beside the original", "beside"), ("In a folder of their own", "folder")],
                choice.Destination,
                destination =>
                {
                    choice.Destination = destination;

                    // a folder of their own cannot have the original replaced: the copy is not where the original was
                    if (destination == "folder" && choice.Original == "replace")
                    {
                        choice.Original = "keep";
                    }

                    Rebuild();
                })),
        };

        if (choice.Destination == "folder")
        {
            var folder = Ui.Secondary(choice.Folder ?? "None chosen");
            folder.TextWrapping = TextWrapping.NoWrap;
            folder.TextTrimming = TextTrimming.CharacterEllipsis;
            folder.MaxWidth = 280;
            folder.ToolTip = choice.Folder;
            copies.Add(Ui.Row("Folder", Ui.Across(10, folder, Ui.Button("Choose…", ChooseConversionFolder))));
            if (choice.Folder is null)
            {
                copies.Add(Ui.Explanation("Until a folder is chosen, copies go beside the original."));
            }
        }

        var originals = new List<(string Label, string Value)> { ("Is kept", "keep") };
        if (choice.Destination == "beside")
        {
            originals.Add(("Is replaced by the copy", "replace"));
        }

        originals.Add(("Is deleted", "remove"));
        copies.Add(Ui.Row("The original", Ui.Choice(originals, choice.Original, original =>
        {
            choice.Original = original;
            Touched();
        })));
        copies.Add(Ui.Explanation("Only once the copy is checked. Replaced, the copy takes the original’s place in your downloads; deleted, the download stays listed without its file."));
        copies.Add(Ui.Check("Keep tags", choice.Tags, on =>
        {
            choice.Tags = on;
            Touched();
        }));
        copies.Add(Ui.Check("Keep cover art", choice.Artwork, on =>
        {
            choice.Artwork = on;
            Touched();
        }));
        sections.Add(Dimmed(Ui.Section("Copies", [.. copies])));

        return Page([.. sections]);
    }

    /// <summary>Everything under the switch is there to read, and not to change, while Convert is not offered.</summary>
    private FrameworkElement Dimmed(FrameworkElement section)
    {
        section.IsEnabled = draft.Conversion.Enabled;
        return section;
    }

    /// <summary>
    ///     What "Convert for" offers: each brand's players under its heading, by model, then a format of one's own.
    ///     Closed, it names the whole device ("Pioneer DJ XDJ-RX").
    /// </summary>
    private ComboBox Targets()
    {
        var choice = draft.Conversion;
        var box = new ComboBox { MinWidth = 240, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, "Convert for");

        void Offer(string label, string name)
        {
            var item = new ComboBoxItem { Content = label, Tag = name };
            box.Items.Add(item);
            if (name == choice.Target)
            {
                box.SelectedItem = item;
            }
        }

        foreach (var (brand, members) in ConversionProfile.Grouped(profiles))
        {
            // a heading: read, not chosen
            box.Items.Add(new ComboBoxItem { Content = brand, IsEnabled = false, FontWeight = FontWeights.SemiBold });
            foreach (var profile in members)
            {
                Offer(profile.Label, profile.Name);
            }
        }

        // a player chosen before, which the server no longer lists (or has not listed yet), still shows as it was chosen
        if (choice.Target != ConversionSettings.Custom && profiles.All(profile => profile.Name != choice.Target))
        {
            Offer(choice.Target, choice.Target);
        }

        if (box.Items.Count > 0)
        {
            box.Items.Add(new Separator());
        }

        Offer(CustomLabel, ConversionSettings.Custom);

        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is ComboBoxItem { Tag: string name } && name != choice.Target)
            {
                choice.Target = name;
                Rebuild();
            }
        };
        return box;
    }

    /// <summary>
    ///     One of the user's conversion rules: "When a file is [types], convert to [format]", with that format's
    ///     ceilings, and a way to remove it. A type another rule has cannot be ticked, and says which rule has it.
    ///     Looked up by id, not by place, so removing a rule above never points this one at another.
    /// </summary>
    private FrameworkElement RuleSection(int number, Guid id)
    {
        var choice = draft.Conversion;
        var rule = choice.Rules.First(each => each.Id == id);

        void Change(Action<ConversionRule> change)
        {
            var index = choice.Rules.FindIndex(each => each.Id == id);
            if (index < 0)
            {
                return;
            }

            var changed = choice.Rules[index].Copy();
            change(changed);
            choice.Rules[index] = changed.Fitted();
            Rebuild();
        }

        var types = new WrapPanel();
        foreach (var type in ConversionSettings.SourceTypes)
        {
            var holder = choice.RuleNumberHolding(type.Name, id);
            var label = holder is int other ? string.Create(CultureInfo.InvariantCulture, $"{type.Label}, in rule {other}") : type.Label;
            var box = Ui.Check(label, rule.From.Contains(type.Name), on =>
            {
                choice.SetType(type.Name, on, id);
                Rebuild();
            });
            box.IsEnabled = holder is null;
            box.Width = 170;
            box.Margin = new Thickness(0, 0, 0, 6);
            types.Children.Add(box);
        }

        var rows = new List<FrameworkElement?>
        {
            Ui.Down(8, Ui.Text("When a file is"), types),
            Ui.Row("Convert to", Ui.Choice(
                rule.OfferedFormats.Select(format => (format.ToUpperInvariant(), format)),
                rule.Format,
                format => Change(changed => changed.Format = format))),
        };

        if (!rule.IsLossy)
        {
            rows.Add(Ui.Row("Bit depth, at most", Ui.Choice(
                new (string, int?)[] { ("Keep the file’s own", null) }
                    .Concat(ConversionRule.BitDepths(rule.Format).Select(depth => (string.Create(CultureInfo.InvariantCulture, $"{depth}-bit"), (int?)depth))),
                rule.BitDepth,
                depth => Change(changed => changed.BitDepth = depth))));
        }

        rows.Add(Ui.Row("Sample rate, at most", Ui.Choice(
            new (string, int?)[] { ("Keep the file’s own", null) }
                .Concat(ConversionRule.SampleRates(rule.Format).Select(rate => (ConversionRule.Kilohertz(rate), (int?)rate))),
            rule.SampleRate,
            rate => Change(changed => changed.SampleRate = rate))));

        if (rule.IsLossy)
        {
            rows.Add(Ui.Row("Bitrate, at most", Ui.Choice(
                ConversionSettings.Bitrates.Select(bitrate => (string.Create(CultureInfo.InvariantCulture, $"{bitrate} kbps"), bitrate)),
                rule.Bitrate,
                bitrate => Change(changed => changed.Bitrate = bitrate))));
        }

        if (rule.HasLossySource)
        {
            rows.Add(Ui.Explanation("With a lossy type ticked, a rule converts to MP3 or AAC."));
        }

        if (rule.From.Count == 0)
        {
            rows.Add(Ui.Explanation("Tick a file type for this rule to convert anything."));
        }

        rows.Add(Ui.Ends(null, Ui.Button("Remove Rule", () =>
        {
            choice.RemoveRule(id);
            Rebuild();
        })));

        return Ui.Section(string.Create(CultureInfo.InvariantCulture, $"Rule {number}"), [.. rows]);
    }

    /// <summary>A folder of their own for converted copies.</summary>
    private void ChooseConversionFolder()
    {
        var choice = draft.Conversion;
        var folder = FolderPicker.One(this, "Choose where converted copies go", choice.Folder ?? Downloads);
        if (folder is null)
        {
            return;
        }

        choice.Folder = folder;
        choice.Destination = "folder";

        // the original stays where it is when the copy goes elsewhere: replacing it needs the copy beside it
        if (choice.Original == "replace")
        {
            choice.Original = "keep";
        }

        Rebuild();
    }
}
