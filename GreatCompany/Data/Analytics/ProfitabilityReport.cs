using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using NHibernate;
using NHibernate.Linq;

namespace GreatCompany.Data.Analytics;

public record ProfitabilityFilter(int? ProjectId, IReadOnlyCollection<int>? DivisionIds,
	DateTime? From, DateTime? Until, bool WithVat);

public record ProfitabilityOperation(DateTime Date, DateTime Month, string Source, string Article, string Purpose,
	decimal? Plan, decimal? Actual);

public record ProfitabilityPayment(int Id, DateTime Date, string Purpose, decimal Amount);

public record ProfitabilityIncome(DateTime Month, DateTime Date, string Source, string Article, string Purpose,
	int? PlanId, decimal? Plan, IReadOnlyList<ProfitabilityPayment> Payments) {
	public decimal? Actual => Payments.Count == 0 ? null : Payments.Sum(payment => payment.Amount);
}

public record ProfitabilityLabor(DateTime Month, string Employee, int Minutes, decimal? HourlyCost, decimal? Actual);

public record ProfitabilityReport(IReadOnlyList<ProfitabilityIncome> Income,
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
		var plans = LoadIncome(plannedInPeriod);
		var planIds = plans.Select(x => x.Id).ToHashSet();
		var payments = LoadIncome(session.Query<ActualIncome>().Where(x => x.Date != null
			&& (plannedIncomeIds.Contains(x.PlannedIncome!.Id) || (x.PlannedIncome == null
				&& (from == null || x.Date >= from) && (until == null || x.Date < until))))
			.Fetch(x => x.PlannedIncome))
			.OrderBy(x => x.Date).ThenBy(x => x.Id).ToLookup(x => x.PlannedIncome?.Id);

		// Отбор по проекту и подразделению применяется к каждому документу по его реквизитам.
		var income = plans.Select(plan => IncomeRow(plan, plan, payments[plan.Id]))
			.Concat(payments.Where(group => group.Key is int planId && !planIds.Contains(planId))
				.Select(group => IncomeRow(group.First(), null, group)))
			.Concat(payments[null].Select(payment => IncomeRow(payment, null, [payment])))
			.OrderBy(x => x.Month).ThenBy(x => x.Date).ThenBy(x => x.Purpose).ToArray();

		var expenses = LoadExpenses(session.Query<PlannedExpense>()
				.Where(x => x.Date != null && (from == null || x.Date >= from) && (until == null || x.Date < until)), false)
			.Concat(LoadExpenses(session.Query<ActualExpense>()
				.Where(x => x.PayrollAccrual == null && x.Date != null
					&& (from == null || x.Date >= from) && (until == null || x.Date < until)), true))
			.OrderBy(x => x.Date).ThenBy(x => x.Purpose).ToArray();

		return new ProfitabilityReport(income, expenses, LoadLabor(session, filter));

		List<T> LoadIncome<T>(IQueryable<T> query) where T : IncomeOperationBase {
			if(filter.ProjectId is int projectId)
				query = query.Where(x => x.Project!.Id == projectId);
			else if(filter.DivisionIds is { } ids)
				query = query.Where(x => ids.Contains(x.Division.Id));

			return query.Fetch(x => x.Project).Fetch(x => x.Division).Fetch(x => x.IncomeArticle).ToList();
		}

		ProfitabilityIncome IncomeRow(IncomeOperationBase document, PlannedIncome? plan, IEnumerable<ActualIncome> actuals) {
			var date = document.Date!.Value;
			var month = Month((document as ActualIncome)?.PlannedIncome?.Date ?? date);
			var actualPayments = actuals.Select(x => new ProfitabilityPayment(x.Id, x.Date!.Value, x.Purpose, Amount(x.Cost, x.Vat))).ToArray();
			return new ProfitabilityIncome(month, date, document.Project?.Name ?? document.Division.Name,
				document.IncomeArticle.Name, document.Purpose, plan?.Id, plan == null ? null : Amount(plan.Cost, plan.Vat), actualPayments);
		}

		IEnumerable<ProfitabilityOperation> LoadExpenses<T>(IQueryable<T> query, bool actual) where T : ExpenseOperationBase {
			if(filter.ProjectId is int projectId)
				query = query.Where(x => x.Project!.Id == projectId);
			else if(filter.DivisionIds is { } ids)
				query = query.Where(x => ids.Contains(x.Division.Id));

			var rows = query.Fetch(x => x.Project).Fetch(x => x.Division).Fetch(x => x.ExpenseArticle).ToList();
			foreach(var row in rows) {
				var date = row.Date!.Value;
				var amount = Amount(row.Cost, row.Vat);
				yield return new ProfitabilityOperation(date, Month(date), row.Project?.Name ?? row.Division.Name,
					row.ExpenseArticle.Name, row.Purpose, actual ? null : amount, actual ? amount : null);
			}
		}

		decimal Amount(decimal? cost, decimal? vat) => (cost ?? 0) - (filter.WithVat ? 0 : vat ?? 0);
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
