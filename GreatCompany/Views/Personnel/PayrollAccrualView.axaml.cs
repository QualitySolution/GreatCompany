using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using GreatCompany.Data.Models;
using GreatCompany.Reports.Personnel;
using GreatCompany.ViewModels.Personnel;

namespace GreatCompany.Views.Personnel;

public partial class PayrollAccrualView : UserControl {
	public PayrollAccrualView() {
		InitializeComponent();
		Loaded += (_, _) => (DataContext as PayrollAccrualViewModel)?.LoadWorklogsOnOpen();
	}

	async void ExportPdf(object? sender, RoutedEventArgs e) {
		if(DataContext is not PayrollAccrualViewModel viewModel || TopLevel.GetTopLevel(this) is not TopLevel window)
			return;

		var accrual = viewModel.Entity;
		var fileName = $"Расчётный листок — {accrual.Employee.Title} — {accrual.Month:yyyy-MM}.pdf";
		var suggestedName = string.Join("_", fileName.Split(Path.GetInvalidFileNameChars()));
		using var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
			Title = "Сохранить расчётный листок",
			SuggestedFileName = suggestedName,
			DefaultExtension = "pdf",
			FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
			ShowOverwritePrompt = true
		});
		if(file == null)
			return;

		var pdf = PayslipPdf.Generate(accrual, viewModel.Lines, viewModel.Payments);
		await using var stream = await file.OpenWriteAsync();
		if(stream.CanSeek)
			stream.SetLength(0);
		await stream.WriteAsync(pdf);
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
