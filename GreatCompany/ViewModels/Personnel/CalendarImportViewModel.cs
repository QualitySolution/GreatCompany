using System.Windows.Input;
using GreatCompany.Integrations.Personnel;
using QS.Navigation;
using QS.ViewModels.Dialog;
using ReactiveUI;

namespace GreatCompany.ViewModels.Personnel;

public class CalendarImportViewModel : WindowDialogViewModelBase {
	readonly ProductionCalendar calendar;

	public CalendarImportViewModel(INavigationManager navigation, ProductionCalendar calendar, int year) : base(navigation) {
		this.calendar = calendar;
		Title = "Обновить праздники";
		Resizable = false;
		this.year = year;
		LoadCommand = ReactiveCommand.CreateFromTask(Load);
		CancelCommand = ReactiveCommand.Create(() => Close(true, CloseSource.Cancel));
	}

	int year;
	public int Year { get => year; set => SetField(ref year, value); }
	string? error;
	public string? Error { get => error; private set => SetField(ref error, value); }
	public ICommand LoadCommand { get; }
	public ICommand CancelCommand { get; }

	async Task Load() {
		Error = null;
		using(BeginBusyOperation("Загрузка календаря…"))
			Error = await calendar.Import(Year);
		if(Error == null)
			Close(false, CloseSource.Save);
	}
}
