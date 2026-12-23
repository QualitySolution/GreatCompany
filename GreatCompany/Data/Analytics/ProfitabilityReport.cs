using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using NHibernate;
using NHibernate.Linq;

namespace GreatCompany.Data.Analytics;

public record ProfitabilityFilter(int? ProjectId, IReadOnlyCollection<int>? DivisionIds,
	DateTime? From, DateTime? Until, bool WithVat);

public record ProfitabilityOperation(DateTime Date, DateTime Month, string Source, string Article, string Purpose,
	decimal? Plan, decimal? Actual, bool HasProject, bool IsPreliminary = false, decimal? OriginalAmount = null);

public record ProfitabilityPayment(int Id, DateTime Date, string Purpose, decimal Amount);

public record ProfitabilityIncome(DateTime Month, DateTime Date, string Source, string Article, string Purpose,
	int? PlanId, decimal? Plan, IReadOnlyList<ProfitabilityPayment> Payments) {
	public decimal? Actual => Payments.Count == 0 ? null : Payments.Sum(payment => payment.Amount);
}

public record ProfitabilityLabor(DateTime Month, string Employee, int Minutes, decimal? HourlyCost, decimal? Actual);

public record ProfitabilityAllocatedExpense(DateTime Month, string Division, string Article, decimal Share,
	decimal? Actual, bool IsPreliminary, bool IsAncestor = false);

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
	public bool IsPreliminary => DirectExpenses.Any(row => row.IsPreliminary)
		|| Labor.Any(row => row.Actual == null) || AllocatedExpenses.Any(row => row.IsPreliminary);

	const string DivisionPayrollArticle = "Зарплата подразделения";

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

		var actualExpenses = ExpensesInPeriod(session.Query<ActualExpense>().Where(x => x.PayrollAccrual == null), filter);
		var entries = session.Query<TimesheetEntry>()
			.Where(x => (from == null || x.Date >= from) && (until == null || x.Date < until))
			.Where(x => x.Minutes > 0 && x.Project != null);
		var hourlyEntries = entries.Where(x => x.Employee.PayrollCostAllocation == PayrollCostAllocationMode.ByProjectHours);
		var (rates, divisionPayroll) = LoadPayrollCosts(session, filter, entries);
		var expenses = LoadExpenses(ExpensesInPeriod(session.Query<PlannedExpense>(), filter), false)
			.Concat(LoadExpenses(actualExpenses, true))
			.Concat(LoadDivisionPayrollRows())
			.OrderBy(x => x.Month).ThenBy(x => x.Date).ThenBy(x => x.Purpose).ToArray();

		var shouldAllocate = filter.ProjectId is int selectedProjectId
			? session.Get<Project>(selectedProjectId)?.Kind == ProjectKind.Commercial
			: filter.DivisionIds is not null;
		var allocated = shouldAllocate
			? LoadAllocatedExpenses(session, filter, actualExpenses, entries, hourlyEntries, rates, divisionPayroll)
			: [];
		return new ProfitabilityReport(income, expenses, LoadLabor(session, filter, hourlyEntries, rates), allocated);

		IEnumerable<ProfitabilityOperation> LoadDivisionPayrollRows() {
			if(filter.ProjectId.HasValue)
				return [];

			return divisionPayroll.Where(x => filter.DivisionIds == null || filter.DivisionIds.Contains(x.Employee.Division.Id))
				.Select(x => new ProfitabilityOperation(x.Month, x.Month, x.Employee.Division.Name, DivisionPayrollArticle,
					x.Amount.HasValue ? x.Employee.Title : $"{x.Employee.Title} — нет начисления за месяц",
					null, x.Amount, false, x.Amount == null));
		}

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
			else if(filter.DivisionIds is { } ids) {
				query = query.Where(x => ids.Contains(x.Division.Id));
				if(actual) {
					var internalIds = AssignedInternalProjects(session).Select(x => x.Id);
					query = query.Where(x => x.Project == null || !internalIds.Contains(x.Project.Id));
				}
			}

			var rows = query.Fetch(x => x.Project).Fetch(x => x.Division).Fetch(x => x.ExpenseArticle).ToList();
			foreach(var row in rows) {
				var date = row.Date!.Value;
				var amount = Amount(row.Cost, row.Vat, filter.WithVat);
				foreach(var (month, part) in MonthlyExpenseAmounts(row, amount, filter))
					yield return new ProfitabilityOperation(date, month, row.Project?.Name ?? row.Division.Name,
						row.ExpenseArticle.Name, row.Purpose, actual ? null : part, actual ? part : null, row.Project != null,
						OriginalAmount: row.RecognitionStartMonth.HasValue ? amount : null);
			}
		}
	}

	static IQueryable<T> ExpensesInPeriod<T>(IQueryable<T> query, ProfitabilityFilter filter) where T : ExpenseOperationBase {
		var from = filter.From;
		var fromMonth = from.HasValue ? Month(from.Value) : (DateTime?)null;
		var until = filter.Until;
		return query.Where(x => x.Date != null &&
			((x.RecognitionStartMonth == null && (from == null || x.Date >= from) && (until == null || x.Date < until))
			|| (x.RecognitionStartMonth != null && (fromMonth == null || x.RecognitionEndMonth >= fromMonth)
				&& (until == null || x.RecognitionStartMonth < until))));
	}

	static IEnumerable<(DateTime Month, decimal Amount)> MonthlyExpenseAmounts(ExpenseOperationBase expense,
		decimal amount, ProfitabilityFilter filter) {
		if(expense.RecognitionStartMonth == null && expense.RecognitionEndMonth == null) {
			yield return (Month(expense.Date!.Value), amount);
			yield break;
		}

		if(expense.RecognitionStartMonth is not DateTime start || expense.RecognitionEndMonth is not DateTime end
			|| start > end || start.Day != 1 || end.Day != 1)
			throw new InvalidOperationException($"Некорректный период учёта расхода №{expense.Id}.");

		static int MonthsBetween(DateTime first, DateTime last) => (last.Year - first.Year) * 12 + last.Month - first.Month;
		var count = MonthsBetween(start, end) + 1;
		var firstIndex = filter.From is DateTime from ? Math.Max(0, MonthsBetween(start, from)) : 0;
		for(var index = firstIndex; index < count; index++) {
			var month = start.AddMonths(index);
			if(filter.Until is DateTime until && month >= until)
				yield break;
			// Разность округлённых накопленных сумм сохраняет общую сумму расхода до копейки.
			var part = Math.Round(amount * (index + 1) / count, 2, MidpointRounding.AwayFromZero)
				- Math.Round(amount * index / count, 2, MidpointRounding.AwayFromZero);
			yield return (month, part);
		}
	}

	static IReadOnlyList<ProfitabilityLabor> LoadLabor(ISession session, ProfitabilityFilter filter, IQueryable<TimesheetEntry> entries,
		IReadOnlyDictionary<(int EmployeeId, DateTime Month), LaborRate> rates) {
		var selected = entries;
		if(filter.ProjectId is int projectId)
			selected = selected.Where(x => x.Project!.Id == projectId);
		else if(filter.DivisionIds is { } ids) {
			var internalIds = AssignedInternalProjects(session).Select(x => x.Id);
			var projectIds = session.Query<Project>().Where(x => ids.Contains(x.Division.Id)
				&& !internalIds.Contains(x.Id)).Select(x => x.Id);
			selected = selected.Where(x => projectIds.Contains(x.Project!.Id));
		}

		var hours = MonthlyMinutes(selected).ToList();
		if(hours.Count == 0)
			return [];

		var employees = hours.Select(x => x.EmployeeId).Distinct().ToArray();
		var names = session.Query<Employee>().Where(x => employees.Contains(x.Id)).ToDictionary(x => x.Id, x => x.Title);
		return hours.OrderBy(x => x.Month).ThenBy(x => names[x.EmployeeId]).Select(x => {
			var employee = names[x.EmployeeId];
			return rates.TryGetValue((x.EmployeeId, x.Month), out var rate)
				? new ProfitabilityLabor(x.Month, employee, x.Minutes, rate.HourlyCost, rate.Cost(x.Minutes))
				: new ProfitabilityLabor(x.Month, employee, x.Minutes, null, null);
		}).ToArray();
	}

	static (Dictionary<(int EmployeeId, DateTime Month), LaborRate> Rates, List<DivisionPayrollCost> DivisionCosts)
		LoadPayrollCosts(ISession session, ProfitabilityFilter filter, IQueryable<TimesheetEntry> entries) {
		var from = filter.From;
		var until = filter.Until;
		var accrualsInPeriod = session.Query<PayrollAccrual>()
			.Where(x => (from == null || x.Month >= from) && (until == null || x.Month < until));
		var accrualIds = accrualsInPeriod.Select(x => x.Id);
		var contributions = session.Query<ActualExpense>()
			.Where(x => x.PayrollPaymentKind == PayrollPaymentKind.InsuranceContributions && accrualIds.Contains(x.PayrollAccrual!.Id))
			.GroupBy(x => x.PayrollAccrual!.Id)
			.Select(x => new { AccrualId = x.Key, Amount = x.Sum(expense => expense.Cost ?? 0m) })
			.ToDictionary(x => x.AccrualId, x => x.Amount);
		var accruals = accrualsInPeriod
			.FetchMany(x => x.Lines).ToList().DistinctBy(x => x.Id)
			.ToDictionary(x => (EmployeeId: x.Employee.Id, x.Month), x => x.Gross + contributions.GetValueOrDefault(x.Id));
		// Для ставки используются все часы сотрудника с привязкой к проекту за месяц.
		var minutes = MonthlyMinutes(entries).ToList().ToDictionary(x => (x.EmployeeId, x.Month), x => x.Minutes);
		var months = accruals.Keys.Concat(minutes.Keys).Distinct().ToArray();
		var employeeIds = months.Select(x => x.EmployeeId).Distinct().ToArray();
		var rates = new Dictionary<(int, DateTime), LaborRate>();
		var divisionCosts = new List<DivisionPayrollCost>();
		if(employeeIds.Length == 0)
			return (rates, divisionCosts);

		var employees = session.Query<Employee>().Where(x => employeeIds.Contains(x.Id))
			.Fetch(x => x.Division).ToDictionary(x => x.Id);
		foreach(var key in months) {
			var employee = employees[key.EmployeeId];
			var hasAccrual = accruals.TryGetValue(key, out var payrollCost);
			if(employee.PayrollCostAllocation == PayrollCostAllocationMode.Division || !minutes.TryGetValue(key, out var totalMinutes)) {
				divisionCosts.Add(new DivisionPayrollCost(key.Month, employee, hasAccrual ? payrollCost : null));
			} else if(hasAccrual) {
				rates.Add(key, new LaborRate(payrollCost, totalMinutes));
			}
		}
		return (rates, divisionCosts);
	}

	static IQueryable<Project> AssignedInternalProjects(ISession session) =>
		session.Query<Project>().Where(x => x.Kind == ProjectKind.Internal && x.CostAllocationDivision != null);

	static IReadOnlyList<ProfitabilityAllocatedExpense> LoadAllocatedExpenses(ISession session, ProfitabilityFilter filter,
		IQueryable<ActualExpense> actualExpenses, IQueryable<TimesheetEntry> entries, IQueryable<TimesheetEntry> hourlyEntries,
		IReadOnlyDictionary<(int EmployeeId, DateTime Month), LaborRate> rates, IReadOnlyList<DivisionPayrollCost> divisionPayroll) {
		var projectId = filter.ProjectId.GetValueOrDefault();
		var selectedDivisions = filter.ProjectId == null ? filter.DivisionIds?.ToHashSet() ?? [] : [];
		var commercialIds = session.Query<Project>().Where(x => x.Kind == ProjectKind.Commercial).Select(x => x.Id);
		var commercialHours = entries.Where(x => commercialIds.Contains(x.Project!.Id))
			.GroupBy(x => new { DivisionId = x.Employee.Division.Id, x.Date.Year, x.Date.Month })
			.Select(x => new {
				x.Key.DivisionId, x.Key.Year, x.Key.Month,
				ProjectMinutes = x.Sum(e => e.Project!.Id == projectId ? e.Minutes : 0),
				TotalMinutes = x.Sum(e => e.Minutes)
			}).ToList();
		var tree = DivisionTree.Build(session.Query<Division>().ToList());
		var divisions = tree.ToDictionary(x => x.Division.Id, x => x.Division.Name);
		var ownShares = new Dictionary<(int DivisionId, DateTime Month), (int ProjectMinutes, int TotalMinutes)>();
		var ancestorShares = new Dictionary<(int DivisionId, DateTime Month), (int ProjectMinutes, int TotalMinutes)>();

		// В знаменателе каждого уровня учитываются коммерческие часы всей его ветки.
		foreach(var node in tree) {
			var divisionId = node.Division.Id;
			if(selectedDivisions.Contains(divisionId))
				continue;
			var months = commercialHours.Where(x => node.Ids.Contains(x.DivisionId)).GroupBy(x => (x.Year, x.Month));
			foreach(var month in months) {
				var total = month.Sum(x => x.TotalMinutes);
				var key = (divisionId, new DateTime(month.Key.Year, month.Key.Month, 1));
				if(filter.ProjectId.HasValue) {
					var ownMinutes = month.Where(x => x.DivisionId == divisionId).Sum(x => x.ProjectMinutes);
					var childMinutes = month.Sum(x => x.ProjectMinutes) - ownMinutes;
					if(ownMinutes > 0)
						ownShares.Add(key, (ownMinutes, total));
					if(childMinutes > 0)
						ancestorShares.Add(key, (childMinutes, total));
				} else {
					var selectedMinutes = month.Where(x => selectedDivisions.Contains(x.DivisionId)).Sum(x => x.TotalMinutes);
					if(selectedMinutes > 0)
						ancestorShares.Add(key, (selectedMinutes, total));
				}
			}
		}

		var divisionIds = ownShares.Keys.Concat(ancestorShares.Keys).Select(x => x.DivisionId).Distinct().ToArray();
		var recipientIds = divisionIds.Concat(selectedDivisions).Distinct().ToArray();
		if(recipientIds.Length == 0)
			return [];

		var internalProjects = AssignedInternalProjects(session).Where(x => recipientIds.Contains(x.CostAllocationDivision!.Id));
		var recipients = internalProjects.Select(x => new { x.Id, DivisionId = x.CostAllocationDivision!.Id })
			.ToDictionary(x => x.Id, x => x.DivisionId);
		var internalIds = internalProjects.Select(x => x.Id);

		var directCosts = actualExpenses.Where(x => (x.Project == null && divisionIds.Contains(x.Division.Id))
				|| internalIds.Contains(x.Project!.Id))
			.Fetch(x => x.ExpenseArticle).ToList()
			.SelectMany(x => MonthlyExpenseAmounts(x, Amount(x.Cost, x.Vat, filter.WithVat), filter)
				.Select(part => new AllocationCost(x.Project == null ? x.Division.Id : recipients[x.Project.Id],
					part.Month, x.ExpenseArticle.Id, x.ExpenseArticle.Name, part.Amount)));

		var payrollCosts = divisionPayroll.Where(x => divisionIds.Contains(x.Employee.Division.Id))
			.Select(x => new AllocationCost(x.Employee.Division.Id, x.Month, null, DivisionPayrollArticle, x.Amount));
		var costs = directCosts.Concat(LoadInternalLabor()).Concat(payrollCosts).ToArray();
		// В сводном отчёте подразделения внутренний проект относится на своё МВЗ целиком.
		foreach(var cost in costs.Where(x => selectedDivisions.Contains(x.DivisionId)))
			ownShares.TryAdd((cost.DivisionId, cost.Month), (1, 1));

		return AllocateExpenses(costs, ownShares, divisions)
			.Concat(AllocateExpenses(costs, ancestorShares, divisions).Select(x => x with { IsAncestor = true }))
			.ToArray();

		IEnumerable<AllocationCost> LoadInternalLabor() {
			if(recipients.Count == 0)
				return [];

			var hours = hourlyEntries.Where(x => internalIds.Contains(x.Project!.Id))
				.GroupBy(x => new { ProjectId = x.Project!.Id, EmployeeId = x.Employee.Id, x.Date.Year, x.Date.Month })
				.Select(x => new { x.Key.ProjectId, x.Key.EmployeeId, x.Key.Year, x.Key.Month, Minutes = x.Sum(e => e.Minutes) })
				.ToList().Select(x => (DivisionId: recipients[x.ProjectId], x.EmployeeId, Month: new DateTime(x.Year, x.Month, 1), x.Minutes))
				.Where(x => selectedDivisions.Contains(x.DivisionId)
					|| ownShares.ContainsKey((x.DivisionId, x.Month))
					|| ancestorShares.ContainsKey((x.DivisionId, x.Month))).ToArray();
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

	record DivisionPayrollCost(DateTime Month, Employee Employee, decimal? Amount);

	readonly record struct LaborRate(decimal TotalCost, int TotalMinutes) {
		public decimal HourlyCost => TotalCost * 60 / TotalMinutes;
		public decimal Cost(int minutes) => Math.Round(TotalCost * minutes / TotalMinutes, 2, MidpointRounding.AwayFromZero);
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
