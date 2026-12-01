using QS.DomainModel.Entity;

namespace GreatCompany.Data.Models.Personnel;

[Appellative(Gender = GrammaticalGender.Feminine, Nominative = "запись табеля", NominativePlural = "записи табеля")]
public class TimesheetEntry : IDomainObject {
	public virtual int Id { get; set; }
	Employee employee = null!;
	public virtual Employee Employee { get => employee; set => employee = value; }
	DateTime date;
	public virtual DateTime Date { get => date; set => date = value; }
	int minutes;
	public virtual int Minutes { get => minutes; set => minutes = value; }
	TimesheetTimeSource source;
	public virtual TimesheetTimeSource Source { get => source; set => source = value; }
	Project? project;
	public virtual Project? Project { get => project; set => project = value; }

	public virtual bool IsManualOverride => Source == TimesheetTimeSource.Manual && Project == null;
	public virtual string Title => $"{Employee.Title}, {Date:dd.MM.yyyy}";
}

public enum TimesheetTimeSource {
	Manual,
	Worklogs
}
