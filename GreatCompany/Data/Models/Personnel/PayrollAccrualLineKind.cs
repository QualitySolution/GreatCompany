using System.ComponentModel.DataAnnotations;

namespace GreatCompany.Data.Models.Personnel;

public enum PayrollAccrualLineKind {
	[Display(Name = "Оплата по часам")]
	Hourly,
	[Display(Name = "Премии и штрафы из Worklogs")]
	WorklogsBonusesAndPenalties,
	[Display(Name = "Доплаты из Worklogs")]
	WorklogsSupplements,
	[Display(Name = "Фиксированная ЗП")]
	FixedSalary,
	[Display(Name = "Ручное начисление")]
	Manual
}
