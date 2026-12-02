using System;
using System.Collections.Generic;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Personnel;
using GreatCompany.Integrations.Personnel;
using NUnit.Framework;

namespace GreatCompany.Test;

[TestFixture]
public class TimesheetRulesTest {
	[TestCase(419, 7, 419, Description = "Ниже дневного порога табель учитывает фактические минуты.")]
	[TestCase(420, 7, 480, Description = "Семь часов при пороге семь засчитываются как восемь.")]
	[TestCase(450, 7, 480, Description = "Семь с половиной часов засчитываются как восемь.")]
	[TestCase(510, 7, 510, Description = "Часы сверх восьми учитываются полностью.")]
	[TestCase(450, null, 450, Description = "Без дневного порога учитываются фактические часы.")]
	[TestCase(null, 7, null, Description = "Пустой день остаётся пустым при расчёте часов табеля.")]
	public void CountsPayrollMinutes(int? actual, int? threshold, int? expected) {
		Assert.That(TimesheetRules.PayrollMinutes(actual, threshold), Is.EqualTo(expected));
	}

	[Test(Description = "Месячный итог для зарплаты складывает дневные часы с учётом ручной правки и порога.")]
	public void TotalsPayrollHoursByDay() {
		var first = new TimesheetCell(420, 300, null, true, 7);
		var second = new TimesheetCell(null, 360, null, true, 7);
		var row = new TimesheetRow(1, "Сотрудник", false, 0, [first, second]);

		Assert.That(first.GetText(false), Is.EqualTo("7:00"));
		Assert.That(first.GetText(true), Is.EqualTo("8:00"));
		Assert.That(row.Total, Is.EqualTo("13:00"));
		Assert.That(row.PayrollTotal, Is.EqualTo("14:00"));
	}

	[Test(Description = "Дейоф даёт восемь часов табеля за рабочий день и не меняет фактические часы.")]
	public void IncludesDayOffInPayrollTotal() {
		var dayOff = new TimesheetEvent { Kind = TimesheetEventKind.DayOff };
		var workingDay = new TimesheetCell(null, 120, dayOff, true);
		var weekend = new TimesheetCell(null, null, dayOff, false);
		var row = new TimesheetRow(1, "Сотрудник", false, 1, [workingDay, weekend]);

		Assert.That(workingDay.GetText(true), Is.EqualTo("ДФ\n8:00"));
		Assert.That(row.Total, Is.EqualTo("2:00"));
		Assert.That(row.PayrollTotal, Is.EqualTo("8:00"));
	}

	[TestCase(390, 390, Description = "Ручная правка заменяет итог табеля и сохраняет исходную сумму из Worklogs.")]
	[TestCase(0, 0, Description = "Явный ручной ноль имеет приоритет над часами из Worklogs.")]
	[TestCase(null, 450, Description = "Без ручной правки табель показывает сумму Worklogs по всем проектам и без проекта.")]
	public void SelectsTimesheetHours(int? manualMinutes, int expectedMinutes) {
		var project = new Project { Id = 1, Name = "Поддержка" };
		var hours = new List<TimesheetEntry> {
			new() { Source = TimesheetTimeSource.Worklogs, Project = project, Minutes = 240 },
			new() { Source = TimesheetTimeSource.Worklogs, Project = project, Minutes = 60 },
			new() { Source = TimesheetTimeSource.Worklogs, Minutes = 150 }
		};
		if(manualMinutes.HasValue)
			hours.Add(new TimesheetEntry { Source = TimesheetTimeSource.Manual, Minutes = manualMinutes.Value });

		var cell = TimesheetCell.FromHours(hours, null, true);

		Assert.That(cell.RecordedMinutes, Is.EqualTo(450));
		Assert.That(cell.Minutes, Is.EqualTo(expectedMinutes));
		Assert.That(cell.ProjectHours, Is.EqualTo(new (string, int)[] { ("Поддержка", 300), (null, 150) }));
	}

	[Test(Description = "Импорт различает праздник, перенесённый выходной, рабочую субботу и сокращённый день.")]
	public void ImportsCalendarDayTypes() {
		const string xml = """
			<calendar year="2027" country="ru">
				<days>
					<day d="02.20" t="2" />
					<day d="02.22" t="1" f="02.20" />
					<day d="02.23" t="1" h="3" />
					<day d="02.27" t="3" />
				</days>
			</calendar>
			""";
		var days = ProductionCalendar.Parse(xml, 2027);

		Assert.That(days[new DateTime(2027, 2, 20)], Is.EqualTo(CalendarDayType.Shortened));
		Assert.That(days[new DateTime(2027, 2, 22)], Is.EqualTo(CalendarDayType.DayOff));
		Assert.That(days[new DateTime(2027, 2, 23)], Is.EqualTo(CalendarDayType.Holiday));
		Assert.That(days[new DateTime(2027, 2, 27)], Is.EqualTo(CalendarDayType.Working));
	}

	[Test(Description = "Разовый нерабочий день с атрибутом h не считается федеральным праздником.")]
	public void ImportsExtraDayAsNonworking() {
		const string xml = """
			<calendar year="2020" country="ru">
				<days>
					<day d="01.01" t="1" h="1" />
					<day d="06.24" t="1" h="12" />
				</days>
			</calendar>
			""";
		Assert.That(ProductionCalendar.Parse(xml, 2020)[new DateTime(2020, 6, 24)], Is.EqualTo(CalendarDayType.DayOff));
	}

	[TestCase("0:00", true, 0, Description = "Явно введённый ноль считается ручным значением.")]
	[TestCase("7:05", true, 425, Description = "Часы и минуты преобразуются в целое количество минут.")]
	[TestCase("", false, 0, Description = "Пустой ввод отличается от нуля часов.")]
	[TestCase("8:60", false, 0, Description = "Минуты за пределами часа отклоняются.")]
	[TestCase("24:01", false, 0, Description = "Время за пределами суток отклоняется.")]
	[TestCase("8", true, 480, Description = "Целое число при ручном вводе означает часы.")]
	[TestCase("8.5", true, 510, Description = "Дробная часть часа с точкой переводится в минуты.")]
	[TestCase("0,5", true, 30, Description = "Дробные часы можно ввести с запятой.")]
	[TestCase("0.025", true, 2, Description = "Полторы минуты округляются до двух.")]
	[TestCase("24.01", false, 0, Description = "Дробные часы за пределами суток отклоняются.")]
	public void ParsesManualHours(string input, bool valid, int expectedMinutes) {
		Assert.That(TimesheetRules.TryParseMinutes(input, out var minutes), Is.EqualTo(valid));
		Assert.That(minutes, Is.EqualTo(expectedMinutes));
	}

	[Test(Description = "Период дейофа на границе года расходует лимит каждого года с учётом исключений календаря.")]
	public void CountsDaysOffPerYearUsingCalendar() {
		var period = new TimesheetEvent {
			Kind = TimesheetEventKind.DayOff,
			StartDate = new DateTime(2026, 12, 30),
			EndDate = new DateTime(2027, 1, 3)
		};
		var exceptions = new Dictionary<DateTime, CalendarDayType> {
			[new DateTime(2026, 12, 31)] = CalendarDayType.DayOff,
			[new DateTime(2027, 1, 2)] = CalendarDayType.Shortened
		};

		Assert.That(TimesheetRules.UsedDaysOff([period], 2026, exceptions), Is.EqualTo(1));
		Assert.That(TimesheetRules.UsedDaysOff([period], 2027, exceptions), Is.EqualTo(2));
	}
}
