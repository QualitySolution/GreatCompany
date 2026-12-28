using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using QS.Validation;

namespace GreatCompany.Data.Models;

public abstract class ProjectDocumentBase : PropertyChangedBase, IDomainObject, IValidatableObject {
	public virtual int Id { get; set; }

	string purpose = "";
	[Display(Name = "Назначение")]
	[RequiredField]
	[PropertyChangedAlso(nameof(Title))]
	public virtual string Purpose { get => purpose; set => SetField(ref purpose, value); }

	public virtual string Title => Purpose;

	Division division = null!;
	[Display(Name = "Подразделение")]
	[RequiredField]
	public virtual Division Division { get => division; set => SetField(ref division, value); }

	Project? project;
	[Display(Name = "Проект")]
	public virtual Project? Project {
		get => project;
		// При выборе проекта предлагаем его подразделение. Проверяем соответствие при сохранении.
		set {
			if(SetField(ref project, value) && value != null)
				Division = value.Division;
		}
	}

	public virtual string? DivisionError => Project?.Division is { } expected && expected.Id != Division?.Id
		? $"Для проекта «{Project.Name}» выберите подразделение «{expected.Name}» или очистите поле «Проект»."
		: null;

	public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext) {
		if(DivisionError is { } error)
			yield return new ValidationResult(error, [nameof(Project), nameof(Division)]);
	}
}
