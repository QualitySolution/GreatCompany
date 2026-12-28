using GreatCompany.Data;
using GreatCompany.Data.Models;
using GreatCompany.Journal.ViewModels.Reference;
using QS.Dialog;
using QS.Project.Domain;
using QS.ViewModels.Control.EEVM;

namespace GreatCompany.ViewModels.Reference;

public class ProjectViewModel : CardViewModelBase<Project> {
	readonly int? originalDivisionId;

	public ProjectViewModel(IEntityUoWBuilder uowBuilder, CardDependencies deps)
		: base(uowBuilder, deps) {
		var builder = new CommonEEVMBuilderFactory<Project>(this, Entity, UoW, deps.Navigation, deps.Scope);

		DivisionEntry = builder.ForProperty(x => x.Division)
			.UseViewModelJournalAndAutocompleter<DivisionJournalViewModel>()
			.UseViewModelDialog<DivisionViewModel>()
			.Finish();
		originalDivisionId = Entity.Division?.Id;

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

	protected override bool Validate() {
		if(!base.Validate())
			return false;
		if(Entity.Id == 0 || Entity.Division.Id == originalDivisionId || !ProjectDocuments.HasReferences(UoW.Session, Entity.Id))
			return true;
		Deps.Interactive.ShowMessage(ImportanceLevel.Warning,
			"У проекта есть финансовые документы или шаблоны. Для другого подразделения создайте новый проект.", "Проект связан с документами");
		return false;
	}

	public bool IsInternal => Entity.Kind == ProjectKind.Internal;
	public IEntityEntryViewModel DivisionEntry { get; }
	public IEntityEntryViewModel CostAllocationDivisionEntry { get; }
	public IEntityEntryViewModel ParentProjectEntry { get; }
}
