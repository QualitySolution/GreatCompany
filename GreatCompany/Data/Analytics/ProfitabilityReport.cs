using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using NHibernate;
using NHibernate.Linq;

namespace GreatCompany.Data.Analytics;

public record ProfitabilityFilter(int? ProjectId, IReadOnlyCollection<int>? DivisionIds,
	DateTime? From, DateTime? Until, bool WithVat);

public record ProfitabilityOperation(DateTime Date, DateTime Month, string Source, string Article, string Purpose,
	decimal? Plan, decimal? Actual);

public record ProfitabilityLabor(DateTime Month, string Employee, int Minutes, decimal? HourlyCost, decimal? Actual);

public record ProfitabilityReport(IReadOnlyList<ProfitabilityOperation> Income,
	IReadOnlyList<ProfitabilityOperation> DirectExpenses, IReadOnlyList<ProfitabilityLabor> Labor) {
	public static ProfitabilityReport Empty { get; } = new([], [], []);

	public decimal IncomePlan => Income.Sum(row => row.Plan ?? 0);
	public decimal IncomeActual => Income.Sum(row => row.Actual ?? 0);
	public decimal ExpensePlan => DirectExpenses.Sum(row => row.Plan ?? 0);
	public decimal ExpenseActual => DirectExpenses.Sum(row => row.Actual ?? 0) + Labor.Sum(row => row.Actual ?? 0);
	public decimal Margin => IncomeActual - ExpenseActual;
	public decimal? MarginPercent => IncomeActual == 0 ? null : Margin / IncomeActual * 100;
	public bool IsPreliminary => Labor.Any(row => row.Actual == null);

	public static ProfitabilityReport Build(ISession session, ProfitabilityFilter filter) {
		var from = filter.From;
		var until = filter.Until;
		var plannedInPeriod = session.Query<PlannedIncome>()
			.Where(x => x.Date != null && (from == null || x.Date >= from) && (until == null || x.Date < until));
		var plannedIncomeIds = plannedInPeriod.Select(x => x.Id);
		var income = LoadIncome(plannedInPeriod, false)
			.Concat(LoadIncome(session.Query<ActualIncome>().Where(x => x.Date != null
				&& (plannedIncomeIds.Contains(x.PlannedIncome!.Id) || (x.PlannedIncome == null
					&& (from == null || x.Date >= from) && (until == null || x.Date < until))))
				.Fetch(x => x.PlannedIncome), true))
			.OrderBy(x => x.Month).ThenBy(x => x.Date).ThenBy(x => x.Purpose).ToArray();

		var expenses = LoadExpenses(session.Query<PlannedExpense>()
				.Where(x => x.Date != null && (from == null || x.Date >= from) && (until == null || x.Date < until)), false)
			.Concat(LoadExpenses(session.Query<ActualExpense>()
				.Where(x => x.PayrollAccrual == null && x.Date != null
					&& (from == null || x.Date >= from) && (until == null || x.Date < until)), true))
			.OrderBy(x => x.Date).ThenBy(x => x.Purpose).ToArray();

		return new ProfitabilityReport(income, expenses, LoadLabor(session, filter));

		IEnumerable<ProfitabilityOperation> LoadIncome<T>(IQueryable<T> query, bool actual) where T : IncomeOperationBase {
			if(filter.ProjectId is int projectId)
				query = query.Where(x => x.Project!.Id == projectId);
			else if(filter.DivisionIds is { } ids)
				query = query.Where(x => ids.Contains(x.Division.Id));

			var rows = query.Fetch(x => x.Project).Fetch(x => x.Division).Fetch(x => x.IncomeArticle).ToList();
			foreach(var row in rows) {
				var date = row.Date!.Value;
				var month = Month((row as ActualIncome)?.PlannedIncome?.Date ?? date);
				yield return Operation(date, month, row.Project, row.Division, row.IncomeArticle.Name,
					row.Purpose, row.Cost, row.Vat, actual);
			}
		}

		IEnumerable<ProfitabilityOperation> LoadExpenses<T>(IQueryable<T> query, bool actual) where T : ExpenseOperationBase {
			if(filter.ProjectId is int projectId)
				query = query.Where(x => x.Project!.Id == projectId);
			else if(filter.DivisionIds is { } ids)
				query = query.Where(x => ids.Contains(x.Division.Id));

			var rows = query.Fetch(x => x.Project).Fetch(x => x.Division).Fetch(x => x.ExpenseArticle).ToList();
			foreach(var row in rows) {
				var date = row.Date!.Value;
				yield return Operation(date, Month(date), row.Project, row.Division, row.ExpenseArticle.Name,
					row.Purpose, row.Cost, row.Vat, actual);
			}
		}

		ProfitabilityOperation Operation(DateTime date, DateTime month, Project? project, Division division,
			string article, string purpose, decimal? cost, decimal? vat, bool actual) {
			var amount = (cost ?? 0) - (filter.WithVat ? 0 : vat ?? 0);
			return new ProfitabilityOperation(date, month, project?.Name ?? division.Name, article, purpose,
				actual ? null : amount, actual ? amount : null);
		}
	}

	static IReadOnlyList<ProfitabilityLabor> LoadLabor(ISession session, ProfitabilityFilter filter) {
		var from = filter.From;
		var until = filter.Until;
		var entries = session.Query<TimesheetEntry>()
			.Where(x => (from == null || x.Date >= from) && (until == null || x.Date < until))
			.Where(x => x.Minutes > 0 && (x.Source != TimesheetTimeSource.Manual || x.Project != null));
		var selected = entries;
		if(filter.ProjectId is int projectId)
			selected = selected.Where(x => x.Project!.Id == projectId);
		else if(filter.DivisionIds is { } ids) {
			var projectIds = session.Query<Project>().Where(x => ids.Contains(x.Division.Id)).Select(x => x.Id);
			selected = selected.Where(x => projectIds.Contains(x.Project!.Id)
				|| (x.Project == null && ids.Contains(x.Employee.Division.Id)));
		}

		var hours = MonthlyMinutes(selected).ToList();
		if(hours.Count == 0)
			return [];

		var employees = hours.Select(x => x.EmployeeId).Distinct().ToArray();
		var names = session.Query<Employee>().Where(x => employees.Contains(x.Id)).ToDictionary(x => x.Id, x => x.Title);
		// Месячная ставка одинакова при любом отборе, поэтому знаменатель идёт по всем списаниям сотрудника.
		var totals = (filter.ProjectId == null && filter.DivisionIds == null
			? hours
			: MonthlyMinutes(entries.Where(x => employees.Contains(x.Employee.Id))).ToList())
			.ToDictionary(x => (x.EmployeeId, x.Month), x => x.Minutes);

		var accruals = session.Query<PayrollAccrual>()
			.Where(x => (from == null || x.Month >= from) && (until == null || x.Month < until))
			.Where(x => employees.Contains(x.Employee.Id))
			.FetchMany(x => x.Lines).ToList().DistinctBy(x => x.Id)
			.ToDictionary(x => (x.Employee.Id, x.Month), x => x.Gross);

		return hours.OrderBy(x => x.Month).ThenBy(x => names[x.EmployeeId]).Select(x => {
			var key = (x.EmployeeId, x.Month);
			var employee = names[x.EmployeeId];
			if(!accruals.TryGetValue(key, out var gross))
				return new ProfitabilityLabor(x.Month, employee, x.Minutes, null, null);

			var totalMinutes = totals[key];
			var cost = Math.Round(gross * x.Minutes / totalMinutes, 2, MidpointRounding.AwayFromZero);
			return new ProfitabilityLabor(x.Month, employee, x.Minutes, gross * 60 / totalMinutes, cost);
		}).ToArray();
	}

	static IQueryable<EmployeeMonthMinutes> MonthlyMinutes(IQueryable<TimesheetEntry> entries) =>
		entries.GroupBy(x => new { EmployeeId = x.Employee.Id, x.Date.Year, x.Date.Month })
			.Select(x => new EmployeeMonthMinutes(x.Key.EmployeeId, x.Key.Year, x.Key.Month, x.Sum(e => e.Minutes)));

	record EmployeeMonthMinutes(int EmployeeId, int Year, int MonthNumber, int Minutes) {
		public DateTime Month => new(Year, MonthNumber, 1);
	}

	static DateTime Month(DateTime date) => new(date.Year, date.Month, 1);
}
