using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reactive.Linq;
using System.Windows.Input;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using GreatCompany.Integrations.Personnel;
using GreatCompany.ViewModels.CashFlow;
using QS.Dialog;
using QS.DomainModel.NotifyChange;
using QS.DomainModel.UoW;
using QS.Navigation;
using QS.Project.Domain;
using QS.Validation;
using ReactiveUI;

namespace GreatCompany.ViewModels.Personnel;

public class PayrollAccrualViewModel : CardViewModelBase<PayrollAccrual> {
	readonly IUnitOfWorkFactory uowFactory;
	readonly WorklogsImport worklogs;
	bool loadWorklogsOnOpen;

	public PayrollAccrualViewModel(IEntityUoWBuilder uowBuilder, CardDependencies deps, IUnitOfWorkFactory uowFactory,
		WorklogsImport worklogs, Timesheet? timesheet = null, int employeeId = 0) : base(uowBuilder, deps) {
		this.uowFactory = uowFactory;
		this.worklogs = worklogs;
		if(timesheet != null) {
			Entity.Employee = UoW.GetById<Employee>(employeeId);
			Entity.Month = timesheet.Dates[0].Date;
			Entity.Salary = Entity.Employee.Salary;
			Entity.OfficialSalary = Entity.Employee.OfficialSalary;
			ApplyTimesheetHours(timesheet);
			Entity.AddBaseLine();
		}
		Lines = new ObservableCollection<PayrollAccrualLine>(Entity.Lines.OrderBy(line => line.IsManual).ThenBy(line => line.Id));
		foreach(var line in Lines)
			line.PropertyChanged += LineChanged;

		AddLineCommand = ReactiveCommand.Create(AddLine);
		RemoveLineCommand = ReactiveCommand.Create<PayrollAccrualLine>(RemoveLine);
		var refreshHours = ReactiveCommand.Create(RefreshHours);
		refreshHours.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		RefreshHoursCommand = refreshHours;
		var refreshAccruals = ReactiveCommand.CreateFromTask(RefreshWorklogsAccruals,
			this.WhenAnyValue(x => x.IsBusy).Select(busy => !busy && HasWorklogsUser));
		refreshAccruals.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		RefreshWorklogsAccrualsCommand = refreshAccruals;
		var pay = ReactiveCommand.Create<PayrollPaymentKind>(Pay);
		pay.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		PayCommand = pay;
		loadWorklogsOnOpen = uowBuilder.IsNewEntity && HasWorklogsUser;
		LoadPayments();
		deps.ChangeWatcher.BatchSubscribeOnEntity<ActualExpense>(OnExpensesChanged);
		Entity.PropertyChanged += (_, args) => {
			if(args.PropertyName == nameof(PayrollAccrual.OfficialSalary))
				RefreshTotals();
		};

		Title = Entity.Title;
		SaveCommand.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
	}

	public string? CalculationNotice => Entity.Salary == null ? "Укажите месячный оклад в карточке сотрудника и откройте начисление заново."
		: Entity.MissingHourlyNorm ? "В выбранном месяце нет рабочих дней по календарю." : null;
	public ObservableCollection<PayrollAccrualLine> Lines { get; }
	public ICommand AddLineCommand { get; }
	public ICommand RemoveLineCommand { get; }
	public ICommand RefreshHoursCommand { get; }
	public ICommand RefreshWorklogsAccrualsCommand { get; }
	public ICommand PayCommand { get; }
	public bool HasWorklogsUser => Entity.Employee.TimeTrackingUserId is > 0;
	public IReadOnlyList<ActualExpense> Payments { get; private set; } = [];
	public decimal Gross => Entity.Gross;
	public decimal Net => Entity.Net;
	public decimal Supplement => Gross - Entity.OfficialSalary;
	public decimal Paid => Payments.Where(expense => !expense.IsInsuranceContribution).Sum(expense => expense.Cost ?? 0);
	public decimal Remaining => Gross - Paid;
	public decimal OfficialAdvanceRemaining => RemainingAdvance(PayrollPaymentKind.OfficialAdvance);
	public decimal UnofficialAdvanceRemaining => RemainingAdvance(PayrollPaymentKind.UnofficialAdvance);
	public decimal OfficialSalaryRemaining => Entity.RemainingSalary(Payments).Official;
	public decimal UnofficialSalaryRemaining => Entity.RemainingSalary(Payments).Unofficial;
	public decimal InsuranceContributionsRemaining => Entity.RemainingInsuranceContributions(Payments);

	public void LoadWorklogsOnOpen() {
		if(loadWorklogsOnOpen && RefreshWorklogsAccrualsCommand.CanExecute(null)) {
			loadWorklogsOnOpen = false;
			RefreshWorklogsAccrualsCommand.Execute(null);
		}
	}

	async Task RefreshWorklogsAccruals() {
		using var operation = BeginBusyOperation("Загрузка начислений из Worklogs…", canCancel: true);
		var token = operation.CancellationToken;
		IReadOnlyList<(string Description, decimal Amount)> entries;
		try {
			entries = await worklogs.GetAccruals(Entity.Month, Entity.Employee.TimeTrackingUserId!.Value, token);
		} catch(OperationCanceledException) when(token.IsCancellationRequested) {
			return;
		}
		if(token.IsCancellationRequested)
			return;

		var previous = Lines.Where(line => line.Kind == PayrollAccrualLineKind.Worklogs).ToArray();
		if(previous.Select(line => (line.Description, line.Amount)).SequenceEqual(entries))
			return;

		foreach(var line in previous)
			DetachLine(line);
		foreach(var (description, amount) in entries) {
			AttachLine(new PayrollAccrualLine {
				PayrollAccrual = Entity, Kind = PayrollAccrualLineKind.Worklogs, Description = description, Amount = amount
			});
		}
		RefreshTotals();
	}

	public override void Dispose() {
		RequestCancelBusyOperation();
		base.Dispose();
	}

	void RefreshHours() {
		using var uow = uowFactory.Create();
		var timesheet = Timesheet.Load(uow.Session, Entity.Month, Entity.Employee.Id);
		var hourlyLine = Entity.Lines.SingleOrDefault(line => line.Kind == PayrollAccrualLineKind.Hourly);
		ApplyTimesheetHours(timesheet);
		if(hourlyLine != null)
			hourlyLine.Amount = Entity.PayForHours ?? 0;
		OnPropertyChanged(nameof(CalculationNotice));
	}

	void ApplyTimesheetHours(Timesheet timesheet) {
		var row = timesheet.Rows.SingleOrDefault(r => r.EmployeeId == Entity.Employee.Id);
		Entity.NormMinutes = timesheet.Dates.Count(d => d.IsWorkingDay) * TimesheetRules.FullDayMinutes;
		Entity.PayrollMinutes = row?.Cells.Sum(c => c.PayrollMinutes ?? 0) ?? 0;
	}

	void AddLine() => AttachLine(new PayrollAccrualLine { PayrollAccrual = Entity, Kind = PayrollAccrualLineKind.Manual });

	void AttachLine(PayrollAccrualLine line) {
		line.PropertyChanged += LineChanged;
		Entity.Lines.Add(line);
		Lines.Add(line);
		HasChanges = true;
	}

	void RemoveLine(PayrollAccrualLine line) {
		if(line.IsManual) {
			DetachLine(line);
			RefreshTotals();
		}
	}

	void DetachLine(PayrollAccrualLine line) {
		line.PropertyChanged -= LineChanged;
		Entity.Lines.Remove(line);
		Lines.Remove(line);
		HasChanges = true;
	}

	void LineChanged(object? sender, PropertyChangedEventArgs e) {
		HasChanges = true;
		if(e.PropertyName == nameof(PayrollAccrualLine.Amount))
			RefreshTotals();
	}

	void RefreshTotals() {
		OnPropertyChanged(nameof(Gross));
		OnPropertyChanged(nameof(Supplement));
		OnPropertyChanged(nameof(Net));
		OnPropertyChanged(nameof(Remaining));
		OnPropertyChanged(nameof(OfficialSalaryRemaining));
		OnPropertyChanged(nameof(UnofficialSalaryRemaining));
		OnPropertyChanged(nameof(InsuranceContributionsRemaining));
	}

	public void OpenPayment(int expenseId) =>
		NavigationManager.OpenViewModel<ActualExpenseViewModel, IEntityUoWBuilder>(
			this, EntityUoWBuilder.ForOpen(expenseId), OpenPageOptions.AsSlave);

	void Pay(PayrollPaymentKind kind) {
		if(IsBusy || (Entity.Id == 0 && !Save()))
			return;

		var amount = kind switch {
			PayrollPaymentKind.OfficialAdvance or PayrollPaymentKind.UnofficialAdvance => RemainingAdvance(kind),
			PayrollPaymentKind.OfficialSalary => OfficialSalaryRemaining,
			PayrollPaymentKind.UnofficialSalary => UnofficialSalaryRemaining,
			PayrollPaymentKind.InsuranceContributions => InsuranceContributionsRemaining,
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
		};
		NavigationManager.OpenViewModel<ActualExpenseViewModel, IEntityUoWBuilder>(
			this, EntityUoWBuilder.ForCreate(), OpenPageOptions.AsSlave,
			configureViewModel: expense => expense.FillPayrollPayment(Entity.Id, kind, amount));
	}

	decimal RemainingAdvance(PayrollPaymentKind kind) {
		var advance = kind == PayrollPaymentKind.OfficialAdvance ? Entity.Employee.OfficialAdvance : Entity.Employee.UnofficialAdvance;
		var paid = Payments.Where(expense => expense.PayrollPaymentKind == kind).Sum(expense => expense.Cost ?? 0);
		return Math.Max(0m, advance - paid);
	}

	void OnExpensesChanged(EntityChangeEvent[] _) => LoadPayments();

	void LoadPayments() {
		if(Entity.Id == 0)
			return;
		using var uow = uowFactory.Create();
		Payments = uow.Session.Query<ActualExpense>().Where(expense => expense.PayrollAccrual!.Id == Entity.Id)
			.OrderBy(expense => expense.Date).ThenBy(expense => expense.Id).ToList();
		OnPropertyChanged(nameof(Payments));
		OnPropertyChanged(nameof(Paid));
		OnPropertyChanged(nameof(Remaining));
		OnPropertyChanged(nameof(OfficialAdvanceRemaining));
		OnPropertyChanged(nameof(UnofficialAdvanceRemaining));
		OnPropertyChanged(nameof(OfficialSalaryRemaining));
		OnPropertyChanged(nameof(UnofficialSalaryRemaining));
		OnPropertyChanged(nameof(InsuranceContributionsRemaining));
	}

	protected override bool Validate() {
		Validations.RemoveAll(request => request.ValidateObject is PayrollAccrualLine);
		Validations.AddRange(Entity.Lines.Select(line => new ValidationRequest(line)));
		if(!base.Validate())
			return false;
		if(Entity.Id != 0 || !UoW.Session.Query<PayrollAccrual>()
			.Any(a => a.Employee.Id == Entity.Employee.Id && a.Month == Entity.Month))
			return true;

		Deps.Interactive.ShowMessage(ImportanceLevel.Warning,
			"Начисление за этот месяц уже сохранено. Откройте его из табеля или журнала.", "Начисление уже существует");
		return false;
	}
}
