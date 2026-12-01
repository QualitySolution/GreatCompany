using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;

namespace GreatCompany.Data.Models.Personnel;

[Appellative(Gender = GrammaticalGender.Neuter, Nominative = "событие табеля", NominativePlural = "события табеля")]
public class TimesheetEvent : IDomainObject {
	public virtual int Id { get; set; }
	Employee employee = null!;
	public virtual Employee Employee { get => employee; set => employee = value; }
	DateTime startDate;
	public virtual DateTime StartDate { get => startDate; set => startDate = value; }
	DateTime endDate;
	public virtual DateTime EndDate { get => endDate; set => endDate = value; }
	TimesheetEventKind kind;
	public virtual TimesheetEventKind Kind { get => kind; set => kind = value; }
	public virtual string Title => $"{Employee.Title}, {StartDate:dd.MM.yyyy} – {EndDate:dd.MM.yyyy}";
}

public enum TimesheetEventKind {
	[Display(Name = "Ежегодный оплачиваемый отпуск", ShortName = "ОТ")] AnnualLeave,
	[Display(Name = "Отпуск за свой счёт", ShortName = "ДО")] UnpaidLeave,
	[Display(Name = "Учебный отпуск", ShortName = "У")] StudyLeave,
	[Display(Name = "Прогул", ShortName = "ПР")] Absence,
	[Display(Name = "Больничный", ShortName = "Б")] SickLeave,
	[Display(Name = "Дейоф", ShortName = "ДФ")] DayOff
}
