using System;
using Verse;

namespace RimHistory.Core
{
    /// <summary>Shared time conversion for the Eastern Zhou historical calendar.</summary>
    internal static class HistoricalCalendar
    {
        public const int StartingYearBce = 772;
        public const int DaysPerYear = 60;
        public const int DaysPerMonth = 5;
        public const int HoursPerDay = 24;
        public const int TicksPerDay = 60_000;
        public const int TicksPerHour = TicksPerDay / HoursPerDay;
        public const long TicksPerYear = (long)TicksPerDay * DaysPerYear;

        public static int YearBceAt(long absoluteTicks) =>
            StartingYearBce - (int)Math.Floor((double)absoluteTicks / TicksPerYear);

        public static long TicksAt(int historicalYear, int dayOfYear, int hourOfDay)
        {
            long daysFromStart = (long)(StartingYearBce - historicalYear) * DaysPerYear
                + dayOfYear - 1;
            return daysFromStart * TicksPerDay + (long)hourOfDay * TicksPerHour;
        }

        public static string FormatDate(long absoluteTicks)
        {
            long totalDays = (long)Math.Floor((double)absoluteTicks / TicksPerDay);
            long year = StartingYearBce - (long)Math.Floor((double)totalDays / DaysPerYear);
            long dayOfYear = totalDays - (long)Math.Floor((double)totalDays / DaysPerYear) * DaysPerYear;
            long month = dayOfYear / DaysPerMonth + 1;
            long day = dayOfYear % DaysPerMonth + 1;
            string yearLabel = year > 0 ? $"公元前{year}年" : $"公元{1 - year}年";
            return $"{yearLabel} {month}月{day}日";
        }

        public static string FormatDateTime(long absoluteTicks)
        {
            long dayIndex = (long)Math.Floor((double)absoluteTicks / TicksPerDay);
            long tickWithinDay = absoluteTicks - dayIndex * TicksPerDay;
            int hour = (int)(tickWithinDay / TicksPerHour);
            return FormatDate(absoluteTicks) + " " + hour + "时";
        }
    }
}
