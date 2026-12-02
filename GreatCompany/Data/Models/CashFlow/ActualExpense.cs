using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using GreatCompany.Data.Models.Personnel;

namespace GreatCompany.Data.Models;

[Appellative(Gender = GrammaticalGender.Masculine, Nominative = "факт расхода", NominativePlural = "факт - расход")]
public class ActualExpense : ExpenseOperationBase {
	PlannedExpense? plannedExpense;
	[Display(Name = "Ссылка на план")]
	public virtual PlannedExpense? PlannedExpense { get => plannedExpense; set => SetField(ref plannedExpense, value); }

	PayrollAccrual? payrollAccrual;
	[Display(Name = "Начисление зарплаты")]
	public virtual PayrollAccrual? PayrollAccrual { get => payrollAccrual; set => SetField(ref payrollAccrual, value); }
}
