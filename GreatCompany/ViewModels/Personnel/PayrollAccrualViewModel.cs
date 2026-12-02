using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using QS.Dialog;
using QS.DomainModel.NotifyChange;
using QS.DomainModel.UoW;
using QS.Project.Domain;
using QS.Validation;
using ReactiveUI;

namespace GreatCompany.ViewModels.Personnel;

public class PayrollAccrualViewModel : CardViewModelBase<PayrollAccrual> {
	readonly IUnitOfWorkFactory uowFactory;

	public PayrollAccrualViewModel(IEntityUoWBuilder uowBuilder, CardDependencies deps, IUnitOfWorkFactory uowFactory,
		Timesheet? timesheet = null, int employeeId = 0) : base(uowBuilder, deps) {
		this.uowFactory = uowFactory;
		if(timesheet != null) {
			Entity.Employee = UoW.GetById<Employee>(employeeId);
			Entity.Month = timesheet.Dates[0].Date;
			Entity.Salary = Entity.Employee.Salary;
			ApplyTimesheetHours(timesheet);
			Entity.Lines.Add(new PayrollAccrualLine {
				PayrollAccrual = Entity, Kind = PayrollAccrualLineKind.Hourly,
				Description = "По часам табеля", Amount = Entity.PayForHours ?? 0
			});
		}
		Lines = new ObservableCollection<PayrollAccrualLine>(Entity.Lines.OrderBy(line => line.IsManual).ThenBy(line => line.Id));
		foreach(var line in Lines)
			line.PropertyChanged += LineChanged;

		AddLineCommand = ReactiveCommand.Create(AddLine);
		RemoveLineCommand = ReactiveCommand.Create<PayrollAccrualLine>(RemoveLine);
		var refreshHours = ReactiveCommand.Create(RefreshHours);
		refreshHours.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		RefreshHoursCommand = refreshHours;
		LoadPayments();
		deps.ChangeWatcher.BatchSubscribeOnEntity<ActualExpense>(OnExpensesChanged);

		Title = Entity.Title;
		SaveCommand.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
	}

	public string? CalculationNotice => Entity.Salary == null ? "Укажите месячный оклад в карточке сотрудника и откройте начисление заново."
		: Entity.NormMinutes == 0 ? "В выбранном месяце нет рабочих дней по календарю." : null;
	public ObservableCollection<PayrollAccrualLine> Lines { get; }
	public ICommand AddLineCommand { get; }
	public ICommand RemoveLineCommand { get; }
	public ICommand RefreshHoursCommand { get; }
	public IReadOnlyList<ActualExpense> Payments { get; private set; } = [];
	public decimal Gross => Entity.Gross;
	public decimal Paid => Payments.Sum(expense => expense.Cost ?? 0);
	public decimal Remaining => Gross - Paid;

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

	void AddLine() {
		var line = new PayrollAccrualLine { PayrollAccrual = Entity, Kind = PayrollAccrualLineKind.Manual };
		line.PropertyChanged += LineChanged;
		Entity.Lines.Add(line);
		Lines.Add(line);
		HasChanges = true;
	}

	void RemoveLine(PayrollAccrualLine line) {
		if(!line.IsManual)
			return;
		line.PropertyChanged -= LineChanged;
		Entity.Lines.Remove(line);
		Lines.Remove(line);
		HasChanges = true;
		RefreshTotals();
	}

	void LineChanged(object? sender, PropertyChangedEventArgs e) {
		HasChanges = true;
		if(e.PropertyName == nameof(PayrollAccrualLine.Amount))
			RefreshTotals();
	}

	void RefreshTotals() {
		OnPropertyChanged(nameof(Gross));
		OnPropertyChanged(nameof(Remaining));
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
