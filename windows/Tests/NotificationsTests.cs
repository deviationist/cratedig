// <copyright file="NotificationsTests.cs" company="Robert S.">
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
using System.Text.Json;
using Xunit;

namespace Cratedig.Desktop.Tests;

/// <summary>The Mac's notification checks (macos/Checks/main.swift), for the Windows app's toasts.</summary>
public sealed class NotificationsTests
{
    private static readonly NotificationReading Quiet = Reading(4, ("ana", 1));

    private static NotificationReading Reading(int? finished, params (string User, int Count)[] unread)
        => new(finished, unread.ToDictionary(entry => entry.User, entry => entry.Count));

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static Note? FromPage(string json) => Notifications.FromPage(Json(json))?.Note;

    // ---- what a round of the status brings ----

    [Fact]
    public void The_first_look_brings_nothing_and_neither_does_nothing_new()
    {
        Assert.Empty(Notifications.Notes(null, Quiet));
        Assert.Empty(Notifications.Notes(Quiet, Quiet));
    }

    [Fact]
    public void Downloads_that_finished_since_are_counted()
        => Assert.Equal([new Note.DownloadsFinished(3)], Notifications.Notes(Quiet, Reading(7, ("ana", 1))));

    [Fact]
    public void A_server_that_started_again_counts_from_nothing()
    {
        Assert.Empty(Notifications.Notes(Quiet, Reading(0, ("ana", 1))));
        Assert.Empty(Notifications.Notes(Quiet, Reading(null, ("ana", 1))));
        Assert.Empty(Notifications.Notes(Reading(null, ("ana", 1)), Reading(9, ("ana", 1))));
    }

    [Fact]
    public void New_messages_from_one_person_and_from_several_together()
    {
        Assert.Equal([new Note.Messages(["ana"], 2)], Notifications.Notes(Quiet, Reading(4, ("ana", 3))));
        Assert.Equal([new Note.Messages(["bo", "cy"], 3)], Notifications.Notes(Quiet, Reading(4, ("cy", 2), ("ana", 1), ("bo", 1))));
    }

    [Fact]
    public void A_message_read_is_not_news()
        => Assert.Empty(Notifications.Notes(Quiet, Reading(4)));

    [Fact]
    public void Both_at_once_are_two_notes()
        => Assert.Equal(
            [new Note.DownloadsFinished(1), new Note.Messages(["ana"], 1)],
            Notifications.Notes(Quiet, Reading(5, ("ana", 2))));

    // ---- the words ----

    [Fact]
    public void A_download_or_how_many()
    {
        Assert.Equal("Download finished", new Note.DownloadsFinished(1).Title);
        Assert.Equal("3 downloads finished", new Note.DownloadsFinished(3).Title);
        Assert.Equal("In your downloads folder.", new Note.DownloadsFinished(3).Body);
    }

    [Fact]
    public void Who_wrote_and_how_many()
    {
        Assert.Equal("Message from ana", new Note.Messages(["ana"], 1).Title);
        Assert.Equal("4 messages from ana", new Note.Messages(["ana"], 4).Title);
        Assert.Null(new Note.Messages(["ana"], 4).Body);
        Assert.Equal("3 messages from 2 people", new Note.Messages(["cy", "bo"], 3).Title);
        Assert.Equal("bo, cy", new Note.Messages(["cy", "bo"], 3).Body);
    }

    [Fact]
    public void Conversions_ended_how_many_and_how_many_failed()
    {
        Assert.Equal("File converted", new Note.ConversionsEnded(1, 0).Title);
        Assert.Equal("4 files converted", new Note.ConversionsEnded(4, 0).Title);
        Assert.Equal("The originals are kept.", new Note.ConversionsEnded(4, 0).Body);
        Assert.Equal("3 converted, 1 failed", new Note.ConversionsEnded(3, 1).Title);
        Assert.Equal("Open Convert to see why one failed.", new Note.ConversionsEnded(3, 1).Body);
        Assert.Equal("Open Convert to see why they failed.", new Note.ConversionsEnded(3, 2).Body);
    }

    [Fact]
    public void Signed_out_says_why()
    {
        var note = new Note.SignedOut("ana signed in somewhere else, perhaps in Nicotine+ or SoulseekQt.");

        Assert.Equal("Signed out of Soulseek", note.Title);
        Assert.Equal("ana signed in somewhere else, perhaps in Nicotine+ or SoulseekQt.", note.Body);
    }

    [Fact]
    public void A_page_messages_kind_is_its_title_and_its_words_the_body()
    {
        Assert.Equal("Error", new Note.Page(PageNoteKind.Error, "The disk is full").Title);
        Assert.Equal("Warning", new Note.Page(PageNoteKind.Warning, "x").Title);
        Assert.Equal("Done", new Note.Page(PageNoteKind.Success, "x").Title);
        Assert.Equal("Note", new Note.Page(PageNoteKind.Info, "x").Title);
        Assert.Equal("The disk is full", new Note.Page(PageNoteKind.Error, "The disk is full").Body);
    }

    [Fact]
    public void A_burst_says_there_is_more_in_the_window()
    {
        Assert.Equal("More messages in cratedig", new Note.MoreFromPage().Title);
        Assert.Equal("Open the window to read them.", new Note.MoreFromPage().Body);
    }

    [Fact]
    public void The_notice_that_the_app_keeps_running_says_where_to_find_it()
    {
        Assert.Equal("cratedig is still running", new Note.StillRunning().Title);
        Assert.Equal("Find it under the arrow next to the clock. Quit from there.", new Note.StillRunning().Body);
        Assert.Equal(string.Empty, new Note.StillRunning().Opens);
    }

    [Fact]
    public void A_click_opens_the_page_it_is_about()
    {
        Assert.Equal("/chat", new Note.Messages(["ana"], 1).Opens);
        Assert.Equal("/downloads", new Note.DownloadsFinished(1).Opens);
        Assert.Equal("/convert", new Note.ConversionsEnded(3, 0).Opens);
        Assert.Equal(Note.AccountSettings, new Note.SignedOut("x").Opens);
        Assert.Equal(string.Empty, new Note.Page(PageNoteKind.Error, "x").Opens);
        Assert.Equal(string.Empty, new Note.MoreFromPage().Opens);

        // what a click opens is a section the window takes, or nothing
        Assert.True(PageSection.IsSectionPath("/chat") && PageSection.IsSectionPath("/downloads") && PageSection.IsSectionPath("/convert"));
    }

    [Fact]
    public void Notes_of_a_kind_are_grouped_together()
    {
        Assert.Equal("page", new Note.Page(PageNoteKind.Info, "x").Thread);
        Assert.Equal("page", new Note.MoreFromPage().Thread);
        Assert.Equal("downloads", new Note.DownloadsFinished(1).Thread);
        Assert.Equal("messages", new Note.Messages(["ana"], 1).Thread);
        Assert.Equal("account", new Note.SignedOut("x").Thread);
        Assert.Equal("conversions", new Note.ConversionsEnded(1, 0).Thread);
    }

    // ---- what the server says ----

    [Fact]
    public void Finished_downloads_are_read_from_the_metrics()
    {
        Assert.Equal(12, Notifications.FinishedDownloads("""{"downloads": {"completed": {"succeeded": 12}}}"""));
        Assert.Null(Notifications.FinishedDownloads(null));
        Assert.Null(Notifications.FinishedDownloads("{}"));
        Assert.Null(Notifications.FinishedDownloads("not json"));
        Assert.Null(Notifications.FinishedDownloads("""{"downloads": {"completed": {"succeeded": "12"}}}"""));
    }

    [Fact]
    public void Unread_messages_are_read_by_sender_and_none_is_not_unread()
    {
        var unread = Notifications.UnreadByUser(Json("""
            {"conversations": {"byUser": [{"username": "ana", "count": 2}, {"username": "bo", "count": 0}, {"count": 3}, "x"]}}
            """));

        Assert.Equal(new Dictionary<string, int> { ["ana"] = 2 }, unread);
        Assert.Empty(Notifications.UnreadByUser(Json("{}")));
        Assert.Empty(Notifications.UnreadByUser(Json("[]")));
    }

    [Fact]
    public void The_servers_state_carries_the_unread_messages()
    {
        var status = ServerStatus.Parse("""
            {"server": {"isLoggedIn": true}, "conversations": {"unAcknowledgedMessages": 3, "byUser": [{"username": "ana", "count": 3}]}}
            """)!;

        Assert.Equal(3, status.UnreadMessages);
        Assert.Equal(3, status.UnreadByUser["ana"]);
        Assert.Equal(0, ServerStatus.Parse("""{"server": {}}""")!.UnreadMessages);
    }

    [Fact]
    public void A_refusal_is_told_once_when_it_is_new()
    {
        Assert.Equal(
            new Note.SignedOut("ana signed in somewhere else, perhaps in Nicotine+ or SoulseekQt."),
            Notifications.SignedOut(hasAccount: true, "kicked", null, "ana"));
        Assert.Equal(
            new Note.SignedOut("Soulseek no longer accepts the password for ana."),
            Notifications.SignedOut(hasAccount: true, "login", "kicked", "ana"));

        Assert.Null(Notifications.SignedOut(hasAccount: true, "kicked", "kicked", "ana"));
        Assert.Null(Notifications.SignedOut(hasAccount: true, null, "kicked", "ana"));
        Assert.Null(Notifications.SignedOut(hasAccount: true, "something else", null, "ana"));
        Assert.Null(Notifications.SignedOut(hasAccount: false, "kicked", null, "ana"));
    }

    // ---- the page's toasts ----

    [Fact]
    public void A_toast_from_the_page_becomes_a_note_with_the_id_its_answer_goes_back_with()
    {
        var asked = Notifications.FromPage(Json("""{"action": "notify", "id": "t1", "kind": "error", "text": " The disk is full "}"""));

        Assert.Equal("t1", asked?.Id);
        Assert.Equal(new Note.Page(PageNoteKind.Error, "The disk is full"), asked?.Note);
    }

    [Theory]
    [InlineData("""{"id": "t1", "kind": "default", "text": "Hi"}""")]
    [InlineData("""{"id": "t1", "kind": "error", "text": "  "}""")]
    [InlineData("""{"kind": "error", "text": "Hi"}""")]
    [InlineData("""{"id": "", "kind": "error", "text": "Hi"}""")]
    [InlineData("""{"id": "t1", "kind": "error", "text": 4}""")]
    [InlineData("""{"id": 7, "kind": "error", "text": "Hi"}""")]
    [InlineData("""[]""")]
    public void An_unknown_kind_no_words_or_no_id_is_not_taken(string json)
        => Assert.Null(FromPage(json));

    [Fact]
    public void An_id_too_long_is_not_taken()
        => Assert.Null(FromPage($$"""{"id": "{{new string('x', 65)}}", "kind": "error", "text": "Hi"}"""));

    [Fact]
    public void A_long_message_is_cut_and_says_so()
    {
        var body = FromPage($$"""{"id": "t1", "kind": "warning", "text": "{{new string('a', 400)}}"}""")!.Body!;

        Assert.Equal(Note.LongestPageText, body.Length);
        Assert.EndsWith("\u2026", body);
    }

    [Fact]
    public void A_cut_never_leaves_half_a_character()
    {
        // 298 letters, then characters that take two: the cut falls inside one
        var text = new string('a', 298) + string.Concat(Enumerable.Repeat("\U0001F3B5", 10));
        var body = FromPage(JsonSerializer.Serialize(new { id = "t1", kind = "info", text }))!.Body!;

        Assert.Equal(new string('a', 298) + "\u2026", body);
    }

    [Fact]
    public void The_pages_messages_are_requests_the_shell_takes()
    {
        Assert.Equal(
            new PageRequest.Notify("note-1", new Note.Page(PageNoteKind.Success, "Saved")),
            PageMessages.Parse("""{"action": "notify", "id": "note-1", "kind": "success", "text": "Saved"}"""));
        Assert.Null(PageMessages.Parse("""{"action": "notify", "kind": "success", "text": "Saved"}"""));
        Assert.IsType<PageRequest.NotificationsAsked>(PageMessages.Parse("""{"action": "notifications"}"""));
    }

    [Fact]
    public void Conversions_ended_come_with_or_without_an_id()
    {
        Assert.Equal(
            new PageRequest.ConversionsEnded(new Note.ConversionsEnded(3, 1), "note-2"),
            PageMessages.Parse("""{"action": "conversionsEnded", "converted": 3, "failed": 1, "id": "note-2"}"""));
        Assert.Equal(
            new PageRequest.ConversionsEnded(new Note.ConversionsEnded(2, 0), null),
            PageMessages.Parse("""{"action": "conversionsEnded", "converted": 2, "failed": 0}"""));

        // what does not read as a count is none, and an id out of bounds is no id
        Assert.Equal(
            new PageRequest.ConversionsEnded(new Note.ConversionsEnded(0, 0), null),
            PageMessages.Parse($$"""{"action": "conversionsEnded", "converted": "3", "failed": -2, "id": "{{new string('x', 65)}}"}"""));
    }

    // ---- the burst limit ----

    [Fact]
    public void The_burst_limit_sends_the_first_says_more_once_and_starts_over_a_minute_on()
    {
        var limit = new PageLimit();
        var burst = DateTimeOffset.UnixEpoch;

        Assert.Equal(PageVerdict.Send, limit.Admit("a", burst));
        Assert.Equal(PageVerdict.Send, limit.Admit("b", burst.AddSeconds(1)));

        // the same words again a moment later are not sent twice
        Assert.Equal(PageVerdict.AlreadySaid, limit.Admit("a", burst.AddSeconds(2)));

        // past the most in a minute: one note that there is more, then the window keeps the rest
        Assert.Equal(PageVerdict.Send, limit.Admit("c", burst.AddSeconds(3)));
        Assert.Equal(PageVerdict.TooManySayMore, limit.Admit("d", burst.AddSeconds(4)));
        Assert.Equal(PageVerdict.TooMany, limit.Admit("e", burst.AddSeconds(5)));

        // a minute on, a message is sent again
        Assert.Equal(PageVerdict.Send, limit.Admit("f", burst.AddSeconds(61)));

        // and after a quiet while, a new burst says there is more again
        Assert.Equal(PageVerdict.Send, limit.Admit("a", burst.AddSeconds(200)));
        Assert.Equal(PageVerdict.Send, limit.Admit("g", burst.AddSeconds(201)));
        Assert.Equal(PageVerdict.Send, limit.Admit("h", burst.AddSeconds(202)));
        Assert.Equal(PageVerdict.TooManySayMore, limit.Admit("i", burst.AddSeconds(203)));
    }

    // ---- what is sent, and when ----

    private sealed class FakeToasts : IToasts
    {
        public bool Allowed { get; set; } = true;

        public List<Note> Shown { get; } = [];

        public void Show(Note note) => Shown.Add(note);
    }

    private sealed class Scene
    {
        public FakeToasts Toasts { get; } = new();

        public bool Looking { get; set; }

        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

        public Notifier Notifier => notifier ??= new Notifier(Toasts, () => Looking, () => Now);

        private Notifier? notifier;
    }

    [Fact]
    public void What_a_round_brings_is_sent_while_nobody_is_looking()
    {
        var scene = new Scene();

        scene.Notifier.Read(Quiet);
        Assert.Empty(scene.Toasts.Shown);

        scene.Notifier.Read(Reading(6, ("ana", 2)));
        Assert.Equal([new Note.DownloadsFinished(2), new Note.Messages(["ana"], 1)], scene.Toasts.Shown);
    }

    [Fact]
    public void Nothing_is_sent_while_the_window_is_looked_at_and_it_is_not_sent_later_either()
    {
        var scene = new Scene { Looking = true };

        scene.Notifier.Read(Quiet);
        scene.Notifier.Read(Reading(6, ("ana", 2)));
        Assert.False(scene.Notifier.Send(new Note.SignedOut("x")));

        scene.Looking = false;
        scene.Notifier.Read(Reading(6, ("ana", 2)));
        Assert.Empty(scene.Toasts.Shown);
    }

    [Fact]
    public void Nothing_is_sent_where_windows_has_the_apps_notifications_off()
    {
        var scene = new Scene();
        scene.Toasts.Allowed = false;

        Assert.False(scene.Notifier.Allowed);
        Assert.False(scene.Notifier.Send(new Note.DownloadsFinished(1)));
        Assert.False(scene.Notifier.SendForPage(new Note.Page(PageNoteKind.Error, "x")));
        Assert.Empty(scene.Toasts.Shown);

        // switched on again in Windows' settings: the next one goes out
        scene.Toasts.Allowed = true;
        Assert.True(scene.Notifier.Send(new Note.DownloadsFinished(1)));
    }

    [Fact]
    public void The_pages_message_is_answered_with_whether_it_went_out()
    {
        var scene = new Scene();

        Assert.True(scene.Notifier.SendForPage(new Note.Page(PageNoteKind.Error, "The disk is full")));
        Assert.Equal([new Note.Page(PageNoteKind.Error, "The disk is full")], scene.Toasts.Shown);

        // in focus: the page shows its own toast
        scene.Looking = true;
        Assert.False(scene.Notifier.SendForPage(new Note.Page(PageNoteKind.Error, "Another")));
        Assert.Single(scene.Toasts.Shown);
    }

    [Fact]
    public void A_burst_from_the_page_is_three_notes_and_one_that_says_there_is_more()
    {
        var scene = new Scene();
        Note Message(string text) => new Note.Page(PageNoteKind.Error, text);

        Assert.True(scene.Notifier.SendForPage(Message("a")));
        Assert.True(scene.Notifier.SendForPage(Message("b")));

        // said a moment ago: counted as sent, so the window does not show it either, and not sent twice
        Assert.True(scene.Notifier.SendForPage(Message("a")));

        Assert.True(scene.Notifier.SendForPage(Message("c")));
        Assert.False(scene.Notifier.SendForPage(Message("d")));
        Assert.False(scene.Notifier.SendForPage(Message("e")));

        Assert.Equal([Message("a"), Message("b"), Message("c"), new Note.MoreFromPage()], scene.Toasts.Shown);

        // a minute on, the page's messages go out again
        scene.Now = scene.Now.AddSeconds(61);
        Assert.True(scene.Notifier.SendForPage(Message("f")));
    }

    [Fact]
    public void Conversions_ended_are_not_held_to_the_pages_limit()
    {
        var scene = new Scene();
        foreach (var text in new[] { "a", "b", "c", "d" })
        {
            scene.Notifier.SendForPage(new Note.Page(PageNoteKind.Info, text));
        }

        Assert.True(scene.Notifier.SendForPage(new Note.ConversionsEnded(2, 0)));
    }

    // ---- whether Windows lets them through ----

    [Fact]
    public void Missing_switches_mean_allowed_as_a_new_app_is()
    {
        Assert.Equal("Enabled", NotificationsAllowed.Decide(null, null, null));
        Assert.Equal("Enabled", NotificationsAllowed.Decide(1, null, null));
        Assert.Equal("Enabled", NotificationsAllowed.Decide(1, 1, string.Empty));
        Assert.True(NotificationsAllowed.Allows(NotificationsAllowed.Decide(null, 1, null)));
    }

    [Fact]
    public void Every_apps_toasts_switched_off_is_the_global_switch()
    {
        Assert.Equal("DisabledForApplication", NotificationsAllowed.Decide(0, null, null));
        Assert.Equal("DisabledForApplication", NotificationsAllowed.Decide(0, 1, "Enabled"));
        Assert.Equal("DisabledForApplication", NotificationsAllowed.Decide(0, 0, null));
        Assert.False(NotificationsAllowed.Allows(NotificationsAllowed.Decide(0, 1, null)));
    }

    [Fact]
    public void The_app_switched_off_is_the_users_own_switch()
    {
        Assert.Equal("DisabledForUser", NotificationsAllowed.Decide(null, 0, null));
        Assert.Equal("DisabledForUser", NotificationsAllowed.Decide(1, 0, "Enabled"));
        Assert.False(NotificationsAllowed.Allows(NotificationsAllowed.Decide(1, 0, null)));
    }

    [Fact]
    public void A_notifier_that_can_be_read_and_says_no_is_believed()
    {
        Assert.Equal("DisabledByGroupPolicy", NotificationsAllowed.Decide(1, 1, "DisabledByGroupPolicy"));
        Assert.False(NotificationsAllowed.Allows(NotificationsAllowed.Decide(null, null, "DisabledByGroupPolicy")));
        Assert.Equal("Enabled", NotificationsAllowed.Decide(null, null, "Enabled"));
    }

    // ---- the toast itself ----

    [Fact]
    public void A_toast_has_its_title_its_line_and_what_a_click_opens()
        => Assert.Equal(
            """<toast launch="/downloads"><visual><binding template="ToastGeneric"><text>2 downloads finished</text><text>In your downloads folder.</text></binding></visual></toast>""",
            ToastContent.Xml(new Note.DownloadsFinished(2)));

    [Fact]
    public void A_toast_without_a_line_has_only_its_title()
        => Assert.Equal(
            """<toast launch="/chat"><visual><binding template="ToastGeneric"><text>Message from ana</text></binding></visual></toast>""",
            ToastContent.Xml(new Note.Messages(["ana"], 1)));

    [Fact]
    public void A_name_or_words_that_read_as_markup_stay_words()
    {
        var xml = ToastContent.Xml(new Note.Messages(["<a&b>\"'"], 1));
        Assert.Contains("<text>Message from &lt;a&amp;b&gt;\"'</text>", xml);

        var page = ToastContent.Xml(new Note.Page(PageNoteKind.Error, "</text></binding><actions/>\u0001\uFFFF ok \U0001F3B5 \uD83C"));
        Assert.Contains("<text>&lt;/text&gt;&lt;/binding&gt;&lt;actions/&gt; ok \U0001F3B5 </text>", page);

        // and it still reads as one toast
        var read = System.Xml.Linq.XElement.Parse(page);
        Assert.Equal(2, read.Descendants("text").Count());
    }
}
