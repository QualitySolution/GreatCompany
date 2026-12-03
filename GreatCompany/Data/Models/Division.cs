using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using QS.Validation;

namespace GreatCompany.Data.Models;

[Appellative(Gender = GrammaticalGender.Neuter, Nominative = "подразделение", NominativePlural = "подразделения")]
public class Division : PropertyChangedBase, IDomainObject, IValidatableObject {
	public virtual int Id { get; set; }

	string name = "";
	[Display(Name = "Название")]
	[RequiredField]
	[MaxText(255)]
	public virtual string Name { get => name; set => SetField(ref name, value); }

	Division? parentDivision;
	[Display(Name = "Головное подразделение")]
	public virtual Division? ParentDivision { get => parentDivision; set => SetField(ref parentDivision, value); }

	Account? officialPayrollAccount;
	[Display(Name = "Счёт официальных выплат")]
	public virtual Account? OfficialPayrollAccount { get => officialPayrollAccount; set => SetField(ref officialPayrollAccount, value); }

	Account? unofficialPayrollAccount;
	[Display(Name = "Счёт неофициальных выплат")]
	public virtual Account? UnofficialPayrollAccount { get => unofficialPayrollAccount; set => SetField(ref unofficialPayrollAccount, value); }

	public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext) {
		if(Id != 0 && ParentDivision?.Id == Id)
			yield return new ValidationResult("подразделение не может быть родителем самому себе", new[] { nameof(ParentDivision) });
	}
}
