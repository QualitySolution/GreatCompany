using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using QS.Validation;

namespace GreatCompany.Data.Models.Personnel;

[Appellative(Gender = GrammaticalGender.Neuter, Nominative = "начисление зарплаты", NominativePlural = "начисления зарплаты")]
public class PayrollAccrual : PropertyChangedBase, IDomainObject, IValidatableObject {
	const decimal InsuranceContributionRate = 0.1502m;

	public virtual int Id { get; set; }

	Employee employee = null!;
	public virtual Employee Employee { get => employee; set => employee = value; }
	DateTime month;
	public virtual DateTime Month { get => month; set => month = value; }
	decimal? salary;
	[Display(Name = "Месячный оклад"), RequiredField]
	public virtual decimal? Salary { get => salary; set => salary = value; }
	decimal officialSalary;
	[Display(Name = "Официальная часть до НДФЛ")]
	[Range(typeof(decimal), "0", "99999999999999999.99", ParseLimitsInInvariantCulture = true,
		ErrorMessage = "Укажите допустимую неотрицательную сумму официальной части.")]
	[PropertyChangedAlso(nameof(IncomeTax), nameof(OfficialNet), nameof(InsuranceContributions))]
	public virtual decimal OfficialSalary { get => officialSalary; set => SetField(ref officialSalary, value); }
	int normMinutes;
	[PropertyChangedAlso(nameof(NormHours))]
	public virtual int NormMinutes { get => normMinutes; set => SetField(ref normMinutes, value); }
	int payrollMinutes;
	[PropertyChangedAlso(nameof(Hours))]
	public virtual int PayrollMinutes { get => payrollMinutes; set => SetField(ref payrollMinutes, value); }

	public virtual IList<PayrollAccrualLine> Lines { get; protected set; } = new List<PayrollAccrualLine>();

	public virtual string Title => $"{Employee.Title} · {Month:MM.yyyy}";
	public virtual decimal NormHours => NormMinutes / 60m;
	public virtual decimal Hours => PayrollMinutes / 60m;
	public virtual decimal? PayForHours => NormMinutes > 0 ? Salary * PayrollMinutes / NormMinutes : null;
	public virtual decimal Gross => Lines.Sum(line => line.Amount);
	public virtual decimal InsuranceContributions => Math.Round(OfficialSalary * InsuranceContributionRate, 2, MidpointRounding.AwayFromZero);
	public virtual decimal IncomeTax => CalculateIncomeTax(OfficialSalary);
	public virtual decimal OfficialNet => OfficialSalary - IncomeTax;
	public virtual decimal Net => Gross - IncomeTax;
	public virtual bool MissingHourlyNorm => NormMinutes <= 0 && Lines.Any(line => line.Kind == PayrollAccrualLineKind.Hourly);

	public virtual (decimal Official, decimal Unofficial) RemainingSalary(IReadOnlyList<ActualExpense> payments) {
		var remaining = Math.Max(0m, Gross - payments.Where(expense => !expense.IsInsuranceContribution).Sum(expense => expense.Cost ?? 0));
		var officialPaid = payments.Where(expense => expense.IsOfficialPayrollPayment).Sum(expense => expense.Cost ?? 0);
		var officialRemaining = Math.Clamp(OfficialSalary - officialPaid, 0m, remaining);
		return (officialRemaining, remaining - officialRemaining);
	}

	public virtual decimal RemainingInsuranceContributions(IReadOnlyList<ActualExpense> payments) =>
		Math.Max(0m, InsuranceContributions - payments.Where(expense => expense.IsInsuranceContribution).Sum(expense => expense.Cost ?? 0));

	public virtual void AddBaseLine() {
		var fixedSalary = Employee.PayrollMode == PayrollCalculationMode.FixedSalary;
		Lines.Add(new PayrollAccrualLine {
			PayrollAccrual = this,
			Kind = fixedSalary ? PayrollAccrualLineKind.FixedSalary : PayrollAccrualLineKind.Hourly,
			Description = fixedSalary ? "Месячный оклад" : "По часам табеля",
			Amount = (fixedSalary ? Salary : PayForHours) ?? 0
		});
	}

	public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext) {
		if(MissingHourlyNorm)
			yield return new ValidationResult("В выбранном месяце нет рабочих дней по календарю.", [nameof(NormMinutes)]);
	}

	public static decimal CalculateIncomeTax(decimal officialSalary) =>
		officialSalary - Math.Round(officialSalary * 0.87m, 2, MidpointRounding.AwayFromZero);
}
