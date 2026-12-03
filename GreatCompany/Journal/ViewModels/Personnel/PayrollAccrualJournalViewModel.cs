using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.ViewModels.Personnel;
using NHibernate;
using NHibernate.Criterion;
using NHibernate.Transform;
using QS.DomainModel.NotifyChange;
using QS.DomainModel.UoW;
using QS.Journal;
using QS.Navigation;
using QS.Permissions;
using QS.Utilities.Text;

namespace GreatCompany.Journal.ViewModels.Personnel;

public class PayrollAccrualJournalViewModel : EntityJournalViewModelBase<PayrollAccrual, PayrollAccrualViewModel, PayrollAccrualJournalNode> {
	public PayrollAccrualJournalViewModel(IUnitOfWorkFactory unitOfWorkFactory, INavigationManager navigationManager,
		IEntityChangeWatcher changeWatcher, ICurrentPermissionService? currentPermissionService = null)
		: base(unitOfWorkFactory, navigationManager, changeWatcher, currentPermissionService: currentPermissionService) {
		VisibleCreateAction = false;
		VisibleDeleteAction = false;
		UpdateOnChanges(typeof(PayrollAccrual), typeof(PayrollAccrualLine), typeof(ActualExpense));
	}

	protected override IQueryOver<PayrollAccrual> ItemsQuery(IUnitOfWork uow) {
		PayrollAccrual accrual = null!;
		Employee employee = null!;
		PayrollAccrualJournalNode result = null!;
		var gross = QueryOver.Of<PayrollAccrualLine>().Where(line => line.PayrollAccrual.Id == accrual.Id)
			.Select(Projections.Sum<PayrollAccrualLine>(line => line.Amount));
		var paid = QueryOver.Of<ActualExpense>().Where(expense => expense.PayrollAccrual!.Id == accrual.Id)
			.Select(Projections.Sum<ActualExpense>(expense => expense.Cost));

		return uow.Session.QueryOver(() => accrual)
			.JoinAlias(() => accrual.Employee, () => employee)
			.Where(GetSearchCriterion(() => employee.LastName, () => employee.FirstName, () => employee.Patronymic))
			.SelectList(list => list
				.Select(() => accrual.Id).WithAlias(() => result.Id)
				.Select(() => accrual.Month).WithAlias(() => result.Month)
				.Select(() => accrual.PayrollMinutes).WithAlias(() => result.PayrollMinutes)
				.Select(() => accrual.OfficialSalary).WithAlias(() => result.OfficialSalary)
				.Select(() => employee.LastName).WithAlias(() => result.LastName)
				.Select(() => employee.FirstName).WithAlias(() => result.FirstName)
				.Select(() => employee.Patronymic).WithAlias(() => result.Patronymic)
				.SelectSubQuery(gross).WithAlias(() => result.Gross)
				.SelectSubQuery(paid).WithAlias(() => result.Paid))
			.OrderBy(() => accrual.Month).Desc
			.ThenBy(() => employee.LastName).Asc
			.ThenBy(() => employee.FirstName).Asc
			.ThenBy(() => accrual.Id).Asc
			.TransformUsing(Transformers.AliasToBean<PayrollAccrualJournalNode>());
	}
}

public class PayrollAccrualJournalNode {
	public int Id { get; set; }
	public DateTime Month { get; set; }
	public int PayrollMinutes { get; set; }
	public decimal OfficialSalary { get; set; }
	public string LastName { get; set; } = "";
	public string FirstName { get; set; } = "";
	public string? Patronymic { get; set; }
	public decimal? Gross { get; set; }
	public decimal? Paid { get; set; }
	public string Name => PersonHelper.PersonNameWithInitials(LastName, FirstName, Patronymic);
	public string Title => $"{Name} · {Month:MM.yyyy}";
	public decimal Hours => PayrollMinutes / 60m;
	public decimal Remaining => Gross.GetValueOrDefault() - PayrollAccrual.CalculateIncomeTax(OfficialSalary) - Paid.GetValueOrDefault();
}
