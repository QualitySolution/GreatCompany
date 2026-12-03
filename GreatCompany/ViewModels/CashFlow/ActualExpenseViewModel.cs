using GreatCompany.Data.Models;
using GreatCompany.Journal.ViewModels.CashFlow;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Journal.ViewModels.Personnel;
using GreatCompany.ViewModels.Personnel;
using QS.DomainModel.UoW;
using QS.Dialog;
using QS.Project.Domain;
using QS.Utilities.Enums;
using QS.ViewModels.Control.EEVM;

namespace GreatCompany.ViewModels.CashFlow;

public class ActualExpenseViewModel : ExpenseCardViewModelBase<ActualExpense> {
	public ActualExpenseViewModel(
		IEntityUoWBuilder uowBuilder,
		CardDependencies deps,
		// журнал открывает карточку по шаблону и передаёт его номер.
		// при обычном создании 0
		int templateId = 0)
		: base(uowBuilder, deps) {
		var builder = new CommonEEVMBuilderFactory<ActualExpense>(this, Entity, UoW, deps.Navigation, deps.Scope);

		PlannedExpenseEntry = builder.ForProperty(x => x.PlannedExpense)
			.UseViewModelJournalAndAutocompleter<PlannedExpenseJournalViewModel>()
			.UseViewModelDialog<PlannedExpenseViewModel>()
			.Finish();

		PayrollAccrualEntry = builder.ForProperty(x => x.PayrollAccrual)
			.UseViewModelJournalAndAutocompleter<PayrollAccrualJournalViewModel>()
			.UseViewModelDialog<PayrollAccrualViewModel>()
			.Finish();

		FillFromTemplate(templateId);
		Entity.PropertyChanged += (_, args) => {
			if(args.PropertyName == nameof(ActualExpense.PayrollPaymentKind))
				OnPropertyChanged(nameof(PaymentKind));
		};
		SaveCommand.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
	}

	public IEntityEntryViewModel PlannedExpenseEntry { get; }
	public IEntityEntryViewModel PayrollAccrualEntry { get; }

	public IReadOnlyList<PayrollPaymentOption> PaymentKinds { get; } = [
		new(null, "Другая выплата"),
		.. Enum.GetValues<PayrollPaymentKind>().Where(kind => kind != PayrollPaymentKind.Offset)
			.Select(kind => new PayrollPaymentOption(kind, kind.GetEnumTitle()))
	];

	public PayrollPaymentOption? PaymentKind {
		get => PaymentKinds.SingleOrDefault(option => option.Kind == Entity.PayrollPaymentKind);
		set {
			if(value != null)
				Entity.PayrollPaymentKind = value.Kind;
		}
	}

	public void FillPayrollAdvance(int accrualId, PayrollPaymentKind kind, decimal amount) {
		var accrual = UoW.GetById<PayrollAccrual>(accrualId);
		var division = accrual.Employee.Division;
		Entity.Division = division;
		Entity.PayrollAccrual = accrual;
		Entity.PayrollPaymentKind = kind;
		Entity.Purpose = $"{kind.GetEnumTitle()} — {accrual.Title}";
		var account = kind == PayrollPaymentKind.OfficialAdvance ? division.OfficialPayrollAccount : division.UnofficialPayrollAccount;
		if(account != null)
			Entity.Account = account;
		Entity.Cost = amount;
		ApplyWithoutVat(true);
	}
}

public record PayrollPaymentOption(PayrollPaymentKind? Kind, string Title);
