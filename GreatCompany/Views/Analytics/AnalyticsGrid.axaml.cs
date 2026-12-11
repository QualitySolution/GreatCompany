using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using GreatCompany.Data.Analytics;
using GreatCompany.ViewModels.Analytics;
using QS.Utilities.Numeric;

namespace GreatCompany.Views.Analytics;

/// <summary>
/// таблица аналитики по месяцам. Колонки зависят от данных, поэтому строятся заново при смене таблицы или вида сумм
/// </summary>
public partial class AnalyticsGrid : UserControl {
	public static readonly StyledProperty<CashFlowTable?> TableProperty =
		AvaloniaProperty.Register<AnalyticsGrid, CashFlowTable?>(nameof(Table));

	public static readonly StyledProperty<AmountFormat> AmountFormatProperty =
		AvaloniaProperty.Register<AnalyticsGrid, AmountFormat>(nameof(AmountFormat), AmountFormat.Rubles);

	public CashFlowTable? Table { get => GetValue(TableProperty); set => SetValue(TableProperty, value); }
	public AmountFormat AmountFormat { get => GetValue(AmountFormatProperty); set => SetValue(AmountFormatProperty, value); }

	public AnalyticsGrid() {
		InitializeComponent();
		grid.LoadingRow += (_, e) =>
			e.Row.FontWeight = e.Row.DataContext is CashFlowRow { IsTotal: true } ? FontWeight.Bold : FontWeight.Normal;
	}

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
		base.OnPropertyChanged(change);
		if(change.Property == TableProperty || change.Property == AmountFormatProperty)
			Rebuild();
	}

	void Rebuild() {
		var table = Table ?? CashFlowTable.Empty;
		var format = AmountFormat;
		var converter = new FuncValueConverter<decimal, string>(value => format switch {
			AmountFormat.Rubles => MoneyFormatter.FormatWholeUnits(value, hideZero: true),
			AmountFormat.Thousands => MoneyFormatter.FormatThousands(value, hideZero: true),
			_ => MoneyFormatter.FormatWithDecimals(value, hideZero: true),
		});

		grid.ItemsSource = null;
		grid.Columns.Clear();
		grid.Columns.Add(new DataGridTextColumn {
			Header = "Месяц", Binding = new Binding(nameof(CashFlowRow.Title)), Width = new DataGridLength(130),
		});
		for(var i = 0; i < table.Columns.Count; i++)
			grid.Columns.Add(new DataGridTextColumn {
				Header = table.Columns[i],
				Binding = new Binding($"{nameof(CashFlowRow.Values)}[{i}]") { Converter = converter, Mode = BindingMode.OneWay },
				Width = new DataGridLength(120),
				CellStyleClasses = { "number" },
			});
		grid.ItemsSource = table.Rows;
	}
}
