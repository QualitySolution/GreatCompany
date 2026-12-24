using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using NHibernate;
using NHibernate.Linq;

namespace GreatCompany.Data.Planning;

public static class LaborPlanning {
	public static int NormMinutes(ISession session, DateTime month) {
		var until = month.AddMonths(1);
		var calendar = session.Query<TimesheetCalendarDay>().Where(x => x.Date >= month && x.Date < until)
			.ToDictionary(x => x.Date, x => x.DayType);
		return Enumerable.Range(0, (until - month).Days).Select(offset => month.AddDays(offset))
			.Count(date => TimesheetRules.IsWorkingDay(date, calendar.TryGetValue(date, out var type) ? type : null))
			* TimesheetRules.FullDayMinutes;
	}

	/// <summary>Создаёт планы только для сотрудников, у которых ещё нет плана на выбранный месяц.</summary>
	/// <remarks>Выполняется в транзакции ReadCommitted с блокировкой сотрудников.</remarks>
	public static int Fill(ISession session, DateTime month, IReadOnlyCollection<int> divisionIds) {
		var employeeIds = session.Query<Employee>().Where(x => !x.IsArchived && divisionIds.Contains(x.Division.Id))
			.OrderBy(x => x.Id).Select(x => x.Id).ToArray();
		var employees = new List<Employee>();
		foreach(var id in employeeIds) {
			var employee = session.Get<Employee>(id, LockMode.Upgrade);
			if(employee != null && !employee.IsArchived && divisionIds.Contains(employee.Division.Id)
				&& FindPlan(session, id, month) == null)
				employees.Add(employee);
		}
		if(employees.Count == 0)
			return 0;

		var missingIds = employees.Select(x => x.Id).ToArray();
		var from = month.AddMonths(-3);
		var history = session.Query<TimesheetEntry>()
			.Where(x => missingIds.Contains(x.Employee.Id) && x.Date >= from && x.Date < month
				&& x.Minutes > 0 && x.Project != null && !x.Project.IsArchived)
			.GroupBy(x => new { EmployeeId = x.Employee.Id, ProjectId = x.Project!.Id })
			.Select(x => new { x.Key.EmployeeId, x.Key.ProjectId, Minutes = x.Sum(e => e.Minutes) })
			.ToList().ToLookup(x => x.EmployeeId);
		var norm = NormMinutes(session, month);
		foreach(var employee in employees) {
			var plan = new LaborPlan { Employee = employee, Month = month };
			session.Save(plan);
			var hours = history[employee.Id];
			var total = hours.Sum(x => (long)x.Minutes);
			long accumulated = 0;
			var allocated = 0;
			foreach(var item in hours.OrderBy(x => x.ProjectId)) {
				accumulated += item.Minutes;
				var cumulativeMinutes = (int)Math.Round((decimal)norm * accumulated / total, MidpointRounding.AwayFromZero);
				var minutes = cumulativeMinutes - allocated;
				allocated = cumulativeMinutes;
				if(minutes > 0)
					session.Save(new LaborPlanLine { LaborPlan = plan, Project = session.Load<Project>(item.ProjectId), Minutes = minutes });
			}
		}
		return employees.Count;
	}

	/// <summary>Записывает месячные часы проекта. Нулевое значение удаляет строку.</summary>
	/// <remarks>Выполняется в транзакции ReadCommitted с блокировкой сотрудника.</remarks>
	public static string? SaveHours(ISession session, DateTime month, int employeeId, int projectId, int minutes) {
		if(minutes < 0)
			return "Количество часов должно быть неотрицательным.";
		var employee = session.Get<Employee>(employeeId, LockMode.Upgrade);
		if(employee == null)
			return "Сотрудник удалён. Обновите список.";
		var project = session.Get<Project>(projectId);
		if(project == null)
			return "Проект удалён. Обновите список.";

		var plan = FindPlan(session, employeeId, month);
		var line = plan == null ? null : session.Query<LaborPlanLine>()
			.SingleOrDefault(x => x.LaborPlan.Id == plan.Id && x.Project.Id == projectId);
		if(minutes == 0) {
			if(line != null)
				session.Delete(line);
			return null;
		}
		if(plan == null) {
			plan = new LaborPlan { Employee = employee, Month = month };
			session.Save(plan);
		}
		if(line == null)
			session.Save(new LaborPlanLine { LaborPlan = plan, Project = project, Minutes = minutes });
		else
			line.Minutes = minutes;
		return null;
	}

	static LaborPlan? FindPlan(ISession session, int employeeId, DateTime month) =>
		session.Query<LaborPlan>().SingleOrDefault(x => x.Employee.Id == employeeId && x.Month == month);
}
