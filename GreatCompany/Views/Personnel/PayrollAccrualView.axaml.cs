using Avalonia.Controls;
using GreatCompany.ViewModels.Personnel;

namespace GreatCompany.Views.Personnel;

public partial class PayrollAccrualView : UserControl {
	public PayrollAccrualView() {
		InitializeComponent();
		Loaded += (_, _) => (DataContext as PayrollAccrualViewModel)?.LoadWorklogsOnOpen();
	}
}
