namespace MyMinimalist.Core;

public enum RuleKind { Lifetime, Schedule }

/// <summary>
/// A daily time window.
///
/// Days are ISO day numbers (1 = Monday … 7 = Sunday) on which the window <em>starts</em>.
/// When <see cref="EndMinute"/> &lt;= <see cref="StartMinute"/> the window runs past midnight into the next day;
/// when they are equal it lasts exactly 24 hours (00:00–00:00 = the whole day).
/// </summary>
public sealed record Schedule
{
    public const int MinutesPerDay = 24 * 60;
    public const int WeekdaysMask = 0b0011111;
    public const int WeekendMask = 0b1100000;
    public const int EveryDayMask = 0b1111111;

    public static readonly IReadOnlyList<int> Weekdays = [1, 2, 3, 4, 5];
    public static readonly IReadOnlyList<int> EveryDay = [1, 2, 3, 4, 5, 6, 7];

    public Schedule(IEnumerable<int> days, int startMinute, int endMinute)
    {
        if (startMinute is < 0 or >= MinutesPerDay) throw new ArgumentOutOfRangeException(nameof(startMinute));
        if (endMinute is < 0 or >= MinutesPerDay) throw new ArgumentOutOfRangeException(nameof(endMinute));
        var mask = 0;
        foreach (var day in days)
        {
            if (day is < 1 or > 7) throw new ArgumentOutOfRangeException(nameof(days), "Days must be ISO day numbers.");
            mask |= 1 << (day - 1);
        }
        DayMask = mask;
        StartMinute = startMinute;
        EndMinute = endMinute;
    }

    /// <summary>Bit (day - 1) is set for each ISO day the window starts on.</summary>
    public int DayMask { get; }

    public int StartMinute { get; }

    public int EndMinute { get; }

    public IReadOnlyList<int> Days => EveryDay.Where(HasDay).ToArray();

    public bool HasDay(int isoDay) => (DayMask & (1 << (isoDay - 1))) != 0;

    private bool CrossesMidnight => EndMinute <= StartMinute;

    public bool IsActive(DateTime at)
    {
        var minute = at.Hour * 60 + at.Minute;
        var today = IsoDay(at.DayOfWeek);
        var yesterday = today == 1 ? 7 : today - 1;
        return CrossesMidnight
            ? (HasDay(today) && minute >= StartMinute) || (HasDay(yesterday) && minute < EndMinute)
            : HasDay(today) && minute >= StartMinute && minute < EndMinute;
    }

    /// <summary>Sorted moments after <paramref name="from"/> (looking ~9 days ahead) where this schedule may switch on or off.</summary>
    public IReadOnlyList<DateTime> BoundariesAfter(DateTime from)
    {
        var result = new List<DateTime>();
        var firstDate = from.Date.AddDays(-1);
        for (var offset = 0; offset <= 9; offset++)
        {
            var date = firstDate.AddDays(offset);
            if (!HasDay(IsoDay(date.DayOfWeek))) continue;
            var start = date.AddMinutes(StartMinute);
            var end = CrossesMidnight ? date.AddDays(1).AddMinutes(EndMinute) : date.AddMinutes(EndMinute);
            if (start > from) result.Add(start);
            if (end > from) result.Add(end);
        }
        result.Sort();
        return result;
    }

    /// <summary>When the window running at <paramref name="from"/> ends (back-to-back windows merged); null if inactive or never ending.</summary>
    public DateTime? ActiveUntil(DateTime from)
    {
        if (!IsActive(from)) return null;
        foreach (var boundary in BoundariesAfter(from))
        {
            if (!IsActive(boundary)) return boundary;
        }
        return null;
    }

    /// <summary>When the next window starts; null if one is running right now or the schedule has no days.</summary>
    public DateTime? NextStart(DateTime from)
    {
        if (IsActive(from)) return null;
        foreach (var boundary in BoundariesAfter(from))
        {
            if (IsActive(boundary)) return boundary;
        }
        return null;
    }

    public static int IsoDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;
}

/// <summary>
/// One blocking rule: every website in <see cref="Domains"/> (and all their subdomains), every YouTube channel in
/// <see cref="Channels"/>, and YouTube Shorts if <see cref="BlockShorts"/>, are blocked, either forever
/// (<see cref="RuleKind.Lifetime"/>) or during <see cref="Schedule"/>.
/// </summary>
public sealed record Rule
{
    private readonly string[] domains = [];
    private readonly string[] channels = [];

    public Rule(
        string id, string name, RuleKind kind, Schedule? schedule, IEnumerable<string> domains, long createdAt,
        IEnumerable<string>? channels = null, bool blockShorts = false)
    {
        if (kind == RuleKind.Schedule && schedule is null)
        {
            throw new ArgumentException("A scheduled rule needs a schedule.", nameof(schedule));
        }
        Id = id;
        Name = name;
        Kind = kind;
        Schedule = kind == RuleKind.Schedule ? schedule : null;
        Domains = domains.ToArray();
        Channels = channels?.ToArray() ?? [];
        BlockShorts = blockShorts;
        CreatedAt = createdAt;
    }

    public string Id { get; init; }

    public string Name { get; init; }

    public RuleKind Kind { get; init; }

    /// <summary>Null for lifetime rules.</summary>
    public Schedule? Schedule { get; init; }

    /// <summary>Distinct and sorted, so two rules with the same sites compare equal.</summary>
    public IReadOnlyList<string> Domains
    {
        get => domains;
        init => domains = value.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// YouTube channels, as names or @handles (see <see cref="YouTube"/>). One entry per channel, sorted.
    /// </summary>
    public IReadOnlyList<string> Channels
    {
        get => channels;
        init => channels = value
            .DistinctBy(channel => YouTube.Key(channel) ?? channel, StringComparer.Ordinal)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ThenBy(channel => channel, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>YouTube's Shorts player (youtube.com/shorts/…). The rest of YouTube keeps working.</summary>
    public bool BlockShorts { get; init; }

    /// <summary>Unix time in milliseconds.</summary>
    public long CreatedAt { get; init; }

    public bool IsEmpty => domains.Length == 0 && channels.Length == 0 && !BlockShorts;

    public bool Equals(Rule? other) =>
        other is not null &&
        Id == other.Id &&
        Name == other.Name &&
        Kind == other.Kind &&
        EqualityComparer<Schedule?>.Default.Equals(Schedule, other.Schedule) &&
        domains.AsSpan().SequenceEqual(other.domains) &&
        channels.AsSpan().SequenceEqual(other.channels) &&
        BlockShorts == other.BlockShorts &&
        CreatedAt == other.CreatedAt;

    public override int GetHashCode() =>
        HashCode.Combine(Id, Name, Kind, Schedule, domains.Length, channels.Length, BlockShorts, CreatedAt);
}
