using System.ComponentModel.DataAnnotations;
using QS.DomainModel.Entity;
using QS.Validation;

namespace GreatCompany.Data.Models.Personnel;

[Appellative(Gender = GrammaticalGender.Neuter, Nominative = "начисление зарплаты", NominativePlural = "начисления зарплаты")]
public class PayrollAccrual : PropertyChangedBase, IDomainObject {
	public virtual int Id { get; set; }

	Employee employee = null!;
	public virtual Employee Employee { get => employee; set => employee = value; }
	DateTime month;
	public virtual DateTime Month { get => month; set => month = value; }
	decimal? salary;
	[Display(Name = "Месячный оклад"), RequiredField]
	public virtual decimal? Salary { get => salary; set => salary = value; }
	int normMinutes;
	[Display(Name = "Норма часов за месяц"), Range(1, int.MaxValue, ErrorMessage = "В выбранном месяце нет рабочих дней по календарю.")]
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
}
