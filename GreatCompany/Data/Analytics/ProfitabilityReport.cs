using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using NHibernate;
using NHibernate.Linq;

namespace GreatCompany.Data.Analytics;

public record ProfitabilityFilter(int? ProjectId, IReadOnlyCollection<int>? DivisionIds,
	DateTime? From, DateTime? Until, bool WithVat);

public record ProfitabilityOperation(DateTime Date, DateTime Month, string Source, string Article, string Purpose,
	decimal? Plan, decimal? Actual, bool HasProject);

public record ProfitabilityPayment(int Id, DateTime Date, string Purpose, decimal Amount);

public record ProfitabilityIncome(DateTime Month, DateTime Date, string Source, string Article, string Purpose,
	int? PlanId, decimal? Plan, IReadOnlyList<ProfitabilityPayment> Payments) {
	public decimal? Actual => Payments.Count == 0 ? null : Payments.Sum(payment => payment.Amount);
}

public record ProfitabilityLabor(DateTime Month, string Employee, int Minutes, decimal? HourlyCost, decimal? Actual);

public record ProfitabilityAllocatedExpense(DateTime Month, string Division, string Article, decimal Share,
	decimal? Actual, bool IsPreliminary);

public record ProfitabilityReport(IReadOnlyList<ProfitabilityIncome> Income,
	IReadOnlyList<ProfitabilityOperation> DirectExpenses, IReadOnlyList<ProfitabilityLabor> Labor,
	IReadOnlyList<ProfitabilityAllocatedExpense> AllocatedExpenses) {
	public static ProfitabilityReport Empty { get; } = new([], [], [], []);

	public decimal IncomePlan => Income.Sum(row => row.Plan ?? 0);
	public decimal IncomeActual => Income.Sum(row => row.Actual ?? 0);
	public decimal ExpensePlan => DirectExpenses.Sum(row => row.Plan ?? 0);
	public decimal ExpenseActual => DirectExpenses.Sum(row => row.Actual ?? 0) + Labor.Sum(row => row.Actual ?? 0)
		+ AllocatedExpenses.Sum(row => row.Actual ?? 0);
	public decimal Margin => IncomeActual - ExpenseActual;
	public decimal? MarginPercent => IncomeActual == 0 ? null : Margin / IncomeActual * 100;
	public bool IsPreliminary => Labor.Any(row => row.Actual == null) || AllocatedExpenses.Any(row => row.IsPreliminary);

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

		var actualExpenses = session.Query<ActualExpense>().Where(x => x.PayrollAccrual == null && x.Date != null
			&& (from == null || x.Date >= from) && (until == null || x.Date < until));
		var expenses = LoadExpenses(session.Query<PlannedExpense>()
				.Where(x => x.Date != null && (from == null || x.Date >= from) && (until == null || x.Date < until)), false)
			.Concat(LoadExpenses(actualExpenses, true))
			.OrderBy(x => x.Date).ThenBy(x => x.Purpose).ToArray();

		var entries = session.Query<TimesheetEntry>()
			.Where(x => (from == null || x.Date >= from) && (until == null || x.Date < until))
			.Where(x => x.Minutes > 0 && (x.Source != TimesheetTimeSource.Manual || x.Project != null));
		var allocated = filter.ProjectId is int selectedProjectId
			&& session.Get<Project>(selectedProjectId)?.Kind == ProjectKind.Commercial
			? LoadAllocatedExpenses(session, filter, selectedProjectId, actualExpenses, entries)
			: [];
		return new ProfitabilityReport(income, expenses, LoadLabor(session, filter, entries), allocated);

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
			var actualPayments = actuals.Select(x => new ProfitabilityPayment(x.Id, x.Date!.Value, x.Purpose,
				Amount(x.Cost, x.Vat, filter.WithVat))).ToArray();
			return new ProfitabilityIncome(month, date, document.Project?.Name ?? document.Division.Name,
				document.IncomeArticle.Name, document.Purpose, plan?.Id,
				plan == null ? null : Amount(plan.Cost, plan.Vat, filter.WithVat), actualPayments);
		}

		IEnumerable<ProfitabilityOperation> LoadExpenses<T>(IQueryable<T> query, bool actual) where T : ExpenseOperationBase {
			if(filter.ProjectId is int projectId)
				query = query.Where(x => x.Project!.Id == projectId);
			else if(filter.DivisionIds is { } ids)
				query = query.Where(x => ids.Contains(x.Division.Id));

			var rows = query.Fetch(x => x.Project).Fetch(x => x.Division).Fetch(x => x.ExpenseArticle).ToList();
			foreach(var row in rows) {
				var date = row.Date!.Value;
				var amount = Amount(row.Cost, row.Vat, filter.WithVat);
				yield return new ProfitabilityOperation(date, Month(date), row.Project?.Name ?? row.Division.Name,
					row.ExpenseArticle.Name, row.Purpose, actual ? null : amount, actual ? amount : null, row.Project != null);
			}
		}
	}

	static IReadOnlyList<ProfitabilityLabor> LoadLabor(ISession session, ProfitabilityFilter filter, IQueryable<TimesheetEntry> entries) {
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
		var totals = filter.ProjectId == null && filter.DivisionIds == null
			? hours
			: MonthlyMinutes(entries.Where(x => employees.Contains(x.Employee.Id))).ToList();
		var rates = LoadLaborRates(session, filter, employees, totals);

		return hours.OrderBy(x => x.Month).ThenBy(x => names[x.EmployeeId]).Select(x => {
			var employee = names[x.EmployeeId];
			return rates.TryGetValue((x.EmployeeId, x.Month), out var rate)
				? new ProfitabilityLabor(x.Month, employee, x.Minutes, rate.HourlyCost, rate.Cost(x.Minutes))
				: new ProfitabilityLabor(x.Month, employee, x.Minutes, null, null);
		}).ToArray();
	}

	static Dictionary<(int EmployeeId, DateTime Month), LaborRate> LoadLaborRates(ISession session, ProfitabilityFilter filter,
		int[] employees, IEnumerable<EmployeeMonthMinutes> totals) {
		var from = filter.From;
		var until = filter.Until;
		var accruals = session.Query<PayrollAccrual>()
			.Where(x => (from == null || x.Month >= from) && (until == null || x.Month < until))
			.Where(x => employees.Contains(x.Employee.Id))
			.FetchMany(x => x.Lines).ToList().DistinctBy(x => x.Id)
			.ToDictionary(x => (x.Employee.Id, x.Month), x => x.Gross);

		var rates = new Dictionary<(int, DateTime), LaborRate>();
		foreach(var total in totals) {
			var key = (total.EmployeeId, total.Month);
			if(accruals.TryGetValue(key, out var gross))
				rates.Add(key, new LaborRate(gross, total.Minutes));
		}
		return rates;
	}

	static IReadOnlyList<ProfitabilityAllocatedExpense> LoadAllocatedExpenses(ISession session, ProfitabilityFilter filter,
		int projectId, IQueryable<ActualExpense> actualExpenses, IQueryable<TimesheetEntry> entries) {
		var commercialIds = session.Query<Project>().Where(x => x.Kind == ProjectKind.Commercial).Select(x => x.Id);
		var shares = entries.Where(x => commercialIds.Contains(x.Project!.Id))
			.GroupBy(x => new { DivisionId = x.Employee.Division.Id, x.Date.Year, x.Date.Month })
			.Select(x => new {
				x.Key.DivisionId, x.Key.Year, x.Key.Month,
				ProjectMinutes = x.Sum(e => e.Project!.Id == projectId ? e.Minutes : 0),
				TotalMinutes = x.Sum(e => e.Minutes)
			}).ToList()
			.Where(x => x.ProjectMinutes > 0)
			.ToDictionary(x => (x.DivisionId, new DateTime(x.Year, x.Month, 1)), x => (x.ProjectMinutes, x.TotalMinutes));
		if(shares.Count == 0)
			return [];

		var divisionIds = shares.Keys.Select(x => x.DivisionId).Distinct().ToArray();
		var divisions = session.Query<Division>().Where(x => divisionIds.Contains(x.Id)).ToDictionary(x => x.Id, x => x.Name);
		var internalProjects = session.Query<Project>().Where(x =>
			x.Kind == ProjectKind.Internal && divisionIds.Contains(x.CostAllocationDivision!.Id));
		var recipients = internalProjects.Select(x => new { x.Id, DivisionId = x.CostAllocationDivision!.Id })
			.ToDictionary(x => x.Id, x => x.DivisionId);
		var internalIds = internalProjects.Select(x => x.Id);

		var costs = actualExpenses.Where(x => (x.Project == null && divisionIds.Contains(x.Division.Id))
				|| internalIds.Contains(x.Project!.Id))
			.Fetch(x => x.ExpenseArticle).ToList()
			.Select(x => new AllocationCost(x.Project == null ? x.Division.Id : recipients[x.Project.Id],
				Month(x.Date!.Value), x.ExpenseArticle.Id, x.ExpenseArticle.Name, Amount(x.Cost, x.Vat, filter.WithVat)));

		return AllocateExpenses(costs.Concat(LoadInternalLabor()), shares, divisions);

		IEnumerable<AllocationCost> LoadInternalLabor() {
			if(recipients.Count == 0)
				return [];

			var hours = entries.Where(x => internalIds.Contains(x.Project!.Id))
				.GroupBy(x => new { ProjectId = x.Project!.Id, EmployeeId = x.Employee.Id, x.Date.Year, x.Date.Month })
				.Select(x => new { x.Key.ProjectId, x.Key.EmployeeId, x.Key.Year, x.Key.Month, Minutes = x.Sum(e => e.Minutes) })
				.ToList().Select(x => (DivisionId: recipients[x.ProjectId], x.EmployeeId, Month: new DateTime(x.Year, x.Month, 1), x.Minutes))
				.Where(x => shares.ContainsKey((x.DivisionId, x.Month))).ToArray();
			if(hours.Length == 0)
				return [];

			var employees = hours.Select(x => x.EmployeeId).Distinct().ToArray();
			var totals = MonthlyMinutes(entries.Where(x => employees.Contains(x.Employee.Id))).ToList();
			var rates = LoadLaborRates(session, filter, employees, totals);
			return hours.Select(x => new AllocationCost(x.DivisionId, x.Month, null, "Трудозатраты внутренних проектов",
				rates.TryGetValue((x.EmployeeId, x.Month), out var rate) ? rate.Cost(x.Minutes) : null));
		}
	}

	internal static IReadOnlyList<ProfitabilityAllocatedExpense> AllocateExpenses(IEnumerable<AllocationCost> costs,
		IReadOnlyDictionary<(int DivisionId, DateTime Month), (int ProjectMinutes, int TotalMinutes)> shares,
		IReadOnlyDictionary<int, string> divisions) =>
		costs.Where(x => shares.ContainsKey((x.DivisionId, x.Month)))
			.GroupBy(x => (x.DivisionId, x.Month, x.ArticleId, x.Article))
			.Select(group => {
				var (divisionId, month, _, article) = group.Key;
				var (projectMinutes, totalMinutes) = shares[(divisionId, month)];
				var knownCosts = group.Where(x => x.Amount.HasValue).ToArray();
				var amount = knownCosts.Length == 0 ? (decimal?)null : knownCosts.Sum(x => x.Amount!.Value) * projectMinutes / totalMinutes;
				return new ProfitabilityAllocatedExpense(month, divisions[divisionId], article,
					(decimal)projectMinutes / totalMinutes, amount, knownCosts.Length != group.Count());
			})
			.OrderBy(x => x.Month).ThenBy(x => x.Division).ThenBy(x => x.Article).ToArray();

	internal record AllocationCost(int DivisionId, DateTime Month, int? ArticleId, string Article, decimal? Amount);

	readonly record struct LaborRate(decimal Gross, int TotalMinutes) {
		public decimal HourlyCost => Gross * 60 / TotalMinutes;
		public decimal Cost(int minutes) => Math.Round(Gross * minutes / TotalMinutes, 2, MidpointRounding.AwayFromZero);
	}

	static IQueryable<EmployeeMonthMinutes> MonthlyMinutes(IQueryable<TimesheetEntry> entries) =>
		entries.GroupBy(x => new { EmployeeId = x.Employee.Id, x.Date.Year, x.Date.Month })
			.Select(x => new EmployeeMonthMinutes(x.Key.EmployeeId, x.Key.Year, x.Key.Month, x.Sum(e => e.Minutes)));

	record EmployeeMonthMinutes(int EmployeeId, int Year, int MonthNumber, int Minutes) {
		public DateTime Month => new(Year, MonthNumber, 1);
	}

	static DateTime Month(DateTime date) => new(date.Year, date.Month, 1);
	static decimal Amount(decimal? cost, decimal? vat, bool withVat) => (cost ?? 0) - (withVat ? 0 : vat ?? 0);
}
