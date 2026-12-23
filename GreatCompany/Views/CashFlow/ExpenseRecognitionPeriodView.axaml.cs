using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using GreatCompany.Data.Models;

namespace GreatCompany.Views.CashFlow;

public partial class ExpenseRecognitionPeriodView : UserControl {
	public ExpenseRecognitionPeriodView() {
		InitializeComponent();
	}

	void ClearPeriod(object? sender, RoutedEventArgs e) {
		if(DataContext is ExpenseOperationBase expense) {
			expense.RecognitionStartMonth = null;
			expense.RecognitionEndMonth = null;
		}
	}
}

public sealed class MonthDateConverter : IValueConverter {
	public static MonthDateConverter Instance { get; } = new();

	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is DateTime date ? new DateTimeOffset(date, TimeSpan.Zero) : null;

	public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value is DateTimeOffset date ? date.DateTime : null;
}
