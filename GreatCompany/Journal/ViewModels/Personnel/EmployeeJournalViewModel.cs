using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.ViewModels.Personnel;
using NHibernate;
using NHibernate.SqlCommand;
using NHibernate.Transform;
using QS.DomainModel.NotifyChange;
using QS.DomainModel.UoW;
using QS.Journal;
using QS.Navigation;
using QS.Permissions;
using QS.Project.Journal;
using QS.Utilities.Text;

namespace GreatCompany.Journal.ViewModels.Personnel;

public class EmployeeJournalViewModel : EntityJournalViewModelBase<Employee, EmployeeViewModel, EmployeeJournalNode> {
	public EmployeeJournalViewModel(
		IUnitOfWorkFactory unitOfWorkFactory,
		INavigationManager navigationManager,
		IEntityChangeWatcher changeWatcher,
		Func<IJournalViewModel, EmployeeFilterViewModel> filterFactory,
		ICurrentPermissionService? currentPermissionService = null)
		: base(unitOfWorkFactory, navigationManager, changeWatcher, currentPermissionService: currentPermissionService) {
		JournalFilter = Filter = filterFactory(this);
		VisibleDeleteAction = false;
	}

	public EmployeeFilterViewModel Filter { get; }

	protected override IQueryOver<Employee> ItemsQuery(IUnitOfWork uow) {
		Employee employeeAlias = null!;
		Division divisionAlias = null!;
		EmployeeJournalNode resultAlias = null!;

		var query = uow.Session.QueryOver(() => employeeAlias)
			.JoinAlias(() => employeeAlias.Division, () => divisionAlias, JoinType.InnerJoin)
			.Where(GetSearchCriterion(() => employeeAlias.LastName, () => employeeAlias.FirstName, () => employeeAlias.Patronymic));

		if(!Filter.ShowArchived)
			query.Where(() => !employeeAlias.IsArchived);

		return query
			.SelectList(list => list
				.Select(() => employeeAlias.Id).WithAlias(() => resultAlias.Id)
				.Select(() => employeeAlias.LastName).WithAlias(() => resultAlias.LastName)
				.Select(() => employeeAlias.FirstName).WithAlias(() => resultAlias.FirstName)
				.Select(() => employeeAlias.Patronymic).WithAlias(() => resultAlias.Patronymic)
				.Select(() => divisionAlias.Name).WithAlias(() => resultAlias.DivisionName)
				.Select(() => employeeAlias.IsArchived).WithAlias(() => resultAlias.IsArchived))
			.OrderBy(() => employeeAlias.LastName).Asc
			.ThenBy(() => employeeAlias.FirstName).Asc
			.ThenBy(() => employeeAlias.Id).Asc
			.TransformUsing(Transformers.AliasToBean<EmployeeJournalNode>());
	}
}

public class EmployeeJournalNode {
	public int Id { get; set; }
	public string LastName { get; set; } = "";
	public string FirstName { get; set; } = "";
	public string? Patronymic { get; set; }
	public string Name => PersonHelper.PersonNameWithInitials(LastName, FirstName, Patronymic);
	public string DivisionName { get; set; } = "";
	public bool IsArchived { get; set; }
	public string RowColor => IsArchived ? "gray" : "black";
	public string Status => IsArchived ? "Архивный" : "";
}

public class EmployeeFilterViewModel : JournalFilterViewModelBase<EmployeeFilterViewModel> {
	public EmployeeFilterViewModel(IJournalViewModel journalViewModel) : base(journalViewModel) {
	}

	bool showArchived;
	public virtual bool ShowArchived { get => showArchived; set => SetField(ref showArchived, value); }
}
