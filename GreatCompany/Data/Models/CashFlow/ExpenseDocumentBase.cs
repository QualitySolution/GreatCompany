using System.ComponentModel.DataAnnotations;
using GreatCompany.Data.Taxes;
using QS.Validation;

namespace GreatCompany.Data.Models;

public abstract class ExpenseDocumentBase : ProjectDocumentBase, IVatDocument {
	decimal? cost = 0;
	[Display(Name = "Сумма")]
	[RequiredField]
	public virtual decimal? Cost { get => cost; set => SetField(ref cost, value); }

	decimal? vat = 0;
	[Display(Name = "Сумма НДС")]
	[RequiredField]
	public virtual decimal? Vat { get => vat; set => SetField(ref vat, value); }

	Account account = null!;
	[Display(Name = "Счёт")]
	[RequiredField]
	public virtual Account Account { get => account; set => SetField(ref account, value); }

	ExpenseArticle expenseArticle = null!;
	[Display(Name = "Статья расхода")]
	[RequiredField]
	public virtual ExpenseArticle ExpenseArticle { get => expenseArticle; set => SetField(ref expenseArticle, value); }

	public virtual DateTime? TaxDate => null;

	public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext) {
		foreach(var result in base.Validate(validationContext))
			yield return result;
		// без счёта режима не знаем, на это ругается RequiredField
		if(Account == null)
			yield break;

		var error = !TaxCalculator.HasVat(Account.TaxRegime) && Vat.GetValueOrDefault() != 0
			? "при этом налоговом режиме НДС должен быть равен 0"
			: null;
		if(error != null)
			yield return new ValidationResult(error, new[] { nameof(Vat) });
	}

	public virtual void FillFrom(ExpenseDocumentBase source) {
		Purpose = source.Purpose;
		Account = source.Account;
		Cost = source.Cost;
		Vat = source.Vat;
		ExpenseArticle = source.ExpenseArticle;
		Project = source.Project;
		Division = source.Division;
	}
}
