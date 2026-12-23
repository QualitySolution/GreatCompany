using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using GreatCompany.ViewModels.Personnel;
using QS.Utilities.Enums;

namespace GreatCompany.Views.Personnel;

public partial class TimesheetView : UserControl {
	static readonly IBrush Nonworking = new SolidColorBrush(Color.FromArgb(28, 114, 125, 145));
	static readonly IBrush Absence = new SolidColorBrush(Color.FromArgb(49, 63, 149, 216));
	static readonly IBrush Conflict = new SolidColorBrush(Color.FromArgb(75, 219, 142, 28));
	static readonly IBrush Unmapped = new SolidColorBrush(Color.FromArgb(75, 216, 68, 68));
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
		grid.Columns.Add(new DataGridTemplateColumn {
			Header = "Сотрудник",
			Width = new DataGridLength(160),
			CellTemplate = new FuncDataTemplate<TimesheetRow>((row, _) => row == null ? null : CreateEmployeeCell(row))
		});
		for(var i = 0; i < dates.Count; i++) {
			var index = i;
			var day = dates[index];
			var header = new TextBlock { Text = day.Date.Day.ToString(ApplicationConstants.DisplayCulture), TextAlignment = TextAlignment.Center };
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

	Control CreateEmployeeCell(TimesheetRow row) {
		var button = new Button {
			Content = "₽",
			Command = viewModel?.OpenPayrollAccrualCommand,
			CommandParameter = row.EmployeeId,
			Padding = new Thickness(7, 2),
			VerticalAlignment = VerticalAlignment.Center
		};
		if(row.HasPayrollAccrual)
			button.Classes.Add("primary");
		var action = row.HasPayrollAccrual ? "Открыть начисление зарплаты" : "Создать начисление зарплаты";
		AutomationProperties.SetName(button, $"{action} — {row.Name}");
		ToolTip.SetTip(button, action);
		var name = new TextBlock {
			Text = row.Name,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(button, 1);
		return new Grid {
			Margin = new Thickness(8, 0, 4, 0),
			ColumnDefinitions = new ColumnDefinitions("*,Auto"),
			ColumnSpacing = 4,
			Children = { name, button }
		};
	}

	static Control CreateCell(TimesheetCell cell, bool showPayrollHours) {
		var border = new Border {
			Background = cell.ProjectHours.Any(p => p.ProjectName == null && p.Minutes > 0) ? Unmapped : cell.Event != null
				? cell.Minutes > 0 ? Conflict : Absence
				: cell.IsWorkingDay ? Brushes.Transparent : Nonworking,
			Child = new TextBlock {
				Text = cell.GetText(showPayrollHours),
				FontSize = 12,
				HorizontalAlignment = HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center,
				TextAlignment = TextAlignment.Center
			}
		};
		var details = new List<string>();
		if(cell.Event != null)
			details.Add(cell.Event.Kind.GetEnumTitle());
		if(cell.ManualMinutes is int manual)
			details.Add($"Ручной итог — {TimesheetRules.FormatMinutes(manual)}");
		foreach(var (project, minutes) in cell.ProjectHours)
			details.Add($"{project ?? "Без проекта"} — {TimesheetRules.FormatMinutes(minutes)}");
		if(cell.Event != null && cell.Minutes > 0)
			details.Add("На этот день записаны часы. Проверьте день.");
		if(details.Count == 0 && !cell.IsWorkingDay)
			details.Add(CalendarDayType.DayOff.GetEnumTitle());
		if(details.Count > 0)
			ToolTip.SetTip(border, new TextBlock { Text = string.Join('\n', details), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 });
		return border;
	}
}
