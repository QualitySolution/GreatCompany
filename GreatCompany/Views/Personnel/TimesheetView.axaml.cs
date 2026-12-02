using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using GreatCompany.ViewModels.Personnel;
using QS.Project.Converters;
using QS.Utilities.Enums;

namespace GreatCompany.Views.Personnel;

public partial class TimesheetView : UserControl {
	static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
	static readonly IBrush Nonworking = new SolidColorBrush(Color.FromArgb(28, 114, 125, 145));
	static readonly IBrush Absence = new SolidColorBrush(Color.FromArgb(49, 63, 149, 216));
	static readonly IBrush Conflict = new SolidColorBrush(Color.FromArgb(75, 219, 142, 28));
	TimesheetViewModel? viewModel;
	IReadOnlyList<TimesheetDate> dates = [];
	bool showPayrollHours;
	bool rebuilding;

	public TimesheetView() {
		InitializeComponent();
		grid.CurrentCellChanged += (_, _) => {
			if(!rebuilding && grid.SelectedItem is TimesheetRow row && grid.CurrentColumn is { } column)
				viewModel?.SelectCell(row, column.DisplayIndex - 1);
		};
		grid.LoadingRow += (_, args) => args.Row.Opacity = args.Row.DataContext is TimesheetRow { IsArchived: true } ? 0.6 : 1;
	}

	protected override void OnDataContextChanged(EventArgs e) {
		base.OnDataContextChanged(e);
		if(viewModel != null)
			viewModel.PropertyChanged -= OnViewModelChanged;
		viewModel = DataContext as TimesheetViewModel;
		if(viewModel != null)
			viewModel.PropertyChanged += OnViewModelChanged;
		RefreshGrid();
	}

	void OnViewModelChanged(object? sender, PropertyChangedEventArgs e) {
		if(e.PropertyName is nameof(TimesheetViewModel.Table) or nameof(TimesheetViewModel.ShowPayrollHours))
			RefreshGrid();
	}

	void RefreshGrid() {
		var table = viewModel?.Table ?? Timesheet.Empty;
		var payroll = viewModel?.ShowPayrollHours == true;
		rebuilding = true;
		try {
			if(grid.Columns.Count == 0 || showPayrollHours != payroll || !dates.SequenceEqual(table.Dates)) {
				showPayrollHours = payroll;
				BuildColumns(table.Dates);
			}
			grid.ItemsSource = table.Rows;
			var selectedRow = table.Rows.FirstOrDefault(row => row.EmployeeId == viewModel?.SelectedEmployeeId);
			if(selectedRow != null && viewModel?.SelectedDate is DateTime date
				&& table.Dates.Any(day => day.Date == date)) {
				grid.SelectedItem = selectedRow;
				grid.CurrentColumn = grid.Columns[date.Day];
			}
		} finally {
			rebuilding = false;
		}
	}

	void BuildColumns(IReadOnlyList<TimesheetDate> columns) {
		// При добавлении столбца DataGrid сразу создаёт ячейки для текущих строк.
		grid.ItemsSource = null;
		dates = columns;
		grid.Columns.Clear();
		grid.Columns.Add(new DataGridTextColumn {
			Header = "Сотрудник",
			Binding = new Binding(nameof(TimesheetRow.Name)),
			Width = new DataGridLength(142)
		});
		for(var i = 0; i < dates.Count; i++) {
			var index = i;
			var day = dates[index];
			var header = new TextBlock { Text = day.Date.Day.ToString(Russian), TextAlignment = TextAlignment.Center };
			ToolTip.SetTip(header, day.DayType?.GetEnumTitle()
				?? (day.IsWorkingDay ? null : CalendarDayType.DayOff.GetEnumTitle()));
			grid.Columns.Add(new DataGridTemplateColumn {
				Header = header,
				Width = new DataGridLength(1, DataGridLengthUnitType.Star),
				MinWidth = 30,
				CellTemplate = new FuncDataTemplate<TimesheetRow>((row, _) => row == null ? null : CreateCell(row.Cells[index], showPayrollHours))
			});
		}
		grid.Columns.Add(new DataGridTextColumn {
			Header = "Итого",
			Binding = new Binding(showPayrollHours ? nameof(TimesheetRow.PayrollTotal) : nameof(TimesheetRow.Total)),
			Width = new DataGridLength(1.6, DataGridLengthUnitType.Star),
			MinWidth = 60
		});
	}

	static Control CreateCell(TimesheetCell cell, bool showPayrollHours) {
		var border = new Border {
			Background = cell.Event != null
				? cell.Minutes > 0 ? Conflict : Absence
				: cell.IsWorkingDay ? null : Nonworking,
			Child = new TextBlock {
				Text = cell.GetText(showPayrollHours),
				FontSize = 12,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				TextAlignment = TextAlignment.Center
			}
		};
		string? source = cell.ManualMinutes.HasValue ? "Ручные часы" : cell.RecordedMinutes.HasValue ? "Часы из Worklogs" : null;
		if(cell.Event != null) {
			var name = EnumTitleConverter.Instance.Convert(cell.Event.Kind, typeof(string), null, Russian);
			ToolTip.SetTip(border, cell.Minutes > 0 ? $"{name}. {source}. Проверьте день." : name);
		} else if(source != null) {
			ToolTip.SetTip(border, source);
		} else if(!cell.IsWorkingDay) {
			ToolTip.SetTip(border, CalendarDayType.DayOff.GetEnumTitle());
		}
		return border;
	}
}
