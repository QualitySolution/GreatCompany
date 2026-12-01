using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Xml;
using System.Xml.Linq;
using GreatCompany.Data.Models.Personnel;
using QS.DomainModel.UoW;

namespace GreatCompany.Integrations.Personnel;

public sealed class ProductionCalendar(IUnitOfWorkFactory uowFactory) {
	static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };

	public async Task<string?> Import(int year) {
		IReadOnlyDictionary<DateTime, CalendarDayType> imported;
		try {
			var xml = await Client.GetStringAsync($"https://xmlcalendar.ru/data/ru/{year}/calendar.xml");
			imported = Parse(xml, year);
		} catch(HttpRequestException e) when(e.StatusCode == HttpStatusCode.NotFound) {
			return $"Календарь за {year} год ещё недоступен на XMLCalendar.";
		} catch(Exception e) when(e is HttpRequestException or TaskCanceledException) {
			return "Не удалось скачать календарь с XMLCalendar. Попробуйте ещё раз.";
		} catch(Exception e) when(e is FormatException or XmlException) {
			return "XMLCalendar вернул некорректный календарь.";
		}

		using var uow = uowFactory.Create();
		var session = uow.Session;
		using var transaction = session.BeginTransaction();
		var start = new DateTime(year, 1, 1);
		var end = start.AddYears(1);
		var days = session.Query<TimesheetCalendarDay>().Where(d => d.Date >= start && d.Date < end).ToDictionary(d => d.Date);

		foreach(var (date, type) in imported) {
			if(days.TryGetValue(date, out var day))
				day.DayType = type;
			else
				session.Save(new TimesheetCalendarDay { Date = date, DayType = type });
		}
		foreach(var day in days.Values.Where(day => !imported.ContainsKey(day.Date)))
			session.Delete(day);
		transaction.Commit();
		return null;
	}

	public static IReadOnlyDictionary<DateTime, CalendarDayType> Parse(string xml, int year) {
		var calendar = XDocument.Parse(xml).Root;
		var days = calendar?.Element("days");
		const string invalidCalendar = "Источник вернул некорректный производственный календарь.";
		if(calendar?.Name != "calendar" || (string?)calendar.Attribute("country") != "ru"
			|| (string?)calendar.Attribute("year") != year.ToString(CultureInfo.InvariantCulture)
			|| days == null)
			throw new FormatException(invalidCalendar);

		var result = new Dictionary<DateTime, CalendarDayType>();
		foreach(var day in days.Elements("day")) {
			var dateText = $"{year}.{(string?)day.Attribute("d")}";
			if(!DateTime.TryParseExact(dateText, "yyyy.MM.dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
				throw new FormatException(invalidCalendar);
			var type = (string?)day.Attribute("t") switch {
				"1" => day.Attribute("h") != null && IsFederalHoliday(date) ? CalendarDayType.Holiday : CalendarDayType.DayOff,
				"2" => CalendarDayType.Shortened,
				"3" => CalendarDayType.Working,
				_ => throw new FormatException(invalidCalendar)
			};
			if(!result.TryAdd(date, type))
				throw new FormatException(invalidCalendar);
		}
		if(!result.ContainsValue(CalendarDayType.Holiday))
			throw new FormatException(invalidCalendar);
		return result;
	}

	// XMLCalendar отмечает атрибутом h и разовые нерабочие дни. Праздники определяет статья 112 ТК РФ.
	static bool IsFederalHoliday(DateTime date) => (date.Month, date.Day) is
		(1, >= 1 and <= 8) or (2, 23) or (3, 8) or (5, 1 or 9) or (6, 12) or (11, 4);
}
