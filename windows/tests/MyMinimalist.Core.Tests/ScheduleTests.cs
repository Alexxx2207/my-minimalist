using MyMinimalist.Core;

namespace MyMinimalist.Core.Tests;

public class ScheduleTests
{
    // 2026-12-07 is a Monday.
    private static DateTime At(int day, int hour, int minute = 0) => new(2026, 12, 6 + day, hour, minute, 0);

    private readonly Schedule workHours = new(Schedule.Weekdays, 9 * 60, 17 * 60);
    private readonly Schedule nights = new([5], 22 * 60, 6 * 60); // Friday 22:00 → Saturday 06:00
    private readonly Schedule allDay = new([1], 0, 0);

    [Fact]
    public void SameDayWindow()
    {
        Assert.False(workHours.IsActive(At(1, 8, 59)));
        Assert.True(workHours.IsActive(At(1, 9, 0)));
        Assert.True(workHours.IsActive(At(1, 16, 59)));
        Assert.False(workHours.IsActive(At(1, 17, 0)));
        Assert.False(workHours.IsActive(At(6, 12))); // Saturday
    }

    [Fact]
    public void WindowPastMidnightBelongsToItsStartDay()
    {
        Assert.True(nights.IsActive(At(5, 23)));     // Friday night
        Assert.True(nights.IsActive(At(6, 5, 59)));  // early Saturday
        Assert.False(nights.IsActive(At(6, 6)));
        Assert.False(nights.IsActive(At(5, 3)));     // early Friday: Thursday isn't selected
    }

    [Fact]
    public void EqualStartAndEndMeansWholeDay()
    {
        Assert.True(allDay.IsActive(At(1, 0)));
        Assert.True(allDay.IsActive(At(1, 23, 59)));
        Assert.False(allDay.IsActive(At(2, 0)));
    }

    [Fact]
    public void ActiveUntilAndNextStart()
    {
        Assert.Equal(At(1, 17), workHours.ActiveUntil(At(1, 10)));
        Assert.Null(workHours.ActiveUntil(At(1, 18)));
        Assert.Equal(At(2, 9), workHours.NextStart(At(1, 18)));
        Assert.Equal(At(8, 9), workHours.NextStart(At(5, 18))); // Friday evening → next Monday
        Assert.Equal(At(6, 6), nights.ActiveUntil(At(5, 23)));
    }

    [Fact]
    public void BackToBackWindowsMerge()
    {
        var everyDayAllDay = new Schedule(Schedule.EveryDay, 0, 0);
        Assert.Null(everyDayAllDay.ActiveUntil(At(1, 12))); // never ends within the look-ahead
        var weekdaysAllDay = new Schedule(Schedule.Weekdays, 0, 0);
        Assert.Equal(At(6, 0), weekdaysAllDay.ActiveUntil(At(1, 12)));
    }

    [Fact]
    public void SchedulesCompareByValue()
    {
        Assert.Equal(new Schedule([5, 1, 3], 60, 120), new Schedule([1, 3, 5], 60, 120));
        Assert.NotEqual(new Schedule([1], 60, 120), new Schedule([1], 60, 121));
        Assert.Equal(Schedule.WeekdaysMask, workHours.DayMask);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, workHours.Days);
    }

    [Fact]
    public void RejectsOutOfRangeValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Schedule([0], 0, 60));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Schedule([1], 0, Schedule.MinutesPerDay));
    }
}
