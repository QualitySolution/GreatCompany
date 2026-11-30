using GreatCompany.Data.Models.Personnel;
using GreatCompany.Journal.ViewModels.Reference;
using GreatCompany.ViewModels.Reference;
using NHibernate.Linq;
using QS.Dialog;
using QS.Project.Domain;
using QS.ViewModels.Control.EEVM;

namespace GreatCompany.ViewModels.Personnel;

public class EmployeeViewModel : CardViewModelBase<Employee> {
	public EmployeeViewModel(IEntityUoWBuilder uowBuilder, CardDependencies deps)
		: base(uowBuilder, deps) {
		var builder = new CommonEEVMBuilderFactory<Employee>(this, Entity, UoW, deps.Navigation, deps.Scope);
		DivisionEntry = builder.ForProperty(x => x.Division)
			.UseViewModelJournalAndAutocompleter<DivisionJournalViewModel>()
			.UseViewModelDialog<DivisionViewModel>()
			.Finish();
	}

	public IEntityEntryViewModel DivisionEntry { get; }
	public IReadOnlyList<WorkingTimeMode> TimeModes { get; } = Enum.GetValues<WorkingTimeMode>();

	protected override bool Validate() {
		if(!base.Validate())
			return false;

		var otherEmployees = UoW.Session.Query<Employee>().Where(x => x.Id != Entity.Id);
		if(Entity.IntraId is uint intraId && otherEmployees.Any(x => x.IntraId == intraId))
			return ShowDuplicateId("IntraService");
		if(Entity.DevpromId is uint devpromId && otherEmployees.Any(x => x.DevpromId == devpromId))
			return ShowDuplicateId("Devprom");

		return true;
	}

	bool ShowDuplicateId(string source) {
		Deps.Interactive.ShowMessage(ImportanceLevel.Warning,
			$"Этот ID в {source} уже привязан к другому сотруднику.", "Не сохранено");
		return false;
	}
}
