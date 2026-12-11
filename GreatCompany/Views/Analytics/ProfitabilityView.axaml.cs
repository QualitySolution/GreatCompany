using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;
using GreatCompany.ViewModels.Analytics;

namespace GreatCompany.Views.Analytics;

public partial class ProfitabilityView : UserControl {
	public ProfitabilityView() => InitializeComponent();

	void OpenIncome(object? sender, TappedEventArgs e) {
		if(e.Source is not Visual source
			|| source.FindAncestorOfType<DataGridCell>(includeSelf: true) is not { DataContext: ProfitabilityIncomeRow row } cell
			|| DataContext is not ProfitabilityViewModel viewModel)
			return;

		if(cell.Classes.Contains("income-plan") && row.PlanId is int planId) {
			viewModel.OpenPlannedIncome(planId);
		} else if(cell.Classes.Contains("income-actual") && row.Payments.Count > 0) {
			if(row.Payments.Count == 1)
				viewModel.OpenActualIncome(row.Payments[0].Id);
			else
				ShowMenu(cell, PaymentItems(viewModel, row));
		} else {
			return;
		}

		e.Handled = true;
	}

	void OpenIncomeContextMenu(object? sender, ContextRequestedEventArgs e) {
		if(sender is not DataGrid grid || DataContext is not ProfitabilityViewModel viewModel)
			return;

		var rowControl = (e.Source as Visual)?.FindAncestorOfType<DataGridRow>(includeSelf: true);
		var row = rowControl?.DataContext as ProfitabilityIncomeRow;
		var pointerRequested = e.TryGetPosition(grid, out _);
		if(row == null && !pointerRequested)
			row = grid.SelectedItem as ProfitabilityIncomeRow;
		if(row == null)
			return;

		var items = new List<FAMenuFlyoutItemBase>();
		if(row.PlanId is int planId)
			items.Add(IncomeItem("Открыть план", () => viewModel.OpenPlannedIncome(planId)));
		if(row.Payments.Count == 1)
			items.Add(IncomeItem("Открыть факт", () => viewModel.OpenActualIncome(row.Payments[0].Id)));
		else if(row.Payments.Count > 1)
			items.Add(new FAMenuFlyoutSubItem { Text = "Открыть факт", ItemsSource = PaymentItems(viewModel, row) });

		ShowMenu(rowControl ?? (Control)grid, items, pointerRequested);
		e.Handled = true;
	}

	static FAMenuFlyoutItem[] PaymentItems(ProfitabilityViewModel viewModel, ProfitabilityIncomeRow row) =>
		row.Payments.Select(payment => IncomeItem(payment.Title, () => viewModel.OpenActualIncome(payment.Id))).ToArray();

	static FAMenuFlyoutItem IncomeItem(string title, Action open) {
		var item = new FAMenuFlyoutItem { Text = title };
		item.Click += (_, _) => open();
		return item;
	}

	static void ShowMenu(Control anchor, IReadOnlyList<FAMenuFlyoutItemBase> items, bool showAtPointer = true) {
		var menu = new FAMenuFlyout { ItemsSource = items };
		menu.ShowAt(anchor, showAtPointer);
	}
}
