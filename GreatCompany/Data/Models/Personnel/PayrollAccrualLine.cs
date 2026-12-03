using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using QS.Validation;

namespace GreatCompany.Data.Models.Personnel;

[Appellative(Gender = GrammaticalGender.Feminine, Nominative = "строка начисления", NominativePlural = "строки начисления")]
public class PayrollAccrualLine : PropertyChangedBase, IDomainObject {
	public const int DescriptionMaxLength = 120;

	public virtual int Id { get; set; }
	PayrollAccrual payrollAccrual = null!;
	public virtual PayrollAccrual PayrollAccrual { get => payrollAccrual; set => payrollAccrual = value; }

	string description = "";
	[Display(Name = "Назначение"), RequiredField, MaxText(DescriptionMaxLength)]
	public virtual string Description { get => description; set => SetField(ref description, value); }
	public virtual string Title => Description;

	decimal amount;
	public virtual decimal Amount { get => amount; set => SetField(ref amount, Math.Round(value, 2)); }

	PayrollAccrualLineKind kind;
	public virtual PayrollAccrualLineKind Kind { get => kind; set => kind = value; }
	public virtual bool IsManual => Kind == PayrollAccrualLineKind.Manual;
}
