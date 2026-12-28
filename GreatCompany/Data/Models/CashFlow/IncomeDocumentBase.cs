using System.ComponentModel.DataAnnotations;
using GreatCompany.Data.Taxes;
using QS.Validation;

namespace GreatCompany.Data.Models;

public abstract class IncomeDocumentBase : ProjectDocumentBase, IVatDocument {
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

	IncomeArticle incomeArticle = null!;
	[Display(Name = "Статья дохода")]
	[RequiredField]
	public virtual IncomeArticle IncomeArticle { get => incomeArticle; set => SetField(ref incomeArticle, value); }

	public virtual DateTime? TaxDate => null;

	public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext) {
		foreach(var result in base.Validate(validationContext))
			yield return result;
		// без счёта режима не знаем, на это ругается RequiredField
		if(Account == null)
			yield break;

		var error = TaxCalculator.CheckVat(Account.TaxRegime, Cost, Vat, TaxDate);
		if(error != null)
			yield return new ValidationResult(error, new[] { nameof(Vat) });
	}

	public virtual void FillFrom(IncomeDocumentBase source) {
		Purpose = source.Purpose;
		Account = source.Account;
		Cost = source.Cost;
		Vat = source.Vat;
		Project = source.Project;
		Division = source.Division;
		IncomeArticle = source.IncomeArticle;
	}
}
