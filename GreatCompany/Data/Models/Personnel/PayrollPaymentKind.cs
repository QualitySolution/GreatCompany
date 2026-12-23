using System.ComponentModel.DataAnnotations;

namespace GreatCompany.Data.Models.Personnel;

public enum PayrollPaymentKind {
	[Display(Name = "Официальный аванс")] OfficialAdvance,
	[Display(Name = "Неофициальный аванс")] UnofficialAdvance,
	[Display(Name = "Официальная зарплата")] OfficialSalary,
	[Display(Name = "Неофициальная зарплата")] UnofficialSalary,
	[Display(Name = "Зачёт")] Offset,
	[Display(Name = "Страховые взносы")] InsuranceContributions
}
