using GreatCompany.Data.Models.Personnel;
using GreatCompany.Journal.ViewModels.Reference;
using GreatCompany.ViewModels.Reference;
using QS.DomainModel.UoW;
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

		Validations.Single().ValidationContext.Items[nameof(IUnitOfWork)] = UoW;
	}

	public IEntityEntryViewModel DivisionEntry { get; }
	public IReadOnlyList<PayrollCalculationMode> PayrollModes { get; } = Enum.GetValues<PayrollCalculationMode>();
	public IReadOnlyList<PayrollCostAllocationMode> PayrollCostAllocations { get; } = Enum.GetValues<PayrollCostAllocationMode>();
}
