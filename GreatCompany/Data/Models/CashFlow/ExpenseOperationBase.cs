using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using QS.Validation;

namespace GreatCompany.Data.Models;

public abstract class ExpenseOperationBase : ExpenseDocumentBase {
	DateTime? date = DateTime.Today;
	[Display(Name = "Дата")]
	[RequiredField]
	[PropertyChangedAlso(nameof(Title))]
	public virtual DateTime? Date { get => date; set => SetField(ref date, value); }

	DateTime? recognitionStartMonth;
	[Display(Name = "Месяц начала учёта")]
	public virtual DateTime? RecognitionStartMonth {
		get => recognitionStartMonth;
		set => SetField(ref recognitionStartMonth, MonthStart(value));
	}

	DateTime? recognitionEndMonth;
	[Display(Name = "Месяц окончания учёта")]
	public virtual DateTime? RecognitionEndMonth {
		get => recognitionEndMonth;
		set => SetField(ref recognitionEndMonth, MonthStart(value));
	}

	static DateTime? MonthStart(DateTime? date) => date is DateTime value
		? new DateTime(value.Year, value.Month, 1) : null;

	public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext) {
		foreach(var error in base.Validate(validationContext))
			yield return error;
		if(RecognitionStartMonth.HasValue != RecognitionEndMonth.HasValue)
			yield return new ValidationResult("Укажите оба месяца периода учёта или очистите период.",
				[nameof(RecognitionStartMonth), nameof(RecognitionEndMonth)]);
		else if(RecognitionStartMonth > RecognitionEndMonth)
			yield return new ValidationResult("Месяц окончания учёта должен быть не раньше месяца начала.",
				[nameof(RecognitionEndMonth)]);
	}

	public override DateTime? TaxDate => Date;

	public override string Title => $"{Purpose} от {Date:dd.MM.yyyy}";
}
