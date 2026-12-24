using System.Globalization;
using GreatCompany.Data.Models.Personnel;

namespace GreatCompany.Data.Personnel;

public static class TimesheetRules {
	public const int DayOffLimit = 4;
	public const int FullDayMinutes = 8 * 60;

	public static int? PayrollMinutes(int? actualMinutes, decimal? thresholdHours) =>
		actualMinutes is int minutes && thresholdHours is decimal threshold && minutes >= threshold * 60
			? Math.Max(minutes, FullDayMinutes)
			: actualMinutes;

	public static bool IsWorkingDay(DateTime date, CalendarDayType? type) => type switch {
		CalendarDayType.Working or CalendarDayType.Shortened => true,
		CalendarDayType.DayOff or CalendarDayType.Holiday => false,
		_ => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
	};

	public static int UsedDaysOff(IEnumerable<TimesheetEvent> events, int year, IReadOnlyDictionary<DateTime, CalendarDayType> calendar) {
		var first = new DateTime(year, 1, 1);
		var last = new DateTime(year, 12, 31);
		var used = 0;
		foreach(var item in events.Where(x => x.Kind == TimesheetEventKind.DayOff)) {
			var from = item.StartDate < first ? first : item.StartDate;
			var to = item.EndDate > last ? last : item.EndDate;
			for(var date = from; date <= to; date = date.AddDays(1)) {
				if(IsWorkingDay(date, calendar.TryGetValue(date, out var type) ? type : null))
					used++;
			}
		}
		return used;
	}

	public static string FormatMinutes(int minutes) => $"{minutes / 60}:{minutes % 60:00}";

	public static bool TryParseMinutes(string? input, out int minutes, int maxHours = 24) {
		minutes = 0;
		var parts = input?.Trim().Split(':');
		if(parts is [var value]) {
			if(!decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
				CultureInfo.InvariantCulture, out var decimalHours) || decimalHours > maxHours)
				return false;

			minutes = (int)Math.Round(decimalHours * 60, MidpointRounding.AwayFromZero);
			return true;
		}

		if(parts is not { Length: 2 } || parts[1].Length != 2
			|| !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var hours)
			|| !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var remainder)
			|| remainder >= 60 || hours > maxHours || (hours == maxHours && remainder != 0))
			return false;

		minutes = hours * 60 + remainder;
		return true;
	}
}
