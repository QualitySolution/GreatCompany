using QS.DomainModel.Entity;

namespace GreatCompany.Data.Models.Personnel;

[Appellative(Gender = GrammaticalGender.Masculine, Nominative = "план трудозатрат", NominativePlural = "планы трудозатрат")]
public class LaborPlan : IDomainObject {
	public virtual int Id { get; set; }
	Employee employee = null!;
	public virtual Employee Employee { get => employee; set => employee = value; }
	DateTime month;
	public virtual DateTime Month { get => month; set => month = new DateTime(value.Year, value.Month, 1); }
	public virtual string Title => $"{Employee.Title} · {Month:MM.yyyy}";
}

[Appellative(Gender = GrammaticalGender.Feminine, Nominative = "строка плана трудозатрат", NominativePlural = "строки плана трудозатрат")]
public class LaborPlanLine : IDomainObject {
	public virtual int Id { get; set; }
	LaborPlan laborPlan = null!;
	public virtual LaborPlan LaborPlan { get => laborPlan; set => laborPlan = value; }
	Project project = null!;
	public virtual Project Project { get => project; set => project = value; }
	int minutes;
	public virtual int Minutes { get => minutes; set => minutes = value; }
	public virtual string Title => $"{LaborPlan.Title} · {Project.Name}";
}
