using System.ComponentModel.DataAnnotations;

namespace GreatCompany.Data.Models.Personnel;

public enum PayrollAccrualLineKind {
	[Display(Name = "Оплата по часам")]
	Hourly,
	[Display(Name = "Начисление из Worklogs")]
	Worklogs,
	[Display(Name = "Фиксированная ЗП")]
	FixedSalary,
	[Display(Name = "Ручное начисление")]
	Manual
}
