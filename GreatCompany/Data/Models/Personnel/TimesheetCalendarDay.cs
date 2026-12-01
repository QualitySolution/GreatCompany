using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;

namespace GreatCompany.Data.Models.Personnel;

[Appellative(Gender = GrammaticalGender.Neuter, Nominative = "исключение рабочего календаря", NominativePlural = "исключения рабочего календаря")]
public class TimesheetCalendarDay : IDomainObject {
	public virtual int Id { get; set; }
	DateTime date;
	public virtual DateTime Date { get => date; set => date = value; }
	CalendarDayType dayType;
	public virtual CalendarDayType DayType { get => dayType; set => dayType = value; }
	public virtual string Title => $"{Date:dd.MM.yyyy}";
}

/// <summary>
/// Тип даты, явно указанной в загруженном производственном календаре.
/// Для дат без записи действует пятидневка с выходными в субботу и воскресенье.
/// </summary>
public enum CalendarDayType {
	/// <summary>
	/// Выходной или иной нерабочий день. Например, понедельник, на который перенесли выходной с субботы.
	/// Такой день не расходует лимит дейофов и входит в календарные дни ежегодного оплачиваемого отпуска.
	/// </summary>
	[Display(Name = "Выходной")]
	DayOff,
	/// <summary>
	/// Федеральный нерабочий праздничный день по статье 112 ТК РФ, например 23 февраля.
	/// Такой день не расходует лимит дейофов и исключается из календарных дней ежегодного оплачиваемого отпуска.
	/// </summary>
	[Display(Name = "Нерабочий праздничный день")]
	Holiday,
	/// <summary>
	/// Рабочий день полной продолжительности, явно указанный в календаре. Например, рабочая суббота при переносе выходного.
	/// Дейоф в такой день расходует годовой лимит.
	/// </summary>
	[Display(Name = "Рабочий день")]
	Working,
	/// <summary>
	/// Сокращённый рабочий день. Например, предпраздничный будний день или сокращённая рабочая суббота при переносе.
	/// Дейоф в такой день расходует годовой лимит. Сокращение влияет на норму рабочего времени.
	/// </summary>
	[Display(Name = "Сокращённый рабочий день")]
	Shortened
}
