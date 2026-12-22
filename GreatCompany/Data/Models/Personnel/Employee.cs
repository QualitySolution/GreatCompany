using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using QS.DomainModel.UoW;
using QS.Utilities.Text;
using QS.Validation;

namespace GreatCompany.Data.Models.Personnel;

[Appellative(Gender = GrammaticalGender.Masculine, Nominative = "сотрудник", NominativePlural = "сотрудники")]
public class Employee : PropertyChangedBase, IDomainObject, IValidatableObject {
	public const int NamePartMaxLength = 50;

	public virtual int Id { get; set; }

	string lastName = "";
	[Display(Name = "Фамилия")]
	[RequiredField]
	[MaxText(NamePartMaxLength)]
	public virtual string LastName { get => lastName; set => SetField(ref lastName, value); }

	string firstName = "";
	[Display(Name = "Имя")]
	[RequiredField]
	[MaxText(NamePartMaxLength)]
	public virtual string FirstName { get => firstName; set => SetField(ref firstName, value); }

	string? patronymic;
	[Display(Name = "Отчество")]
	[MaxText(NamePartMaxLength)]
	public virtual string? Patronymic { get => patronymic; set => SetField(ref patronymic, value); }

	public virtual string Title => PersonHelper.PersonNameWithInitials(LastName, FirstName, Patronymic);

	Division division = null!;
	[Display(Name = "Подразделение")]
	[RequiredField]
	public virtual Division Division { get => division; set => SetField(ref division, value); }

	uint? timeTrackingUserId;
	[Display(Name = "ID пользователя в системе учёта трудозатрат")]
	[Range(typeof(uint), "1", "4294967295", ErrorMessage = "«{0}» должен быть положительным числом.")]
	public virtual uint? TimeTrackingUserId { get => timeTrackingUserId; set => SetField(ref timeTrackingUserId, value); }

	decimal? salary;
	[Display(Name = "Месячный оклад")]
	[Range(typeof(decimal), "0", "99999999999999999.99", ParseLimitsInInvariantCulture = true,
		ErrorMessage = "Укажите допустимую неотрицательную сумму оклада.")]
	public virtual decimal? Salary { get => salary; set => SetField(ref salary, value); }

	decimal officialSalary;
	[Display(Name = "Официальный оклад до НДФЛ")]
	[Range(typeof(decimal), "0", "99999999999999999.99", ParseLimitsInInvariantCulture = true,
		ErrorMessage = "Укажите допустимую неотрицательную сумму официального оклада.")]
	public virtual decimal OfficialSalary { get => officialSalary; set => SetField(ref officialSalary, value); }

	decimal officialAdvance;
	[Display(Name = "Официальный аванс на руки")]
	[Range(typeof(decimal), "0", "99999999999999999.99", ParseLimitsInInvariantCulture = true)]
	public virtual decimal OfficialAdvance { get => officialAdvance; set => SetField(ref officialAdvance, value); }

	decimal unofficialAdvance;
	[Display(Name = "Неофициальный аванс на руки")]
	[Range(typeof(decimal), "0", "99999999999999999.99", ParseLimitsInInvariantCulture = true)]
	public virtual decimal UnofficialAdvance { get => unofficialAdvance; set => SetField(ref unofficialAdvance, value); }

	PayrollCalculationMode? payrollMode;
	[Display(Name = "Способ расчёта зарплаты")]
	[RequiredField]
	[EnumDataType(typeof(PayrollCalculationMode), ErrorMessage = "Выберите способ расчёта зарплаты.")]
	[PropertyChangedAlso(nameof(UsesDailyNorm))]
	public virtual PayrollCalculationMode? PayrollMode { get => payrollMode; set => SetField(ref payrollMode, value); }

	public virtual bool UsesDailyNorm => PayrollMode == PayrollCalculationMode.DailyNorm;

	PayrollCostAllocationMode payrollCostAllocation = PayrollCostAllocationMode.ByProjectHours;
	[Display(Name = "Отнесение зарплаты на затраты")]
	public virtual PayrollCostAllocationMode PayrollCostAllocation { get => payrollCostAllocation; set => SetField(ref payrollCostAllocation, value); }

	decimal? dailyNormHours;
	[Display(Name = "Дневная норма, ч")]
	[Range(typeof(decimal), "0.01", "24", ParseLimitsInInvariantCulture = true,
		ErrorMessage = "Дневная норма должна быть больше 0 и не больше 24 часов.")]
	public virtual decimal? DailyNormHours { get => dailyNormHours; set => SetField(ref dailyNormHours, value); }

	bool isArchived;
	[Display(Name = "Архивный")]
	public virtual bool IsArchived { get => isArchived; set => SetField(ref isArchived, value); }

	public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext) {
		if(TimeTrackingUserId is uint userId &&
		   validationContext.Items.TryGetValue(nameof(IUnitOfWork), out var service) &&
		   service is IUnitOfWork uow &&
		   uow.Session.Query<Employee>().Any(x => x.Id != Id && x.TimeTrackingUserId == userId))
			yield return new ValidationResult("Этот ID уже привязан к другому сотруднику.", [nameof(TimeTrackingUserId)]);
	}
}

public enum PayrollCalculationMode {
	[Display(Name = "По факту")] Actual,
	[Display(Name = "С дневной нормой")] DailyNorm,
	[Display(Name = "Фиксированная ЗП")] FixedSalary
}

public enum PayrollCostAllocationMode {
	[Display(Name = "По списанным часам на проекты")] ByProjectHours,
	[Display(Name = "На подразделение")] Division
}
