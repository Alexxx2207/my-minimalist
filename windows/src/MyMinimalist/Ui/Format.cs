using System;
using System.Globalization;
using System.Linq;
using MyMinimalist.Core;

namespace MyMinimalist.Ui;

internal static class Format
{
    private static CultureInfo Culture => CultureInfo.CurrentCulture;

    /// <summary>"HH:mm" or "h:mm tt", following the Windows time format.</summary>
    public static string TimePattern => Culture.DateTimeFormat.ShortTimePattern.Contains('h') ? "h:mm tt" : "HH:mm";

    public static string Clock(DateTime time) => time.ToString(TimePattern, Culture);

    public static string Minute(int minute) => Clock(DateTime.Today.AddMinutes(minute));

    /// <summary>"17:00", "tomorrow 07:00" or "Mon 09:00".</summary>
    public static string Moment(DateTime at, DateTime now) => (at.Date - now.Date).Days switch
    {
        0 => Clock(at),
        1 => "tomorrow " + Clock(at),
        _ => DayShort(Schedule.IsoDay(at.DayOfWeek)) + " " + Clock(at),
    };

    public static string Days(Schedule schedule) => schedule.DayMask switch
    {
        Schedule.EveryDayMask => "Every day",
        Schedule.WeekdaysMask => "Weekdays",
        Schedule.WeekendMask => "Weekends",
        0 => "No days",
        _ => string.Join(", ", schedule.Days.Select(DayShort)),
    };

    /// <summary>Short day name for an ISO day (1 = Monday … 7 = Sunday).</summary>
    public static string DayShort(int isoDay) => Culture.DateTimeFormat.AbbreviatedDayNames[isoDay % 7];

    public static string ScheduleText(Schedule schedule)
    {
        var window = schedule.StartMinute == 0 && schedule.EndMinute == 0
            ? "all day"
            : $"{Minute(schedule.StartMinute)}–{Minute(schedule.EndMinute)}";
        return $"{Days(schedule)} · {window}";
    }

    public static string Date(long unixMilliseconds) =>
        DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).ToLocalTime().ToString("d MMM yyyy", Culture);

    public static string Site(string host) => host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
}
