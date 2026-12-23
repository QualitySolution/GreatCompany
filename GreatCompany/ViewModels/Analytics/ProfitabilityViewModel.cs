using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Avalonia.Collections;
using Avalonia.Threading;
using GreatCompany.Data.Analytics;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using GreatCompany.ViewModels.CashFlow;
using NHibernate;
using NHibernate.Linq;
using QS.Dialog;
using QS.DomainModel.NotifyChange;
using QS.DomainModel.UoW;
using QS.Navigation;
using QS.Permissions;
using QS.Project.Domain;
using QS.ViewModels.Dialog;
using ReactiveUI;
using static QS.Utilities.Numeric.MoneyFormatter;

namespace GreatCompany.ViewModels.Analytics;

public enum ProfitabilityPeriod {
	[Display(Name = "Месяц")] Month,
	[Display(Name = "Период")] Range,
	[Display(Name = "За всё время")] AllTime
}

public record ProfitabilityScope(string Title, int? ProjectId = null, int? DivisionId = null,
	IReadOnlyCollection<int>? DivisionIds = null);

public record ProfitabilitySummaryRow(string Title, string Plan, string Actual);

public record ProfitabilityPaymentRow(int Id, string Title);

public record ProfitabilityIncomeRow(string Month, string Date, string Source, string Article, string Purpose,
	string Plan, string Actual, int? PlanId, IReadOnlyList<ProfitabilityPaymentRow> Payments);

public record ProfitabilityDetailRow(string Month, string Date, string Source, string Article, string Purpose,
	decimal? PlanAmount, decimal? ActualAmount, string Group = "", string Hours = "", string HourlyCost = "") {
	public string DateOrMonth => Date.Length == 0 ? Month : Date;
	public string Plan => FormatWholeUnits(PlanAmount);
	public string Actual => FormatWholeUnits(ActualAmount);
}

public class ProfitabilityViewModel : DialogViewModelBase, IDisposable {
	const int MinYear = 1000;
	const int MaxYear = 9998;
	const string DirectProjectExpenses = "Прямые расходы проекта";
	const string DirectDivisionExpenses = "Прямые расходы подразделения";
	const string Labor = "Трудозатраты";
	const string AllocatedDivisionExpenses = "Распределённые расходы подразделений";
	const string AllocatedAncestorExpenses = "Распределённые расходы вышестоящих подразделений";
	static readonly ProfitabilityScope Company = new("Вся компания");

	readonly IUnitOfWorkFactory uowFactory;
	bool updatingScopes;
	bool disposed;

	public ProfitabilityViewModel(INavigationManager navigation, IUnitOfWorkFactory uowFactory,
		IEntityChangeWatcher changeWatcher, ICurrentPermissionService? permissions = null) : base(navigation) {
		if(permissions?.ValidateEntityPermission(typeof(PayrollAccrual)).CanRead == false)
			throw new AbortCreatingPageException("Для просмотра отчёта нужен доступ к начислениям зарплаты.", "Рентабельность");

		this.uowFactory = uowFactory;
		Title = "Рентабельность";
		PreviousMonthCommand = Command(() => ShiftMonth(-1));
		NextMonthCommand = Command(() => ShiftMonth(1));
		RefreshCommand = Command(() => Refresh(reloadScopes: true));

		Refresh(reloadScopes: true);
		changeWatcher.BatchSubscribeOnEntity(OnDataChanged, typeof(ActualIncome), typeof(PlannedIncome),
			typeof(ActualExpense), typeof(PlannedExpense), typeof(TimesheetEntry), typeof(PayrollAccrual),
			typeof(PayrollAccrualLine), typeof(Project), typeof(Division), typeof(Employee),
			typeof(IncomeArticle), typeof(ExpenseArticle));
	}

	public static IReadOnlyList<string> Months => AnalyticsViewModelBase.Months;
	public static IReadOnlyList<ProfitabilityPeriod> Periods { get; } = Enum.GetValues<ProfitabilityPeriod>();

	IReadOnlyList<ProfitabilityScope> scopes = [Company];
	public IReadOnlyList<ProfitabilityScope> Scopes { get => scopes; private set => SetField(ref scopes, value); }

	ProfitabilityScope scope = Company;
	public ProfitabilityScope Scope {
		get => scope;
		set {
			if(!updatingScopes)
				SetAndRefresh(ref scope, value ?? Company);
		}
	}

	ProfitabilityPeriod period;
	public ProfitabilityPeriod Period {
		get => period;
		set {
			if(!SetField(ref period, value))
				return;
			OnPropertyChanged(nameof(IsSingleMonth));
			OnPropertyChanged(nameof(IsRange));
			OnPropertyChanged(nameof(HasMonthSelection));
			Refresh();
		}
	}

	public bool IsSingleMonth => Period == ProfitabilityPeriod.Month;
	public bool IsRange => Period == ProfitabilityPeriod.Range;
	public bool HasMonthSelection => Period != ProfitabilityPeriod.AllTime;

	int fromYear = DateTime.Today.Year;
	public int FromYear { get => fromYear; set => SetAndRefresh(ref fromYear, value); }
	int fromMonthIndex = DateTime.Today.Month - 1;
	public int FromMonthIndex { get => fromMonthIndex; set => SetAndRefresh(ref fromMonthIndex, value); }
	int toYear = DateTime.Today.Year;
	public int ToYear { get => toYear; set => SetAndRefresh(ref toYear, value); }
	int toMonthIndex = DateTime.Today.Month - 1;
	public int ToMonthIndex { get => toMonthIndex; set => SetAndRefresh(ref toMonthIndex, value); }
	bool withVat;
	public bool WithVat { get => withVat; set => SetAndRefresh(ref withVat, value); }

	IReadOnlyList<ProfitabilitySummaryRow> summary = [];
	public IReadOnlyList<ProfitabilitySummaryRow> Summary { get => summary; private set => SetField(ref summary, value); }
	IReadOnlyList<ProfitabilityIncomeRow> income = [];
	public IReadOnlyList<ProfitabilityIncomeRow> Income { get => income; private set => SetField(ref income, value); }
	DataGridCollectionView expenses = new(Array.Empty<ProfitabilityDetailRow>());
	public DataGridCollectionView Expenses { get => expenses; private set => SetField(ref expenses, value); }
	string expenseSummary = "В расходах учтены прямые операции и трудозатраты.";
	public string ExpenseSummary { get => expenseSummary; private set => SetField(ref expenseSummary, value); }
	string? status;
	public string? Status { get => status; private set => SetField(ref status, value); }

	public ICommand PreviousMonthCommand { get; }
	public ICommand NextMonthCommand { get; }
	public ICommand RefreshCommand { get; }

	public void OpenPlannedIncome(int id) =>
		NavigationManager.OpenViewModel<PlannedIncomeViewModel, IEntityUoWBuilder>(this, EntityUoWBuilder.ForOpen(id), OpenPageOptions.AsSlave);

	public void OpenActualIncome(int id) =>
		NavigationManager.OpenViewModel<ActualIncomeViewModel, IEntityUoWBuilder>(this, EntityUoWBuilder.ForOpen(id), OpenPageOptions.AsSlave);

	void ShiftMonth(int direction) {
		if(!IsValidMonth(FromYear, FromMonthIndex))
			return;
		var next = new DateTime(FromYear, FromMonthIndex + 1, 1).AddMonths(direction);
		if(next.Year is < MinYear or > MaxYear)
			return;

		SetField(ref fromYear, next.Year, nameof(FromYear));
		SetField(ref fromMonthIndex, next.Month - 1, nameof(FromMonthIndex));
		Refresh();
	}

	void SetAndRefresh<T>(ref T field, T value, [CallerMemberName] string propertyName = "") {
		if(SetField(ref field, value, propertyName))
			Refresh();
	}

	void Refresh(bool reloadScopes = false) {
		DateTime? from = null;
		DateTime? until = null;
		string? periodError = null;
		if(HasMonthSelection) {
			if(!IsValidMonth(FromYear, FromMonthIndex) || (IsRange && !IsValidMonth(ToYear, ToMonthIndex))) {
				periodError = "Выберите месяц и год.";
			} else {
				from = new DateTime(FromYear, FromMonthIndex + 1, 1);
				var last = IsRange ? new DateTime(ToYear, ToMonthIndex + 1, 1) : from.Value;
				if(last < from)
					periodError = "Начало периода должно быть не позже конца.";
				until = last.AddMonths(1);
			}
		}
		if(periodError != null && !reloadScopes) {
			ShowReport(ProfitabilityReport.Empty, periodError);
			return;
		}

		using var uow = uowFactory.Create();
		using var transaction = uow.Session.BeginTransaction(IsolationLevel.RepeatableRead);
		if(reloadScopes)
			LoadScopes(uow.Session);
		var report = periodError == null
			? ProfitabilityReport.Build(uow.Session, new ProfitabilityFilter(Scope.ProjectId, Scope.DivisionIds, from, until, WithVat))
			: ProfitabilityReport.Empty;
		transaction.Commit();
		ShowReport(report, periodError);
	}

	void LoadScopes(ISession session) {
		var divisions = DivisionTree.Build(session.Query<Division>().ToList());
		var projects = session.Query<Project>().Fetch(x => x.Division).OrderBy(x => x.IsArchived)
			.ThenBy(x => x.Name).ThenBy(x => x.Id).ToList();
		var next = new[] { Company }
			.Concat(divisions.Select(x => new ProfitabilityScope(
				$"Подразделение · {new string(' ', x.Depth * 3)}{x.Division.Name}", DivisionId: x.Division.Id, DivisionIds: x.Ids)))
			.Concat(projects.Select(x => new ProfitabilityScope(
				$"Проект · {x.Name} ({x.Division.Name}){(x.IsArchived ? " · архивный" : "")}", ProjectId: x.Id)))
			.ToArray();
		var selection = next.FirstOrDefault(x => x.ProjectId == Scope.ProjectId && x.DivisionId == Scope.DivisionId) ?? Company;
		updatingScopes = true;
		try {
			Scopes = next;
			scope = selection;
			OnPropertyChanged(nameof(Scope));
		} finally {
			updatingScopes = false;
		}
	}

	void ShowReport(ProfitabilityReport report, string? periodError) {
		var validPeriod = periodError == null;
		Summary = [
			new("Поступления, ₽", FormatWholeUnits(validPeriod ? report.IncomePlan : null),
				FormatWholeUnits(validPeriod ? report.IncomeActual : null)),
			new("Учтённые расходы, ₽", FormatWholeUnits(validPeriod ? report.ExpensePlan : null),
				FormatWholeUnits(validPeriod ? report.ExpenseActual : null)),
			new("Маржа, ₽", "—", FormatWholeUnits(validPeriod ? report.Margin : null)),
			new("Маржа, %", "—", report.MarginPercent is decimal percent ? percent.ToString("N1", ApplicationConstants.DisplayCulture) + " %" : "—")
		];
		Income = report.Income.Select(IncomeRow).ToArray();
		var rows = report.DirectExpenses.OrderByDescending(x => x.HasProject).Select(OperationRow)
			.Concat(report.Labor.Select(x => new ProfitabilityDetailRow(
				CashFlowTable.MonthTitle(x.Month), "", "", x.Employee,
				x.Actual == null ? "Нет начисления за месяц" : "", null, x.Actual, Labor,
				TimesheetRules.FormatMinutes(x.Minutes), FormatWholeUnits(x.HourlyCost))))
			.Concat(report.AllocatedExpenses.Select(x => new ProfitabilityDetailRow(
				CashFlowTable.MonthTitle(x.Month), "", x.Division, x.Article,
				$"Доля {(Scope.ProjectId.HasValue ? "проекта" : "подразделения")} {x.Share.ToString("0.## %", ApplicationConstants.DisplayCulture)}",
				null, x.Actual, x.IsAncestor ? AllocatedAncestorExpenses : AllocatedDivisionExpenses)))
			.GroupBy(x => x.Group)
			.SelectMany(group => {
				var title = group.Key;
				if(group.Any(x => x.PlanAmount.HasValue))
					title += $" · План {FormatGroupAmount(group.Sum(x => x.PlanAmount), report.ExpensePlan)}";
				var actual = group.Any(x => x.ActualAmount.HasValue) ? group.Sum(x => x.ActualAmount) : null;
				title += $" · Факт {FormatGroupAmount(actual, report.ExpenseActual)}";
				return group.Select(row => row with { Group = title });
			})
			.ToArray();
		var groups = new DataGridCollectionView(rows);
		groups.GroupDescriptions.Add(new DataGridPathGroupDescription(nameof(ProfitabilityDetailRow.Group)));
		Expenses = groups;
		ExpenseSummary = report.AllocatedExpenses.Count > 0
			? "В расходах учтены прямые операции, трудозатраты и доли расходов подразделений."
			: "В расходах учтены прямые операции и трудозатраты.";
		var message = periodError;
		if(report.IsPreliminary)
			message = "Итоги предварительные. Для части трудозатрат нет начисления зарплаты.";
		else if(validPeriod && report.Income.Count == 0 && rows.Length == 0)
			message = "За выбранный период операций нет.";
		Status = message;
	}

	void OnDataChanged(EntityChangeEvent[] changes) {
		var reloadScopes = changes.Any(x => x.EntityClass == typeof(Project) || x.EntityClass == typeof(Division));
		Dispatcher.UIThread.Post(() => {
			if(!disposed)
				Refresh(reloadScopes);
		});
	}

	public void Dispose() => disposed = true;

	static ProfitabilityIncomeRow IncomeRow(ProfitabilityIncome row) {
		var date = FormatDate(row.Date);
		if(row.Payments.Count > 1)
			date = $"{date} · платежи ({row.Payments.Count})";
		else if(row.PlanId != null && row.Payments.Count == 1 && row.Payments[0].Date != row.Date)
			date = $"{date} / {FormatDate(row.Payments[0].Date)}";

		var payments = row.Payments.Select(x => new ProfitabilityPaymentRow(x.Id,
			$"{FormatDate(x.Date)} · {FormatWholeUnits(x.Amount, unit: ApplicationConstants.RubleSymbol)} · {x.Purpose}")).ToArray();
		return new ProfitabilityIncomeRow(CashFlowTable.MonthTitle(row.Month), date, row.Source, row.Article,
			row.Purpose, FormatWholeUnits(row.Plan), FormatWholeUnits(row.Actual), row.PlanId, payments);
	}

	static ProfitabilityDetailRow OperationRow(ProfitabilityOperation row) =>
		new(CashFlowTable.MonthTitle(row.Month), row.OriginalAmount.HasValue ? "" : FormatDate(row.Date), row.Source, row.Article,
			row.OriginalAmount.HasValue
				? $"{row.Purpose} · {FormatDate(row.Date)} · Всего {FormatWholeUnits(row.OriginalAmount, unit: ApplicationConstants.RubleSymbol)}"
				: row.Purpose, row.Plan, row.Actual,
			row.HasProject ? DirectProjectExpenses : DirectDivisionExpenses);

	static string FormatGroupAmount(decimal? amount, decimal total) {
		var formatted = FormatWholeUnits(amount, unit: ApplicationConstants.RubleSymbol);
		return amount.HasValue && total != 0
			? $"{formatted} ({(amount.Value / total).ToString("0.# %", ApplicationConstants.DisplayCulture)})"
			: formatted;
	}

	static string FormatDate(DateTime date) => date.ToString("dd.MM.yyyy", ApplicationConstants.DisplayCulture);
	static bool IsValidMonth(int year, int monthIndex) => year is >= MinYear and <= MaxYear && monthIndex is >= 0 and <= 11;

	static ICommand Command(Action action) {
		var command = ReactiveCommand.Create(action);
		command.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		return command;
	}
}
