using GreatCompany.Data.Models.Personnel;
using NHibernate;
using NHibernate.Linq;
using QS.Utilities.Enums;

namespace GreatCompany.Data.Personnel;

public record TimesheetDate(DateTime Date, CalendarDayType? DayType) {
	public bool IsWorkingDay => TimesheetRules.IsWorkingDay(Date, DayType);
}

public record TimesheetCell(int? ManualMinutes, int? RecordedMinutes, TimesheetEvent? Event, bool IsWorkingDay,
	decimal? PayrollThresholdHours = null) {
	public IReadOnlyList<(string? ProjectName, int Minutes)> ProjectHours { get; init; } = [];

	public int? Minutes => ManualMinutes ?? RecordedMinutes;
	public int? PayrollMinutes => Event?.Kind == TimesheetEventKind.DayOff && IsWorkingDay
		? TimesheetRules.FullDayMinutes
		: TimesheetRules.PayrollMinutes(Minutes, PayrollThresholdHours);

	public static TimesheetCell FromHours(IEnumerable<TimesheetEntry> hours, TimesheetEvent? timesheetEvent, bool isWorkingDay,
		decimal? payrollThresholdHours = null) {
		int? manual = null;
		var projectMinutes = new Dictionary<(int? Id, string? Name), int>();
		foreach(var entry in hours) {
			if(entry.IsManualOverride) {
				manual = entry.Minutes;
			} else {
				var project = (entry.Project?.Id, entry.Project?.Name);
				projectMinutes[project] = projectMinutes.GetValueOrDefault(project) + entry.Minutes;
			}
		}
		int? recorded = projectMinutes.Count == 0 ? null : projectMinutes.Values.Sum();
		return new TimesheetCell(manual, recorded, timesheetEvent, isWorkingDay, payrollThresholdHours) {
			ProjectHours = projectMinutes.OrderBy(p => p.Key.Name == null).ThenBy(p => p.Key.Name)
				.Select(p => (p.Key.Name, p.Value)).ToArray()
		};
	}

	public string GetText(bool showPayrollHours) {
		var value = showPayrollHours ? PayrollMinutes : Minutes;
		var time = value is int minutes ? TimesheetRules.FormatMinutes(minutes) : null;
		if(Event == null)
			return time ?? (IsWorkingDay ? "" : "В");

		var code = Event.Kind.GetEnumShortTitle();
		return time == null ? code : $"{code}\n{time}";
	}
}

public record TimesheetRow(int EmployeeId, string Name, bool IsArchived, int UsedDaysOff, IReadOnlyList<TimesheetCell> Cells) {
	public bool HasPayrollAccrual { get; init; }
	public string Total => TimesheetRules.FormatMinutes(Cells.Sum(cell => cell.Minutes ?? 0));
	public string PayrollTotal => TimesheetRules.FormatMinutes(Cells.Sum(cell => cell.PayrollMinutes ?? 0));
}

public record Timesheet(IReadOnlyList<TimesheetDate> Dates, IReadOnlyList<TimesheetRow> Rows) {
	public static Timesheet Empty { get; } = new([], []);

	public static Timesheet Load(ISession session, DateTime from, IReadOnlyCollection<int> divisions) =>
		Load(session, from, session.Query<Employee>().Where(e => divisions.Contains(e.Division.Id)));

	public static Timesheet Load(ISession session, DateTime from, int employeeId) =>
		Load(session, from, session.Query<Employee>().Where(e => e.Id == employeeId));

	static Timesheet Load(ISession session, DateTime from, IQueryable<Employee> employeeQuery) {
		var to = from.AddMonths(1);
		var startOfYear = new DateTime(from.Year, 1, 1);
		var endOfYear = startOfYear.AddYears(1);
		var calendar = CalendarDays(session, startOfYear, endOfYear);
		var dates = Enumerable.Range(0, (to - from).Days)
			.Select(offset => from.AddDays(offset))
			.Select(date => new TimesheetDate(date, calendar.TryGetValue(date, out var type) ? type : null))
			.ToArray();

		var employees = employeeQuery
			.OrderBy(e => e.LastName).ThenBy(e => e.FirstName).ThenBy(e => e.Id).ToList();
		if(employees.Count == 0)
			return new Timesheet(dates, []);

		var employeeIds = employees.Select(e => e.Id).ToArray();
		var accruedEmployees = session.Query<PayrollAccrual>()
			.Where(a => a.Month == from && employeeIds.Contains(a.Employee.Id))
			.Select(a => a.Employee.Id).ToHashSet();
		var hours = session.Query<TimesheetEntry>()
			.Where(d => d.Date >= from && d.Date < to && employeeIds.Contains(d.Employee.Id))
			.Fetch(d => d.Project)
			.ToList().ToLookup(d => d.Employee.Id);
		var events = session.Query<TimesheetEvent>()
			.Where(e => employeeIds.Contains(e.Employee.Id)
				&& (e.StartDate < to && e.EndDate >= from
					|| e.Kind == TimesheetEventKind.DayOff && e.StartDate < endOfYear && e.EndDate >= startOfYear))
			.ToList().ToLookup(e => e.Employee.Id);

		var rows = new List<TimesheetRow>();
		foreach(var employee in employees) {
			var employeeEvents = events[employee.Id];
			var monthEvents = employeeEvents.Where(e => e.StartDate < to && e.EndDate >= from).ToArray();
			var employeeHours = hours[employee.Id].ToLookup(d => d.Date);
			if(employee.IsArchived && employeeHours.Count == 0 && monthEvents.Length == 0)
				continue;

			var payrollThreshold = employee.UsesDailyNorm ? employee.DailyNormHours : null;
			var cells = dates.Select(day => TimesheetCell.FromHours(
				employeeHours[day.Date],
				monthEvents.FirstOrDefault(e => e.StartDate <= day.Date && e.EndDate >= day.Date),
				day.IsWorkingDay, payrollThreshold)).ToArray();
			rows.Add(new TimesheetRow(employee.Id, employee.Title, employee.IsArchived,
				TimesheetRules.UsedDaysOff(employeeEvents, from.Year, calendar), cells) {
				HasPayrollAccrual = accruedEmployees.Contains(employee.Id)
			});
		}

		return new Timesheet(dates, rows);
	}

	public static void SaveHours(ISession session, Employee employee, DateTime date, int? minutes) {
		var entry = session.Query<TimesheetEntry>().SingleOrDefault(d => d.Employee.Id == employee.Id && d.Date == date
			&& d.Source == TimesheetTimeSource.Manual && d.Project == null);
		if(minutes is int value) {
			entry ??= new TimesheetEntry { Employee = employee, Date = date, Source = TimesheetTimeSource.Manual };
			entry.Minutes = value;
			session.SaveOrUpdate(entry);
		} else if(entry != null) {
			session.Delete(entry);
		}
	}

	public static string? SaveEvent(ISession session, Employee employee, int? id, DateTime from, DateTime to, TimesheetEventKind kind) {
		var events = session.Query<TimesheetEvent>().Where(e => e.Employee.Id == employee.Id).ToList();
		var item = events.SingleOrDefault(e => e.Id == id);
		if(id.HasValue && item == null)
			return "Событие уже удалено. Обновите табель.";
		if(events.Any(e => e.Id != id && e.StartDate <= to && e.EndDate >= from))
			return "В выбранном периоде у сотрудника уже есть событие табеля.";

		var candidate = new TimesheetEvent { Employee = employee, StartDate = from, EndDate = to, Kind = kind };
		if(kind == TimesheetEventKind.DayOff) {
			var calendar = CalendarDays(session, new DateTime(from.Year, 1, 1), new DateTime(to.Year + 1, 1, 1));
			var daysOff = events.Where(e => e.Id != id).Append(candidate);
			for(var year = from.Year; year <= to.Year; year++) {
				if(TimesheetRules.UsedDaysOff(daysOff, year, calendar) > TimesheetRules.DayOffLimit)
					return $"Превышен лимит дейофов на {year} год: {TimesheetRules.DayOffLimit} рабочих дня.";
			}
		}

		if(item == null) {
			session.Save(candidate);
		} else {
			item.StartDate = from;
			item.EndDate = to;
			item.Kind = kind;
		}
		return null;
	}

	public static void DeleteEvent(ISession session, Employee employee, int id) {
		var item = session.Query<TimesheetEvent>().SingleOrDefault(e => e.Employee.Id == employee.Id && e.Id == id);
		if(item != null)
			session.Delete(item);
	}

	static Dictionary<DateTime, CalendarDayType> CalendarDays(ISession session, DateTime from, DateTime to) =>
		session.Query<TimesheetCalendarDay>().Where(d => d.Date >= from && d.Date < to)
			.ToDictionary(d => d.Date, d => d.DayType);
}
