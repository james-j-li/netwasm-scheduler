using System.Text;
using Scheduling.Recurrence;
using Scheduling.Sources;

namespace Scheduling.Demos.Tests;

/// <summary>0.7.0 part 2: iCalendar in and out (Scheduling.Ics), on samples written the way Google, Outlook and Apple write them.</summary>
public class IcsTests
{
    private static readonly IcsImportOptions Utc = new() { FindZone = Ics.SystemZone };

    private static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "IcsSamples", name));

    private static IcsEvent One(IcsImportResult r, string summary) => Assert.Single(r.Events, e => e.Summary == summary);

    [Fact]
    public void Google_export_reads_zones_all_day_events_escapes_folds_and_keeps_the_rule()
    {
        var r = Ics.Import(Sample("google.ics"), Utc);
        Assert.Equal("Workshop crew", r.CalendarName);
        Assert.Equal(4, r.Events.Count);

        // 09:00 in New York on 16 March 2027 is daylight time (from 14 March): 13:00 UTC.
        var survey = One(r, "Frame survey");
        Assert.Equal(new DateTime(2027, 3, 16, 13, 0, 0), survey.Start);
        Assert.Equal(TimeSpan.FromMinutes(150), survey.Duration);
        Assert.Equal("America/New_York", survey.TimeZoneId);
        Assert.Equal("Bring the drawings, the laser level and the spare blades.\nPark at the back gate.", survey.Description);
        Assert.Equal("Bay 2", survey.Location);
        Assert.Equal("5k2j9a7c1v3q8m0p4r6t@google.com", survey.Uid);

        var closed = One(r, "Site closed (inspection)");
        Assert.True(closed.AllDay);
        Assert.Equal(new DateTime(2027, 3, 19), closed.Start);
        Assert.Equal(new DateTime(2027, 3, 20), closed.End);

        var standup = One(r, "Monday stand-up");
        Assert.True(standup.HasRecurrence);
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO;COUNT=10", standup.RecurrenceRule);
        Assert.Equal(new[] { "20270329T080000", "20270405T080000" }, standup.ExceptionDates);
        Assert.Equal(new DateTime(2027, 3, 15, 12, 0, 0), standup.Start); // the first instance only; its alarm is skipped
        Assert.Contains(r.Warnings, w => w.Message.Contains("repeats") && w.Line > 0);

        // Without the system's zones (as in a browser): the file's VTIMEZONE gives the same times, either side of the change.
        var own = Ics.Import(Sample("google.ics"));
        Assert.Equal(r.Events.Select(e => e.Start), own.Events.Select(e => e.Start));
        var november = Ics.Import(Sample("google.ics").Replace("20270316T090000", "20271116T090000").Replace("20270316T113000", "20271116T113000"));
        Assert.Equal(new DateTime(2027, 11, 16, 14, 0, 0), One(november, "Frame survey").Start);

        var handover = One(r, "Handover; night shift");
        Assert.Equal(new DateTime(2027, 3, 17, 18, 0, 0), handover.Start);
        Assert.Equal("TENTATIVE", handover.Status);
    }

    [Fact]
    public void Outlook_export_uses_its_own_VTIMEZONE_skips_cancelled_and_to_dos_and_reads_folded_uids()
    {
        var r = Ics.Import(Sample("outlook.ics"), Utc);
        Assert.Equal(2, r.Events.Count);

        // "Fabrikam Standard Time" is no system zone: the file's VTIMEZONE (+01:00, +02:00 from the last Sunday of March).
        var call = One(r, "Supplier call – Gießerei Müller");
        Assert.Equal(new DateTime(2027, 7, 7, 8, 0, 0), call.Start);
        Assert.Equal(new DateTime(2027, 7, 7, 9, 0, 0), call.End);
        Assert.Equal("Meeting room \"Oak\"", call.Location); // quotes are text in a value
        Assert.StartsWith("040000008200E00074C5B7101A82E00800000000D0F5A3C1A2B7DB", call.Uid);
        Assert.EndsWith("C3F1B2E8A4D9C44F9E2B1A0D3C5F7E91", call.Uid);

        var shutdown = One(r, "Plant shutdown");
        Assert.True(shutdown.AllDay);
        Assert.Equal(TimeSpan.FromDays(5), shutdown.Duration);

        Assert.Contains(r.Warnings, w => w.Message.Contains("cancelled"));
        Assert.Contains(r.Warnings, w => w.Message.Contains("to-do"));

        // The same file in winter: standard time, +01:00.
        var winter = Ics.Import(Sample("outlook.ics").Replace("20270707T100000", "20270112T100000").Replace("20270707T110000", "20270112T110000"), Utc);
        Assert.Equal(new DateTime(2027, 1, 12, 9, 0, 0), One(winter, "Supplier call – Gießerei Müller").Start);

        // Kept as cancelled when asked.
        var all = Ics.Import(Sample("outlook.ics"), new IcsImportOptions { SkipCancelled = false });
        Assert.Equal("CANCELLED", One(all, "Quarterly review").Status);
    }

    [Fact]
    public void Apple_export_reads_floating_times_DURATION_and_milestones_with_LF_line_ends()
    {
        var r = Ics.Import(Sample("apple.ics"), new IcsImportOptions
        {
            // A host that knows its zones: London is +01:00 in May.
            FindZone = id => id == "Europe/London" ? _ => TimeSpan.FromHours(1) : null,
        });
        Assert.Equal(4, r.Events.Count);
        Assert.Empty(r.Warnings);
        Assert.Equal(new DateTime(2027, 5, 10, 9, 0, 0), One(r, "Floating fit-out").Start);
        var paint = One(r, "Paint test");
        Assert.Equal(new DateTime(2027, 5, 11, 13, 0, 0), paint.Start);
        Assert.Equal(TimeSpan.FromMinutes(105), paint.Duration);
        var expo = One(r, "Expo");
        Assert.True(expo.AllDay);
        Assert.Equal(new DateTime(2027, 5, 14), expo.End);
        var signOff = One(r, "Sign-off");
        Assert.Equal(TimeSpan.Zero, signOff.Duration);
    }

    [Fact]
    public void Broken_input_never_throws_and_says_what_it_left_out_by_line()
    {
        var r = Ics.Import(Sample("broken.ics"), Utc);
        var names = r.Events.Select(e => e.Summary).ToArray();
        Assert.Equal(new[] { "No UID", "First of two", "Second of two", "Backwards", "Bad duration", "Mystery zone", "Never ends" }, names);
        string Warn(string part) => Assert.Single(r.Warnings, w => w.Message.Contains(part)).ToString();
        Assert.StartsWith("Line 1: ", Warn("BEGIN:VCALENDAR").Replace("The text", "Line 1: The text"));
        Assert.StartsWith("Line 1: ", Warn("has no DTSTART"));
        Assert.StartsWith("Line 7: ", Warn("is not a date"));
        Assert.Contains("given nws-", Warn("has no UID"));
        Assert.Equal("twice#2", One(r, "Second of two").Uid);
        Assert.Equal(TimeSpan.Zero, One(r, "Backwards").Duration);
        Assert.Contains("DURATION", Warn("is not a duration"));
        Assert.Contains("Atlantis/Lost City", Warn("Unknown time zone"));
        Assert.Equal(new DateTime(2027, 6, 6, 9, 0, 0), One(r, "Mystery zone").Start);
        Assert.Contains("RECURRENCE-ID", Warn("one instance"));
        Assert.Contains("Not a property", Warn("Not a property"));
        Assert.Contains("no END:VEVENT", Warn("no END:VEVENT"));

        // The same UID made for the same event every time.
        Assert.Equal(One(r, "No UID").Uid, One(Ics.Import(Sample("broken.ics"), Utc), "No UID").Uid);
    }

    [Fact]
    public void Garbage_and_every_cut_of_a_real_file_never_throw()
    {
        var text = Sample("google.ics") + Sample("outlook.ics");
        for (var cut = 0; cut < text.Length; cut += 7)
        {
            var r = Ics.Import(text.Substring(0, cut), Utc);
            Assert.NotNull(r.Events);
        }

        var random = new Random(7);
        var chars = "BEGIN:VEVENT\r\nDTSTART;TZID=\"x\":2027T;:\\,\"END: \t";
        for (var i = 0; i < 300; i++)
        {
            var sb = new StringBuilder();
            for (var k = random.Next(400); k > 0; k--)
            {
                sb.Append(chars[random.Next(chars.Length)]);
            }

            Ics.Import(sb.ToString(), Utc);
        }

        Assert.Empty(Ics.Import(null!, Utc).Events);
    }

    private static Schedule Small(out int crew, out int van)
    {
        var s = new Schedule(WorkCalendar.Standard(), new DateTime(2027, 3, 15, 8, 0, 0));
        crew = s.AddResource("North crew, bay 1").Id;
        van = s.AddResource("Van; ünïcode 🚚").Id;
        s.AddEvent("Fit out", crew, TimeSpan.FromHours(4), new DateTime(2027, 3, 15, 8, 0, 0));
        s.AddEvent("Deliver: doors, frames\nand a long note that goes on well past the seventy-five octets a line may hold 🚚🚚", van, TimeSpan.FromHours(2), new DateTime(2027, 3, 16, 9, 0, 0));
        s.AddEvent("Later", crew, TimeSpan.FromHours(1), new DateTime(2027, 4, 20, 9, 0, 0));
        s.ScheduleAll();
        return s;
    }

    [Fact]
    public void Export_writes_utc_escaped_folded_lines_with_stable_uids_and_the_resource()
    {
        var s = Small(out _, out _);
        var stamp = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        var berlin = Ics.UtcOffsetIn(TimeZoneInfo.CreateCustomTimeZone("Plus1", TimeSpan.FromHours(1), "Plus1", "Plus1"));
        var options = new IcsExportOptions { UtcOffset = berlin, Stamp = stamp, CalendarName = "Crew, March" };
        var text = Ics.Export(s, new IcsRange(new DateTime(2027, 3, 15), new DateTime(2027, 3, 22)), options);

        Assert.Equal(text, Ics.Export(s, new IcsRange(new DateTime(2027, 3, 15), new DateTime(2027, 3, 22)), options));
        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", text);
        Assert.EndsWith("END:VCALENDAR\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        foreach (var line in text.Split("\r\n"))
        {
            Assert.True(Encoding.UTF8.GetByteCount(line) <= 75, line);
            Assert.False(line.Length > 0 && char.IsHighSurrogate(line[^1]), "a fold splits a character: " + line);
        }

        Assert.Contains("X-WR-CALNAME:Crew\\, March\r\n", text);
        Assert.Contains("UID:nws-0@netwasm-scheduler\r\n", text);
        Assert.Contains("DTSTART:20270315T070000Z\r\n", text);
        Assert.Contains("DTEND:20270315T110000Z\r\n", text);
        Assert.Contains("LOCATION:North crew\\, bay 1\r\n", text);
        Assert.Contains("X-NWS-RESOURCE:North crew\\, bay 1\r\n", text);
        Assert.Contains("DTSTAMP:20270301T120000Z\r\n", text);
        Assert.DoesNotContain("Later", text); // outside the range
        Assert.Equal(2, text.Split("BEGIN:VEVENT").Length - 1);

        // An offset function (as a browser page gives one) writes the same.
        Assert.Equal(text, Ics.Export(s, new IcsRange(new DateTime(2027, 3, 15), new DateTime(2027, 3, 22)), new IcsExportOptions { UtcOffset = _ => TimeSpan.FromHours(1), Stamp = stamp, CalendarName = "Crew, March" }));

        var noLocation = Ics.Export(s, null, new IcsExportOptions { UtcOffset = berlin, Stamp = stamp, Resource = IcsResourceField.Property });
        Assert.DoesNotContain("LOCATION:", noLocation);
        Assert.Contains("Later", noLocation);

        var back = Ics.Import(text, new IcsImportOptions { UtcOffset = berlin });
        var deliver = Assert.Single(back.Events, e => e.Summary.StartsWith("Deliver"));
        Assert.Equal(s.Events[1].Name, deliver.Summary);
        Assert.Equal("Van; ünïcode 🚚", deliver.Resource);
        Assert.Equal(s.Events[1].Start, deliver.Start);
    }

    [Fact]
    public void Round_trip_import_add_export_import_keeps_uids_names_times_and_resources()
    {
        var first = Ics.Import(Sample("google.ics"), Utc);
        var s = new Schedule(new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday), new DateTime(2027, 3, 1));
        var rows = new Dictionary<string, int>();
        var placed = Ics.AddTo(s, first.Events, e => rows.TryGetValue(e.Location ?? "Other", out var id) ? id : rows[e.Location ?? "Other"] = s.AddResource(e.Location ?? "Other").Id);
        Assert.Equal(4, placed.EventIds.Count);
        Assert.Same(placed, s.EventKeys);
        Assert.Equal("weekly-standup-77f1@google.com", placed.KeyOf(placed.EventIds[2]));

        var stamp = new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        var text = Ics.Export(s, null, new IcsExportOptions { Stamp = stamp });
        var second = Ics.Import(text, Utc);
        Assert.Empty(second.Warnings);
        foreach (var e in first.Events)
        {
            var again = Assert.Single(second.Events, x => x.Uid == e.Uid);
            Assert.Equal(e.Summary, again.Summary);
            Assert.Equal(e.Start, again.Start);
            Assert.Equal(e.End, again.End);
            Assert.Equal(e.Location ?? "Other", again.Resource);
        }

        // And out again: the same bytes.
        var s2 = new Schedule(s.Calendar, s.ProjectStart);
        var rows2 = new Dictionary<string, int>();
        Ics.AddTo(s2, second.Events, e => rows2.TryGetValue(e.Resource!, out var id) ? id : rows2[e.Resource!] = s2.AddResource(e.Resource!).Id);
        Assert.Equal(text, Ics.Export(s2, null, new IcsExportOptions { Stamp = stamp }));
    }

    [Fact]
    public void AddTo_uses_working_time_and_says_what_it_could_not_place()
    {
        var s = new Schedule(WorkCalendar.Standard(), new DateTime(2027, 3, 15));
        var crew = s.AddResource("Crew").Id;
        var r = Ics.Import(Sample("google.ics"), Utc);
        var placed = Ics.AddTo(s, r.Events, e => e.Location is null ? null : crew);
        Assert.Equal(2, placed.EventIds.Count); // the two with a LOCATION
        Assert.Equal(2, placed.Warnings.Count(w => w.Message.Contains("no resource")));
        var survey = s.Events[placed.EventIds[0]];
        Assert.Equal(TimeSpan.FromHours(2.5), survey.Work);
        Assert.Equal(new DateTime(2027, 3, 16, 13, 0, 0), survey.Start);
    }

    [Fact]
    public async Task IcsFeedSource_answers_ranges_from_one_read_with_resource_keys_and_warnings()
    {
        IReadOnlyList<IcsWarning>? told = null;
        var configured = new IcsFeedSource("cal")
        {
            Text = Sample("google.ics"),
            ImportOptions = Utc,
            DefaultResource = "Unplaced",
            OnWarnings = w => told = w,
        };
        var week = await configured.Fetch(new SourceRange(new DateTime(2027, 3, 15), new DateTime(2027, 3, 18)), CancellationToken.None);
        Assert.Equal(new[] { "Frame survey", "Monday stand-up", "Handover; night shift" }, week.Events.Select(e => e.Name).OrderBy(n => n == "Frame survey" ? 0 : n == "Monday stand-up" ? 1 : 2).ToArray());
        Assert.Equal("Bay 2", week.Events.Single(e => e.Name == "Frame survey").Resource);
        Assert.Equal("Unplaced", week.Events.Single(e => e.Name.StartsWith("Handover")).Resource);
        Assert.Equal("5k2j9a7c1v3q8m0p4r6t@google.com", week.Events.Single(e => e.Name == "Frame survey").Id);
        Assert.NotNull(told);
        Assert.Contains(told!, w => w.Message.Contains("repeats"));

        var friday = await configured.Fetch(new SourceRange(new DateTime(2027, 3, 19), new DateTime(2027, 3, 20)), CancellationToken.None);
        var closed = Assert.Single(friday.Events);
        Assert.Equal(TimeSpan.FromHours(8), closed.Work); // a day at AllDayWork
    }

    // ---- 0.7.0 part 3: repeating events ----------------------------------------------------------------

    private static string Describe(RecurringSeries x) =>
        x.Id + "|" + x.Name + "|" + x.ResourceId + "|" + x.Start.ToString("s") + "|" + x.Work + "|" + x.Rule
        + "|ex:" + string.Join(",", x.Exceptions.OrderBy(d => d).Select(d => d.ToString("s")))
        + "|rd:" + string.Join(",", x.ExtraDates.OrderBy(d => d).Select(d => d.ToString("s")))
        + "|ov:" + string.Join(",", x.Overrides.OrderBy(p => p.Key).Select(p => p.Key.ToString("s") + "=" + p.Value.Start?.ToString("s") + "/" + p.Value.Work + "/" + p.Value.Name + "/" + p.Value.ResourceId));

    [Fact]
    public void A_google_series_expands_without_its_exdates()
    {
        var r = Ics.Import(Sample("google.ics"), Utc);
        var s = new Schedule(new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), Enum.GetValues<DayOfWeek>()), new DateTime(2027, 3, 1));
        var rows = new Dictionary<string, int>();
        var set = new SeriesSet(s);
        Ics.AddTo(s, r, e => rows.TryGetValue(e.Location ?? "Other", out var id) ? id : rows[e.Location ?? "Other"] = s.AddResource(e.Location ?? "Other").Id, set);
        var standup = Assert.Single(set.Series, x => x.Name == "Monday stand-up");
        set.ShowRange(new DateTime(2027, 3, 1), new DateTime(2027, 7, 1));
        var held = s.Events.Where(e => !e.IsRemoved && e.SeriesId == standup.Id).Select(e => e.Start).OrderBy(d => d).ToList();
        Assert.Equal(8, held.Count); // COUNT=10, less two EXDATEs
        Assert.DoesNotContain(new DateTime(2027, 3, 29, 12, 0, 0), held);
        Assert.DoesNotContain(new DateTime(2027, 4, 5, 12, 0, 0), held);
        Assert.Equal(new DateTime(2027, 3, 15, 12, 0, 0), held[0]);
    }

    [Fact]
    public void Series_with_exclusions_extra_dates_and_changed_instances_round_trip()
    {
        var s = new Schedule(new WorkCalendar(TimeSpan.Zero, TimeSpan.FromHours(24), Enum.GetValues<DayOfWeek>()), new DateTime(2027, 3, 1));
        var a = s.AddResource("Bay 1").Id;
        var b = s.AddResource("Bay 2").Id;
        var set = new SeriesSet(s);
        var weekly = new RecurringSeries("weekly@test", "Inspection", a, new DateTime(2027, 3, 1, 9, 0, 0), TimeSpan.FromHours(2),
                RecurrenceRule.Weekly(new[] { DayOfWeek.Monday, DayOfWeek.Wednesday }, until: new DateTime(2027, 5, 31, 23, 59, 59)))
            .WithException(new DateTime(2027, 3, 10, 9, 0, 0))
            .WithExtraDates(new[] { new DateTime(2027, 3, 13, 10, 0, 0) })
            .WithOverride(new DateTime(2027, 3, 15, 9, 0, 0), new OccurrenceOverride { Start = new DateTime(2027, 3, 15, 13, 0, 0), Name = "Inspection (late)" })
            .WithOverride(new DateTime(2027, 3, 22, 9, 0, 0), new OccurrenceOverride { Work = TimeSpan.FromHours(3), ResourceId = b });
        var monthly = new RecurringSeries("monthly@test", "Count stock", b, new DateTime(2027, 3, 31, 16, 0, 0), TimeSpan.FromHours(1),
            RecurrenceRule.Parse("FREQ=MONTHLY;BYDAY=-1FR;COUNT=6"));
        set.AddSeries(weekly);
        set.AddSeries(monthly);
        s.AddEvent("One-off", a, TimeSpan.FromHours(1), new DateTime(2027, 3, 3, 14, 0, 0));
        s.ScheduleAll();
        set.ShowRange(new DateTime(2027, 3, 1), new DateTime(2027, 4, 1));

        var text = Ics.Export(s, set, options: new IcsExportOptions { Stamp = new DateTime(2027, 3, 1) });
        Assert.Contains("RRULE:FREQ=WEEKLY;BYDAY=MO,WE;UNTIL=20270531T235959Z", text);
        Assert.Contains("EXDATE:20270310T090000Z", text);
        Assert.Contains("RDATE:20270313T100000Z", text);
        Assert.Equal(2, text.Split("RECURRENCE-ID:").Length - 1);
        Assert.Equal(1, text.Split("SUMMARY:One-off").Length - 1);
        Assert.Equal(5, text.Split("BEGIN:VEVENT").Length - 1); // each series once and its two changed instances, not each occurrence

        var back = Ics.Import(text, Utc);
        var s2 = new Schedule(s.Calendar, s.ProjectStart);
        var rows = new Dictionary<string, int>();
        var set2 = new SeriesSet(s2);
        var placed = Ics.AddTo(s2, back, e => rows.TryGetValue(e.Resource!, out var id) ? id : rows[e.Resource!] = s2.AddResource(e.Resource!).Id, set2);
        Assert.Single(placed.EventIds);
        Assert.Equal(Describe(weekly), Describe(set2.Find("weekly@test")!));
        Assert.Equal(Describe(monthly), Describe(set2.Find("monthly@test")!));

        // The same occurrences, at the same times, once shown.
        set2.ShowRange(new DateTime(2027, 3, 1), new DateTime(2027, 4, 1));
        string Held(Schedule x) => string.Join("\n", x.Events.Where(e => !e.IsRemoved).OrderBy(e => e.Start).ThenBy(e => e.Name)
            .Select(e => e.Name + "|" + x.Resources[e.ResourceId].Name + "|" + e.Start.ToString("s") + "|" + e.End.ToString("s") + "|" + e.SeriesId + "|" + e.OccurrenceDate?.ToString("s")));
        Assert.Equal(Held(s), Held(s2));
    }

    [Fact]
    public void Series_json_round_trips_and_a_feed_answer_carries_series()
    {
        var series = new RecurringSeries("s1", "Check \"A\"", 3, new DateTime(2027, 3, 1, 9, 0, 0), TimeSpan.FromMinutes(90), RecurrenceRule.Parse("FREQ=MONTHLY;BYDAY=2TU;UNTIL=20271231T000000"))
            .WithException(new DateTime(2027, 4, 13, 9, 0, 0))
            .WithExtraDates(new[] { new DateTime(2027, 5, 2, 9, 0, 0) })
            .WithOverride(new DateTime(2027, 6, 8, 9, 0, 0), new OccurrenceOverride { Start = new DateTime(2027, 6, 8, 11, 0, 0), Work = TimeSpan.FromHours(2), Name = "Late" })
            .WithSkipNonWorking(true);
        var json = SeriesJson.Write(series, r => "row" + r);
        var back = Assert.Single(SeriesJson.Parse("[" + json + "]"));
        Assert.Equal("row3", back.Resource);
        Assert.True(back.Series.WithResource(3).SameAs(series), json);

        var feed = JsonFeedSource.Parse("{\"events\":[],\"series\":[" + json + ",{\"id\":\"bad\",\"rule\":\"\"}]}");
        Assert.Equal("s1", Assert.Single(feed.Series!).Series.Id);
    }
}
