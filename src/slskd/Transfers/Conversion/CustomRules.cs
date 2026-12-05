// <copyright file="CustomRules.cs" company="Robert S.">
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

namespace slskd.Transfers.Conversion;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using static slskd.Options.TransfersOptions;

/// <summary>
///     The custom target's rules: which source formats become which format. Read from the options in whichever of
///     their three forms is set, read from the one line the environment and the command line give, and checked.
/// </summary>
/// <remarks>
///     <para>
///         The one-line form, for <c>SLSKD_CONVERSION_RULES</c> and <c>--conversion-rules</c>: rules separated by
///         <c>;</c>, each <c>&lt;formats&gt; to &lt;format&gt;</c> followed by any of <c>sample_rate=&lt;Hz&gt;</c>,
///         <c>bit_depth=&lt;bits&gt;</c> and <c>bitrate=&lt;kbps&gt;</c>, separated by spaces; the source formats are
///         separated by commas. Case does not matter. <c>none</c> alone is no rules at all. So
///         <c>flac,wav to aiff bit_depth=24; aac to mp3 bitrate=256</c>.
///     </para>
///     <para>
///         Anything else is refused rather than guessed at: an empty rule, a word out of place, a setting that is not
///         one of the three or is given twice, a value that is not a whole number. What is read is then checked as a
///         list in slskd.yml is.
///     </para>
/// </remarks>
public static partial class CustomRules
{
    /// <summary>
    ///     The one-line form of no rules at all.
    /// </summary>
    public const string None = "none";

    /// <summary>
    ///     The settings a rule may have on one line, by the names slskd.yml gives them.
    /// </summary>
    public static readonly IReadOnlyList<string> Settings = ["sample_rate", "bit_depth", "bitrate"];

    /// <summary>
    ///     The rules in effect: <see cref="ConversionCustomOptions.Rules"/> where it names any, else
    ///     <see cref="ConversionCustomOptions.RulesLine"/> where it is set, else the single rule the older keys make. A
    ///     lossy rule's bitrate is filled in from <paramref name="bitrate"/> where it has none, and a lossless rule has
    ///     none. A line that cannot be read is no rules: the options' validation refuses it.
    /// </summary>
    /// <param name="custom">The custom target's options.</param>
    /// <param name="bitrate">The conversion's bitrate, for a lossy rule that names none.</param>
    /// <returns>The rules.</returns>
    public static ConversionRuleOptions[] InEffect(ConversionCustomOptions custom, int bitrate)
    {
        custom ??= new ConversionCustomOptions();

        ConversionRuleOptions[] rules;

        if (custom.Rules is { Length: > 0 })
        {
            rules = custom.Rules;
        }
        else if (!string.IsNullOrWhiteSpace(custom.RulesLine))
        {
            rules = Parse(custom.RulesLine, out _) ?? [];
        }
        else
        {
            rules = [new ConversionRuleOptions { From = custom.FromInEffect, Format = custom.Format, SampleRate = custom.SampleRate, BitDepth = custom.BitDepth }];
        }

        return rules
            .Where(rule => rule is not null)
            .Select(rule => new ConversionRuleOptions
            {
                From = rule.From ?? [],
                Format = rule.Format,
                SampleRate = rule.SampleRate,
                BitDepth = rule.BitDepth,
                Bitrate = AudioFormats.IsLossy(rule.Format) ? rule.Bitrate ?? bitrate : null,
            })
            .ToArray();
    }

    /// <summary>
    ///     Reads rules written on one line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="problem">Why it cannot be read, in words for the operator, when it cannot.</param>
    /// <returns>The rules, empty for <c>none</c>; or null when the line cannot be read.</returns>
    public static ConversionRuleOptions[] Parse(string line, out string problem)
    {
        problem = null;
        var text = line?.Trim() ?? string.Empty;

        if (text.Length == 0)
        {
            problem = $"it is empty; write {None} for no rules";
            return null;
        }

        if (string.Equals(text, None, StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var parts = text.Split(';');
        var rules = new List<ConversionRuleOptions>();

        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i].Trim();
            var n = i + 1;

            if (part.Length == 0)
            {
                problem = $"rule {n} is empty";
                return null;
            }

            var match = RuleSyntax().Match(part);

            if (!match.Success)
            {
                problem = $"rule {n}, '{part}', is not written as <formats> to <format>, then any of {string.Join(", ", Settings.Select(s => s + "=<number>"))}";
                return null;
            }

            var values = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (Capture setting in match.Groups["setting"].Captures)
            {
                var pair = setting.Value.Split('=', 2, StringSplitOptions.TrimEntries);
                var name = pair[0].ToLowerInvariant();

                if (!Settings.Contains(name))
                {
                    problem = $"rule {n} has '{pair[0]}', which is not one of {string.Join(", ", Settings)}";
                    return null;
                }

                if (!int.TryParse(pair[1], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                {
                    problem = $"rule {n} has {name}={pair[1]}, which is not a whole number";
                    return null;
                }

                if (!values.TryAdd(name, value))
                {
                    problem = $"rule {n} has {name} twice";
                    return null;
                }
            }

            rules.Add(new ConversionRuleOptions
            {
                From = match.Groups["from"].Value
                    .Split(',', StringSplitOptions.TrimEntries)
                    .Select(name => name.ToLowerInvariant())
                    .ToArray(),
                Format = match.Groups["format"].Value.ToLowerInvariant(),
                SampleRate = values.TryGetValue("sample_rate", out var rate) ? rate : null,
                BitDepth = values.TryGetValue("bit_depth", out var depth) ? depth : null,
                Bitrate = values.TryGetValue("bitrate", out var kbps) ? kbps : null,
            });
        }

        return rules.ToArray();
    }

    /// <summary>
    ///     What is wrong with some rules, in words for the operator; empty when nothing is. Each rule is checked as the
    ///     single rule's keys are, its bitrate besides, and no source format may be in two rules.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="field">The option they came from, to name in the words.</param>
    /// <returns>The problems.</returns>
    public static IEnumerable<string> Problems(IReadOnlyList<ConversionRuleOptions> rules, string field)
    {
        // which rule each source format is in, numbered from 1 as the operator counts them
        var owner = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            var n = i + 1;

            if (rule is null)
            {
                yield return $"Rule {n} of the {field} field is empty";
                continue;
            }

            var prefix = $"Rule {n} of the {field} field ({Describe(rule)}): ";

            foreach (var problem in ConversionTarget.Problems(rule.Format, rule.From, rule.SampleRate, rule.BitDepth))
            {
                yield return prefix + problem;
            }

            // a lossy file is never made lossless: such a rule would only ever leave its files as they are
            if (AudioFormats.Writable.Contains(rule.Format) && !AudioFormats.IsLossy(rule.Format))
            {
                var lossy = (rule.From ?? []).Where(AudioFormats.IsLossySource).ToArray();

                if (lossy.Length > 0)
                {
                    yield return prefix + $"{string.Join(", ", lossy)} {(lossy.Length == 1 ? "is" : "are")} lossy and cannot become {rule.Format}, which is lossless; convert lossy types to mp3 or aac, or leave them";
                }
            }

            if (rule.Bitrate is int kbps && AudioFormats.Writable.Contains(rule.Format))
            {
                if (!AudioFormats.IsLossy(rule.Format))
                {
                    yield return prefix + $"The Bitrate field does not apply to {rule.Format}, which is lossless; leave it unset";
                }
                else if (kbps < 96 || kbps > 320)
                {
                    yield return prefix + "The Bitrate field must be from 96 to 320 kbps";
                }
            }

            foreach (var twice in (rule.From ?? []).GroupBy(name => name).Where(names => names.Count() > 1))
            {
                yield return prefix + $"The From field names '{twice.Key}' twice";
            }

            foreach (var name in (rule.From ?? []).Distinct())
            {
                if (owner.TryGetValue(name, out var first))
                {
                    yield return $"The {field} field puts '{name}' in rule {first} ({Describe(rules[first - 1])}) and in rule {n} ({Describe(rule)}); a source format may be in one rule only";
                }
                else
                {
                    owner[name] = n;
                }
            }
        }
    }

    /// <summary>
    ///     A rule in a few words, as it is written on one line without its settings: "flac, wav to aiff".
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The words.</returns>
    public static string Describe(ConversionRuleOptions rule)
        => $"{string.Join(", ", rule?.From ?? [])} to {rule?.Format}";

    // the source formats, comma-separated; "to"; the format; then name=value settings, each after a space. Names are
    // letters, digits and underscores only, so nothing else slips through as one
    [GeneratedRegex(@"^(?<from>[a-z0-9]+(?:\s*,\s*[a-z0-9]+)*)\s+to\s+(?<format>[a-z0-9]+)(?:\s+(?<setting>[a-z_]+\s*=\s*[^\s=]+))*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RuleSyntax();
}
