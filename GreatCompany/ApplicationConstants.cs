using System.Globalization;

namespace GreatCompany;

internal static class ApplicationConstants {
	public const byte ProductCode = 25;
	public const string ProductTitle = "QS: Великая компания";
	public const string RubleSymbol = "₽";
	public static readonly CultureInfo DisplayCulture = CultureInfo.GetCultureInfo("ru-RU");
}
