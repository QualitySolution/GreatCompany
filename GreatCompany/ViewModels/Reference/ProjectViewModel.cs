using GreatCompany.Data.Models;
using GreatCompany.Journal.ViewModels.Reference;
using QS.Project.Domain;
using QS.ViewModels.Control.EEVM;

namespace GreatCompany.ViewModels.Reference;

public class ProjectViewModel : CardViewModelBase<Project> {
	public ProjectViewModel(IEntityUoWBuilder uowBuilder, CardDependencies deps)
		: base(uowBuilder, deps) {
		var builder = new CommonEEVMBuilderFactory<Project>(this, Entity, UoW, deps.Navigation, deps.Scope);

		DivisionEntry = builder.ForProperty(x => x.Division)
			.UseViewModelJournalAndAutocompleter<DivisionJournalViewModel>()
			.UseViewModelDialog<DivisionViewModel>()
			.Finish();

		CostAllocationDivisionEntry = builder.ForProperty(x => x.CostAllocationDivision)
			.UseViewModelJournalAndAutocompleter<DivisionJournalViewModel>()
			.UseViewModelDialog<DivisionViewModel>()
			.Finish();

		ParentProjectEntry = builder.ForProperty(x => x.ParentProject)
			.UseViewModelJournalAndAutocompleter<ProjectJournalViewModel>()
			.UseViewModelDialog<ProjectViewModel>()
			.Finish();

		Entity.PropertyChanged += (_, e) => {
			if(e.PropertyName == nameof(Project.Kind))
				OnPropertyChanged(nameof(IsInternal));
		};
	}

	public static IReadOnlyList<ProjectKind> ProjectKinds { get; } = Enum.GetValues<ProjectKind>();
	public bool IsInternal => Entity.Kind == ProjectKind.Internal;
	public IEntityEntryViewModel DivisionEntry { get; }
	public IEntityEntryViewModel CostAllocationDivisionEntry { get; }
	public IEntityEntryViewModel ParentProjectEntry { get; }
}
