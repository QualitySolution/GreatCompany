using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using GreatCompany.Data.Models.Personnel;
using QS.Utilities.Enums;

namespace GreatCompany.Data.Models;

[Appellative(Gender = GrammaticalGender.Masculine, Nominative = "факт расхода", NominativePlural = "факт - расход")]
public class ActualExpense : ExpenseOperationBase {
	public const string OtherPayrollPaymentTitle = "Другая выплата";

	PlannedExpense? plannedExpense;
	[Display(Name = "Ссылка на план")]
	public virtual PlannedExpense? PlannedExpense {
		get => plannedExpense;
		set {
			if(SetField(ref plannedExpense, value) && value != null && PayrollAccrual == null
				&& RecognitionStartMonth == null && RecognitionEndMonth == null) {
				RecognitionStartMonth = value.RecognitionStartMonth;
				RecognitionEndMonth = value.RecognitionEndMonth;
			}
		}
	}

	PayrollAccrual? payrollAccrual;
	[Display(Name = "Начисление зарплаты")]
	public virtual PayrollAccrual? PayrollAccrual {
		get => payrollAccrual;
		set {
			if(SetField(ref payrollAccrual, value) && value == null)
				PayrollPaymentKind = null;
		}
	}

	PayrollPaymentKind? payrollPaymentKind;
	[Display(Name = "Вид выплаты")]
	[PropertyChangedAlso(nameof(PayrollPaymentTitle))]
	public virtual PayrollPaymentKind? PayrollPaymentKind {
		get => payrollPaymentKind;
		set {
			if(SetField(ref payrollPaymentKind, value) && !IsOfficialPayrollPayment)
				WithheldIncomeTax = null;
		}
	}

	public virtual string PayrollPaymentTitle => PayrollPaymentKind?.GetEnumTitle() ?? OtherPayrollPaymentTitle;

	decimal? withheldIncomeTax;
	[Display(Name = "НДФЛ удержано")]
	public virtual decimal? WithheldIncomeTax { get => withheldIncomeTax; set => SetField(ref withheldIncomeTax, value); }

	public virtual bool IsOfficialPayrollPayment => PayrollPaymentKind is
		Personnel.PayrollPaymentKind.OfficialAdvance or Personnel.PayrollPaymentKind.OfficialSalary;
	public virtual bool IsInsuranceContribution => PayrollPaymentKind == Personnel.PayrollPaymentKind.InsuranceContributions;
	public virtual decimal? PayrollAmountOnHand => IsInsuranceContribution ? null
		: IsOfficialPayrollPayment ? Cost - WithheldIncomeTax : Cost;

	public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext) {
		foreach(var error in base.Validate(validationContext))
			yield return error;
		if(PayrollAccrual != null && (RecognitionStartMonth != null || RecognitionEndMonth != null))
			yield return new ValidationResult("Для выплаты зарплаты период учёта определяется начислением. Очистите период учёта.",
				[nameof(RecognitionStartMonth), nameof(RecognitionEndMonth)]);
		if(PayrollPaymentKind != null && PayrollAccrual == null)
			yield return new ValidationResult("Укажите начисление зарплаты для выплаты.", [nameof(PayrollAccrual)]);
		if(PayrollPaymentKind != null && Cost.GetValueOrDefault() <= 0)
			yield return new ValidationResult("Сумма выплаты должна быть больше нуля.", [nameof(Cost)]);
		if(WithheldIncomeTax is decimal tax) {
			if(!IsOfficialPayrollPayment)
				yield return new ValidationResult("Удержанный НДФЛ указывается для официальной выплаты.", [nameof(WithheldIncomeTax)]);
			else if(tax < 0 || tax > Cost.GetValueOrDefault())
				yield return new ValidationResult("Удержанный НДФЛ должен быть от нуля до общей суммы выплаты.", [nameof(WithheldIncomeTax)]);
		}
	}
}
