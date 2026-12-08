using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using GreatCompany.Data.Models;
using GreatCompany.ViewModels.Personnel;

namespace GreatCompany.Views.Personnel;

public partial class PayrollAccrualView : UserControl {
	public PayrollAccrualView() {
		InitializeComponent();
		Loaded += (_, _) => (DataContext as PayrollAccrualViewModel)?.LoadWorklogsOnOpen();
	}

	void OpenPayment(object? sender, TappedEventArgs e) {
		if(e.Source is Visual source
			&& source.FindAncestorOfType<DataGridRow>(includeSelf: true)?.DataContext is ActualExpense expense
			&& DataContext is PayrollAccrualViewModel viewModel) {
			viewModel.OpenPayment(expense.Id);
			e.Handled = true;
		}
	}
}
