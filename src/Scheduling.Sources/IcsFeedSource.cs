
namespace Scheduling.Sources;

/// <summary>
/// 0.7.0 part 2: events from an iCalendar (.ics) feed or text. A feed has no ranges to ask for, so the file is fetched once
/// (with the browser's fetch), read with <see cref="Ics.Import(string, IcsImportOptions?)"/>, kept, and each range is answered
/// from it; <see cref="Reload"/> forgets it. Each event's UID is its id; its resource key is <see cref="ResourceOf"/>'s answer,
/// else the <see cref="Ics.ResourceProperty"/> an export wrote, else LOCATION, else <see cref="DefaultResource"/>. What the import
/// could not read is in <see cref="Warnings"/>.
/// </summary>
public sealed class IcsFeedSource : EventSource
{
    private readonly string? _url;
    private string? _text;
    private IcsImportResult? _read;
    private Download? _pending;

    /// <summary>A feed at <paramref name="url"/>.</summary>
    public IcsFeedSource(string id, string url)
        : base(id) => _url = url ?? throw new ArgumentNullException(nameof(url));

    /// <summary>A calendar already in hand (pasted, or read from a file): set <see cref="Text"/>.</summary>
    public IcsFeedSource(string id)
        : base(id)
    {
    }

    /// <summary>A calendar already in hand, with the default options.</summary>
    public static IcsFeedSource FromText(string id, string text) => new(id) { Text = text };

    /// <summary>The feed's URL, or null for one made from text.</summary>
    public string? Url => _url;

    /// <summary>The calendar text, for a source made with <see cref="FromText"/>; setting it forgets what was read.</summary>
    public string? Text
    {
        get => _text;
        set
        {
            _text = value;
            _read = null;
        }
    }

    /// <summary>How the text is read (the time zone of the schedule, above all).</summary>
    public IcsImportOptions? ImportOptions { get; init; }

    /// <summary>The resource key for an event; null falls back as the summary says.</summary>
    public Func<IcsEvent, string?>? ResourceOf { get; init; }

    /// <summary>The key of events with no resource. Default "".</summary>
    public string DefaultResource { get; init; } = "";

    /// <summary>The work of an event; null: its length on the clock, or <see cref="AllDayWork"/> a day for an all-day one.</summary>
    public Func<IcsEvent, TimeSpan>? WorkOf { get; init; }

    /// <summary>The work of each day of an all-day event. Default 8 hours.</summary>
    public TimeSpan AllDayWork { get; init; } = TimeSpan.FromHours(8);

    /// <summary>Called each time the text has been read, with what the import could not read.</summary>
    public Action<IReadOnlyList<IcsWarning>>? OnWarnings { get; init; }

    /// <summary>The warnings of the last read (empty before it).</summary>
    public IReadOnlyList<IcsWarning> Warnings => _read?.Warnings ?? Array.Empty<IcsWarning>();

    /// <summary>The events of the last read (empty before it).</summary>
    public IReadOnlyList<IcsEvent> Events => _read?.Events ?? Array.Empty<IcsEvent>();

    /// <summary>Forgets the file: the next fetch reads it again (call <see cref="SourceLoader.Refetch(string)"/> after it).</summary>
    public void Reload()
    {
        _read = null;
        _pending = null;
    }

    public override async ValueTask<SourceResult> Fetch(SourceRange range, CancellationToken cancel)
    {
        var read = _read ?? await Read(cancel);
        var list = new List<SourceEvent>();
        foreach (var e in read.Events)
        {
            if (!(e.Start < range.End && (e.End > range.Start || (e.End == e.Start && e.Start >= range.Start))))
            {
                continue;
            }

            list.Add(new SourceEvent(e.Uid, e.Summary, ResourceOf?.Invoke(e) ?? e.Resource ?? e.Location ?? DefaultResource, e.Start, Work(e))
            {
                Tag = e,
            });
        }

        return new SourceResult(list);
    }

    private TimeSpan Work(IcsEvent e)
    {
        if (WorkOf is { } of)
        {
            return of(e);
        }

        return e.AllDay ? TimeSpan.FromTicks(AllDayWork.Ticks * Math.Max(1, (int)Math.Round(e.Duration.TotalDays))) : e.Duration;
    }

    private async Task<IcsImportResult> Read(CancellationToken cancel)
    {
        if (_url is null)
        {
            return Keep(Ics.Import(_text ?? "", ImportOptions));
        }

        // Ranges asked for together share one download. 0.9.2: the download is no caller's own: a caller that cancels stops
        // waiting for it, and it is aborted only when every caller waiting for it has cancelled.
        var d = _pending ??= Start(_url);
        d.Waiting++;
        try
        {
            if (cancel.CanBeCanceled && !d.Task.IsCompleted)
            {
                var stop = new TaskCompletionSource<IcsImportResult>();
                using (cancel.Register(() => stop.TrySetCanceled()))
                {
                    if (await Task.WhenAny(d.Task, stop.Task) != d.Task)
                    {
                        throw new OperationCanceledException(cancel);
                    }
                }
            }

            return Keep(await d.Task);
        }
        catch when (d.Task.IsFaulted || d.Task.IsCanceled)
        {
            // The download itself failed (or was aborted): the next fetch tries again.
            if (_pending == d)
            {
                _pending = null;
            }

            throw;
        }
        finally
        {
            if (--d.Waiting == 0 && !d.Task.IsCompleted)
            {
                d.Abort();
                if (_pending == d)
                {
                    _pending = null;
                }
            }
        }
    }

    private IcsImportResult Keep(IcsImportResult read)
    {
        if (_read != read)
        {
            _read = read;
            OnWarnings?.Invoke(read.Warnings);
        }

        return read;
    }

    private Download Start(string url)
    {
        var d = new Download(SourcesJs.NextRequest());
        SourcesJs.FetchText(url, d.Request, (ok, status, text) =>
        {
            if (ok > 0)
            {
                try
                {
                    d.Done.TrySetResult(Ics.Import(text, ImportOptions));
                }
                catch (Exception ex)
                {
                    d.Done.TrySetException(ex);
                }
            }
            else if (d.Aborted)
            {
                d.Done.TrySetCanceled();
            }
            else
            {
                d.Done.TrySetException(new InvalidOperationException("The calendar feed did not answer: " + status + "."));
            }
        });
        return d;
    }

    // One download of the feed, shared by the fetches waiting for it.
    private sealed class Download(int request)
    {
        public int Request { get; } = request;

        public TaskCompletionSource<IcsImportResult> Done { get; } = new();

        public Task<IcsImportResult> Task => Done.Task;

        public int Waiting { get; set; }

        public bool Aborted { get; private set; }

        public void Abort()
        {
            Aborted = true;
            SourcesJs.Abort(Request);
            Done.TrySetCanceled();
        }
    }
}
