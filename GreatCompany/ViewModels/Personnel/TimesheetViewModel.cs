using System.Reactive.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using GreatCompany.Data.Analytics;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using GreatCompany.Integrations.Personnel;
using GreatCompany.Journal.ViewModels.Personnel;
using GreatCompany.ViewModels.Analytics;
using NHibernate;
using QS.Dialog;
using QS.DomainModel.UoW;
using QS.Navigation;
using QS.Project.Domain;
using QS.ViewModels.Dialog;
using ReactiveUI;

namespace GreatCompany.ViewModels.Personnel;

public class TimesheetViewModel : DialogViewModelBase {
	public const decimal MinYear = 1000;
	// Для запросов за год нужна дата начала следующего года.
	public const decimal MaxYear = 9998;

	readonly IUnitOfWorkFactory uowFactory;
	readonly WorklogsImport worklogs;
	readonly IInteractiveService interactive;
	int? eventId;

	public TimesheetViewModel(INavigationManager navigation, IUnitOfWorkFactory uowFactory, WorklogsImport worklogs,
		IInteractiveService interactive) : base(navigation) {
		this.uowFactory = uowFactory;
		this.worklogs = worklogs;
		this.interactive = interactive;
		Title = "Табель";
		using(var uow = uowFactory.Create()) {
			var all = uow.Session.Query<Division>().ToList();
			Divisions = [
				new DivisionOption("Все подразделения", all.Select(d => d.Id).ToArray()),
				.. DivisionTree.Build(all).Select(d => new DivisionOption(new string(' ', 4 * d.Depth) + d.Division.Name, d.Ids))
			];
		}
		division = Divisions[0];

		SaveHoursCommand = ReactiveCommand.Create(() => SaveHours(clear: false));
		ClearHoursCommand = ReactiveCommand.Create(() => SaveHours(clear: true));
		SaveEventCommand = ReactiveCommand.Create(SaveEvent);
		DeleteEventCommand = ReactiveCommand.Create(DeleteEvent);
		RefreshCommand = ReactiveCommand.Create(Refresh);
		OpenCalendarCommand = ReactiveCommand.Create(OpenCalendar);
		var openPayroll = ReactiveCommand.Create<int>(OpenPayrollAccrual, this.WhenAnyValue(x => x.IsBusy).Select(busy => !busy));
		openPayroll.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		OpenPayrollAccrualCommand = openPayroll;
		var loadWorklogs = ReactiveCommand.CreateFromTask(() => LoadWorklogs(null));
		loadWorklogs.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		LoadWorklogsCommand = loadWorklogs;
		var loadEmployeeWorklogs = ReactiveCommand.CreateFromTask(() =>
			SelectedEmployeeId is int id ? LoadWorklogs(id) : Task.CompletedTask);
		loadEmployeeWorklogs.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		LoadEmployeeWorklogsCommand = loadEmployeeWorklogs;
		Refresh();
	}

	public static IReadOnlyList<string> Months => AnalyticsViewModelBase.Months;
	public static IReadOnlyList<TimesheetEventKind> EventKinds { get; } = Enum.GetValues<TimesheetEventKind>();
	public IReadOnlyList<DivisionOption> Divisions { get; }

	int year = DateTime.Today.Year;
	public int Year { get => year; set => SetAndRefresh(ref year, value); }
	int monthIndex = DateTime.Today.Month - 1;
	public int MonthIndex { get => monthIndex; set => SetAndRefresh(ref monthIndex, value); }
	DivisionOption? division;
	public DivisionOption? Division { get => division; set => SetAndRefresh(ref division, value); }
	bool showPayrollHours;
	public bool ShowPayrollHours { get => showPayrollHours; set => SetField(ref showPayrollHours, value); }

	Timesheet table = Timesheet.Empty;
	public Timesheet Table { get => table; private set => SetField(ref table, value); }
	public int? SelectedEmployeeId { get; private set; }
	public DateTime? SelectedDate { get; private set; }
	public bool HasSelection => SelectedEmployeeId.HasValue && SelectedDate.HasValue;
	public bool HasEvent => eventId.HasValue;
	bool hasManualHours;
	public bool HasManualHours { get => hasManualHours; private set => SetField(ref hasManualHours, value); }

	string selectionTitle = "";
	public string SelectionTitle { get => selectionTitle; private set => SetField(ref selectionTitle, value); }
	string? hours;
	public string? Hours { get => hours; set => SetField(ref hours, value); }
	TimesheetEventKind? eventKind;
	public TimesheetEventKind? EventKind { get => eventKind; set => SetField(ref eventKind, value); }
	DateTime? eventStart;
	public DateTime? EventStart { get => eventStart; set => SetField(ref eventStart, value); }
	DateTime? eventEnd;
	public DateTime? EventEnd { get => eventEnd; set => SetField(ref eventEnd, value); }
	string? error;
	public string? Error { get => error; private set => SetField(ref error, value); }

	public ICommand SaveHoursCommand { get; }
	public ICommand ClearHoursCommand { get; }
	public ICommand SaveEventCommand { get; }
	public ICommand DeleteEventCommand { get; }
	public ICommand RefreshCommand { get; }
	public ICommand OpenCalendarCommand { get; }
	public ICommand OpenPayrollAccrualCommand { get; }
	public ICommand LoadWorklogsCommand { get; }
	public ICommand LoadEmployeeWorklogsCommand { get; }

	public void SelectCell(TimesheetRow row, int dayIndex) {
		if(dayIndex < 0 || dayIndex >= Table.Dates.Count) {
			SelectedDate = null;
			Error = null;
			LoadEditor();
			return;
		}
		var date = Table.Dates[dayIndex].Date;
		if(SelectedEmployeeId == row.EmployeeId && SelectedDate == date)
			return;

		SelectedEmployeeId = row.EmployeeId;
		SelectedDate = date;
		Error = null;
		LoadEditor();
	}

	void Refresh() {
		Error = null;
		if(Year < MinYear || Year > MaxYear || MonthIndex is < 0 or > 11 || Division == null) {
			Table = Timesheet.Empty;
		} else {
			using var uow = uowFactory.Create();
			Table = Timesheet.Load(uow.Session, new DateTime(Year, MonthIndex + 1, 1), Division.Ids);
		}
		LoadEditor();
	}

	void LoadEditor() {
		var row = Table.Rows.FirstOrDefault(x => x.EmployeeId == SelectedEmployeeId);
		var day = Table.Dates.FirstOrDefault(x => x.Date == SelectedDate);
		if(row == null || day == null) {
			SelectedEmployeeId = null;
			SelectedDate = null;
			SelectionTitle = "";
			eventId = null;
			HasManualHours = false;
		} else {
			var cell = row.Cells[day.Date.Day - 1];
			SelectionTitle = $"{row.Name} · {day.Date:dd.MM.yyyy} · Дейофы за {day.Date.Year} год: {row.UsedDaysOff}/{TimesheetRules.DayOffLimit}";
			Hours = cell.Minutes is int minutes ? TimesheetRules.FormatMinutes(minutes) : null;
			HasManualHours = cell.ManualMinutes.HasValue;
			eventId = cell.Event?.Id;
			EventKind = cell.Event?.Kind;
			EventStart = cell.Event?.StartDate ?? day.Date;
			EventEnd = cell.Event?.EndDate ?? day.Date;
		}
		OnPropertyChanged(nameof(HasSelection));
		OnPropertyChanged(nameof(HasEvent));
	}

	void SaveHours(bool clear) {
		if(SelectedDate is not DateTime date)
			return;
		var minutes = 0;
		if(!clear && !TimesheetRules.TryParseMinutes(Hours, out minutes)) {
			Error = "Укажите время от 0 до 24 часов, например 8, 8.5 или 8:30.";
			return;
		}
		EditEmployee((session, employee) => {
			Timesheet.SaveHours(session, employee, date, clear ? null : minutes);
			return null;
		});
	}

	void SaveEvent() {
		if(EventStart is not DateTime from || EventEnd is not DateTime to || EventKind is not TimesheetEventKind kind
			|| from.Year < MinYear || to.Year > MaxYear || from.Date > to.Date) {
			Error = $"Выберите вид события и корректный период в диапазоне {MinYear}–{MaxYear}.";
			return;
		}
		EditEmployee((session, employee) => Timesheet.SaveEvent(session, employee, eventId, from.Date, to.Date, kind));
	}

	void DeleteEvent() {
		if(eventId is not int id)
			return;
		EditEmployee((session, employee) => {
			Timesheet.DeleteEvent(session, employee, id);
			return null;
		});
	}

	void OpenCalendar() {
		var page = NavigationManager.OpenViewModel<CalendarImportViewModel, int>(this, Year, OpenPageOptions.AsSlave);
		page.PageClosed += (_, args) => {
			if(args.CloseSource == CloseSource.Save)
				Refresh();
		};
	}

	void OpenPayrollAccrual(int employeeId) {
		var month = Table.Dates[0].Date;
		using var uow = uowFactory.Create();
		var id = uow.Session.Query<PayrollAccrual>().Where(a => a.Employee.Id == employeeId && a.Month == month)
			.Select(a => a.Id).SingleOrDefault();
		if(id != 0) {
			NavigationManager.OpenViewModel<PayrollAccrualViewModel, IEntityUoWBuilder>(this, EntityUoWBuilder.ForOpen(id));
			return;
		}

		var page = NavigationManager.OpenViewModel<PayrollAccrualViewModel, IEntityUoWBuilder, Timesheet, int>(
			this, EntityUoWBuilder.ForCreate(), Table, employeeId, OpenPageOptions.AsSlave);
		if(page != null) {
			page.PageClosed += (_, _) => {
				// Оформление аванса сохраняет начисление до открытия расхода, поэтому карточку могут закрыть через «Отмену» уже после сохранения.
				if(page.ViewModel.Entity.Id != 0)
					Refresh();
			};
		}
	}

	async Task LoadWorklogs(int? employeeId) {
		if(IsBusy || Table.Dates.Count == 0)
			return;

		var month = Table.Dates[0].Date;
		Error = null;
		using(BeginBusyOperation("Загрузка часов из Worklogs…")) {
			if(await ImportWorklogs(month, employeeId)
				&& interactive.Question("Часы загружены, но часть трудозатрат не привязана к проектам. Открыть журнал привязок?", Title)
				&& await OpenProjectMappings())
				await ImportWorklogs(month, employeeId);
		}
	}

	async Task<bool> ImportWorklogs(DateTime month, int? employeeId) {
		var result = await worklogs.Import(month, employeeId);
		if(result.Error != null) {
			Error = result.Error;
			return false;
		}

		Refresh();
		if(result.UnlinkedUsers > 0)
			interactive.ShowMessage(ImportanceLevel.Info, $"Пользователи Worklogs без привязки к сотруднику: {result.UnlinkedUsers}.", Title);
		return result.HasUnmappedHours;
	}

	Task<bool> OpenProjectMappings() {
		var page = NavigationManager.OpenViewModel<WorklogsProjectJournalViewModel>(this, OpenPageOptions.AsSlave);
		if(page == null)
			return Task.FromResult(false);

		var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		page.PageClosed += (_, _) => completion.TrySetResult(page.ViewModel.MappingsChanged);
		return completion.Task;
	}

	void EditEmployee(Func<ISession, Employee, string?> change) {
		if(SelectedEmployeeId is int id)
			Edit(session => session.Get<Employee>(id, LockMode.Upgrade) is Employee employee
				? change(session, employee)
				: "Сотрудник уже удалён. Обновите табель.");
	}

	void Edit(Func<ISession, string?> change) {
		using(var uow = uowFactory.Create()) {
			using var transaction = uow.Session.BeginTransaction();
			Error = change(uow.Session);
			if(Error != null)
				return;
			transaction.Commit();
		}
		Refresh();
	}

	void SetAndRefresh<T>(ref T field, T value, [CallerMemberName] string propertyName = "") {
		if(SetField(ref field, value, propertyName))
			Refresh();
	}
}
