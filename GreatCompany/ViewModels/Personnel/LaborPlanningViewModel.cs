using System.Runtime.CompilerServices;
using System.Data;
using System.Windows.Input;
using GreatCompany.Data.Analytics;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using GreatCompany.Data.Planning;
using GreatCompany.ViewModels.Analytics;
using NHibernate;
using NHibernate.Linq;
using QS.Dialog;
using QS.DomainModel.UoW;
using QS.Navigation;
using QS.ViewModels.Dialog;
using ReactiveUI;

namespace GreatCompany.ViewModels.Personnel;

public record LaborPlanningProject(int Id, string Name, bool IsArchived) {
	public string Title => IsArchived ? $"{Name} (архивный)" : Name;
}

public record LaborPlanningLine(int ProjectId, string Project, int Minutes) {
	public string Hours => TimesheetRules.FormatMinutes(Minutes);
}

public record LaborPlanningEmployee(int Id, string Name, string Division, bool HasPlan, int NormMinutes,
	IReadOnlyList<LaborPlanningLine> Lines) {
	public string Norm => TimesheetRules.FormatMinutes(NormMinutes);
	public string Hours => HasPlan ? TimesheetRules.FormatMinutes(Lines.Sum(x => x.Minutes)) : "—";
	public string Remaining => HasPlan ? FormatDifference(NormMinutes - Lines.Sum(x => x.Minutes)) : "—";
	static string FormatDifference(int minutes) => (minutes < 0 ? "−" : "") + TimesheetRules.FormatMinutes(Math.Abs(minutes));
}

public class LaborPlanningViewModel : DialogViewModelBase {
	readonly IUnitOfWorkFactory uowFactory;
	IReadOnlyList<LaborPlanningProject> allProjects = [];

	public LaborPlanningViewModel(INavigationManager navigation, IUnitOfWorkFactory uowFactory) : base(navigation) {
		this.uowFactory = uowFactory;
		Title = "Планирование трудозатрат";
		using(var uow = uowFactory.Create()) {
			var divisions = uow.Session.Query<Division>().ToList();
			Divisions = [
				new DivisionOption("Все подразделения", divisions.Select(x => x.Id).ToArray()),
				.. DivisionTree.Build(divisions).Select(x => new DivisionOption(new string(' ', x.Depth * 4) + x.Division.Name, x.Ids))
			];
		}
		division = Divisions[0];
		FillCommand = Command(Fill);
		RefreshCommand = Command(Refresh);
		SaveHoursCommand = Command(() => SaveHours(false));
		DeleteHoursCommand = Command(() => SaveHours(true));
		Refresh();
	}

	public static IReadOnlyList<string> Months => AnalyticsViewModelBase.Months;
	public IReadOnlyList<DivisionOption> Divisions { get; }
	public ICommand FillCommand { get; }
	public ICommand RefreshCommand { get; }
	public ICommand SaveHoursCommand { get; }
	public ICommand DeleteHoursCommand { get; }

	int year = DateTime.Today.Year;
	public int Year { get => year; set => SetAndRefresh(ref year, value); }
	int monthIndex = DateTime.Today.Month - 1;
	public int MonthIndex { get => monthIndex; set => SetAndRefresh(ref monthIndex, value); }
	DivisionOption? division;
	public DivisionOption? Division { get => division; set => SetAndRefresh(ref division, value); }
	DateTime? Month => Year is >= 1000 and <= 9998 && MonthIndex is >= 0 and <= 11
		? new DateTime(Year, MonthIndex + 1, 1) : null;

	IReadOnlyList<LaborPlanningEmployee> employees = [];
	public IReadOnlyList<LaborPlanningEmployee> Employees { get => employees; private set => SetField(ref employees, value); }
	LaborPlanningEmployee? selectedEmployee;
	public LaborPlanningEmployee? SelectedEmployee {
		get => selectedEmployee;
		set {
			if(!SetField(ref selectedEmployee, value))
				return;
			Lines = value?.Lines ?? [];
			Projects = allProjects.Where(x => !x.IsArchived || Lines.Any(line => line.ProjectId == x.Id)).ToArray();
			SelectedLine = null;
			SelectedProject = null;
			Hours = null;
			OnPropertyChanged(nameof(HasSelection));
		}
	}
	public bool HasSelection => SelectedEmployee != null;

	IReadOnlyList<LaborPlanningLine> lines = [];
	public IReadOnlyList<LaborPlanningLine> Lines { get => lines; private set => SetField(ref lines, value); }
	IReadOnlyList<LaborPlanningProject> projects = [];
	public IReadOnlyList<LaborPlanningProject> Projects { get => projects; private set => SetField(ref projects, value); }
	LaborPlanningLine? selectedLine;
	public LaborPlanningLine? SelectedLine {
		get => selectedLine;
		set {
			if(SetField(ref selectedLine, value) && value != null)
				SelectedProject = Projects.FirstOrDefault(x => x.Id == value.ProjectId);
		}
	}
	LaborPlanningProject? selectedProject;
	public LaborPlanningProject? SelectedProject {
		get => selectedProject;
		set {
			if(SetField(ref selectedProject, value))
				Hours = Lines.FirstOrDefault(x => x.ProjectId == value?.Id)?.Hours;
		}
	}
	string? hours;
	public string? Hours { get => hours; set => SetField(ref hours, value); }
	string? error;
	public string? Error { get => error; private set => SetField(ref error, value); }
	string? status;
	public string? Status { get => status; private set => SetField(ref status, value); }

	void Refresh() {
		var employeeId = SelectedEmployee?.Id;
		var projectId = SelectedProject?.Id;
		Error = Status = null;
		if(Month is not DateTime month || Division == null) {
			Employees = [];
			SelectedEmployee = null;
			return;
		}

		using var uow = uowFactory.Create();
		var session = uow.Session;
		var ids = Division.Ids;
		var plans = session.Query<LaborPlan>().Where(x => x.Month == month && ids.Contains(x.Employee.Division.Id));
		var plannedIds = plans.Select(x => x.Employee.Id).ToList().ToHashSet();
		var projectLines = session.Query<LaborPlanLine>().Where(x => x.LaborPlan.Month == month
				&& ids.Contains(x.LaborPlan.Employee.Division.Id))
			.Select(x => new { EmployeeId = x.LaborPlan.Employee.Id, ProjectId = x.Project.Id, Project = x.Project.Name, x.Minutes })
			.ToList().ToLookup(x => x.EmployeeId);
		var norm = LaborPlanning.NormMinutes(session, month);
		allProjects = session.Query<Project>().OrderBy(x => x.Name)
			.Select(x => new LaborPlanningProject(x.Id, x.Name, x.IsArchived)).ToList();
		var people = session.Query<Employee>().Where(x => ids.Contains(x.Division.Id))
			.Fetch(x => x.Division).OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ToList();
		SelectedEmployee = null;
		Employees = people.Where(x => !x.IsArchived || plannedIds.Contains(x.Id))
			.Select(x => new LaborPlanningEmployee(x.Id, x.Title, x.Division.Name, plannedIds.Contains(x.Id), norm,
				projectLines[x.Id].OrderBy(p => p.Project).Select(p => new LaborPlanningLine(p.ProjectId, p.Project, p.Minutes)).ToArray()))
			.ToArray();
		SelectedEmployee = Employees.FirstOrDefault(x => x.Id == employeeId) ?? Employees.FirstOrDefault();
		SelectedProject = Projects.FirstOrDefault(x => x.Id == projectId);
		SelectedLine = Lines.FirstOrDefault(x => x.ProjectId == projectId);
	}

	void Fill() {
		if(Month is not DateTime month || Division == null)
			return;
		using var uow = uowFactory.Create();
		using var transaction = uow.Session.BeginTransaction(IsolationLevel.ReadCommitted);
		var created = LaborPlanning.Fill(uow.Session, month, Division.Ids);
		transaction.Commit();
		Refresh();
		Status = $"Создано планов: {created}.";
	}

	void SaveHours(bool delete) {
		if(Month is not DateTime month || SelectedEmployee == null || SelectedProject == null) {
			Error = "Выберите сотрудника и проект.";
			return;
		}
		var minutes = 0;
		if(!delete && !TimesheetRules.TryParseMinutes(Hours, out minutes, DateTime.DaysInMonth(month.Year, month.Month) * 24)) {
			Error = "Укажите количество часов за месяц, например 80 или 80:30.";
			return;
		}
		using var uow = uowFactory.Create();
		using var transaction = uow.Session.BeginTransaction(IsolationLevel.ReadCommitted);
		Error = LaborPlanning.SaveHours(uow.Session, month, SelectedEmployee.Id, SelectedProject.Id, minutes);
		if(Error != null)
			return;
		transaction.Commit();
		Refresh();
	}

	void SetAndRefresh<T>(ref T field, T value, [CallerMemberName] string propertyName = "") {
		if(SetField(ref field, value, propertyName))
			Refresh();
	}

	static ICommand Command(Action action) {
		var command = ReactiveCommand.Create(action);
		command.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
		return command;
	}
}
