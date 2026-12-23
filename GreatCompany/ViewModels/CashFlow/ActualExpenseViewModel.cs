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
	bool suggestIncomeTax;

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
		suggestIncomeTax = Entity.WithheldIncomeTax == null || Entity.WithheldIncomeTax == CalculatedIncomeTax;
		var vatApplied = VatApplies;
		Entity.PropertyChanged += (_, args) => {
			if(args.PropertyName == nameof(ActualExpense.PayrollPaymentKind)) {
				suggestIncomeTax = true;
				if(vatApplied != VatApplies) {
					vatApplied = VatApplies;
					RecalculateVat(Entity);
				}
				OnPropertyChanged(nameof(PaymentKind));
				OnPropertyChanged(nameof(AmountLabel));
				OnPropertyChanged(nameof(IsOfficialPayrollPayment));
			}
			if(args.PropertyName is nameof(ActualExpense.PayrollPaymentKind) or nameof(ActualExpense.Cost)) {
				if(suggestIncomeTax && IsOfficialPayrollPayment)
					Entity.WithheldIncomeTax = CalculatedIncomeTax;
				OnPropertyChanged(nameof(AmountOnHand));
			}
			if(args.PropertyName == nameof(ActualExpense.WithheldIncomeTax)) {
				OnPropertyChanged(nameof(WithheldIncomeTax));
				OnPropertyChanged(nameof(AmountOnHand));
			}
		};
		SaveCommand.ThrownExceptions.Subscribe(RxAppExceptionHandler.Handler);
	}

	public IEntityEntryViewModel PlannedExpenseEntry { get; }
	public IEntityEntryViewModel PayrollAccrualEntry { get; }
	protected override bool VatApplies => Entity.PayrollPaymentKind is null or PayrollPaymentKind.Offset;
	public bool IsOfficialPayrollPayment => Entity.IsOfficialPayrollPayment;
	decimal? CalculatedIncomeTax => Entity.Cost is decimal cost ? PayrollAccrual.CalculateIncomeTax(cost) : null;
	public string AmountLabel => IsOfficialPayrollPayment ? "Сумма до НДФЛ" : "Сумма";
	public decimal? AmountOnHand => Entity.PayrollAmountOnHand;
	public decimal? WithheldIncomeTax {
		get => Entity.WithheldIncomeTax;
		set {
			if(value == Entity.WithheldIncomeTax)
				return;
			suggestIncomeTax = false;
			Entity.WithheldIncomeTax = value;
		}
	}

	public IReadOnlyList<PayrollPaymentOption> PaymentKinds { get; } = [
		new(null, ActualExpense.OtherPayrollPaymentTitle),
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

	public void FillPayrollPayment(int accrualId, PayrollPaymentKind kind, decimal amount) {
		var accrual = UoW.GetById<PayrollAccrual>(accrualId);
		var division = accrual.Employee.Division;
		Entity.Division = division;
		Entity.PayrollAccrual = accrual;
		Entity.PayrollPaymentKind = kind;
		Entity.Purpose = $"{kind.GetEnumTitle()} — {accrual.Title}";
		var account = Entity.IsOfficialPayrollPayment || Entity.IsInsuranceContribution
			? division.OfficialPayrollAccount : division.UnofficialPayrollAccount;
		if(account != null)
			Entity.Account = account;
		Entity.Cost = amount;
	}

	public override bool Save() {
		if(!VatApplies)
			RecalculateVat(Entity);
		return base.Save();
	}
}

public record PayrollPaymentOption(PayrollPaymentKind? Kind, string Title);
