using System.ComponentModel;
using ReactiveUI.Primitives;
using GreatCompany.Data.Models;
using GreatCompany.Data.Taxes;
using QS.Dialog;
using QS.DomainModel.Entity;
using QS.Navigation;
using QS.Project.Domain;
using QS.ViewModels.Dialog;
using ReactiveUI;

namespace GreatCompany.ViewModels;

public abstract class CardViewModelBase<TEntity> : EntityDialogViewModelBase<TEntity>
	where TEntity : class, IDomainObject, new() {
	protected CardDependencies Deps { get; }

	protected CardViewModelBase(IEntityUoWBuilder uowBuilder, CardDependencies deps)
		: base(uowBuilder, deps.UnitOfWork, deps.Navigation, deps.Validator, deps.ChangeWatcher) {
		Deps = deps;

		SaveCommand = ReactiveCommand.Create(() => { SaveAndClose(); });
		CancelCommand = ReactiveCommand.Create(() => Close(true, CloseSource.Cancel));

		if(Entity is INotifyPropertyChanged entity)
			entity.PropertyChanged += (_, _) => HasChanges = true;

		if(Entity is IVatDocument vatDocument && Entity is INotifyPropertyChanged vatSource) {
			manualExpenseVat = VatApplies && Entity is ExpenseDocumentBase && Entity.Id != 0;
			// сохранённый документ с нулевым НДС на счёте с НДС - документ без НДС
			withoutVat = VatApplies && TaxCalculator.HasVat(vatDocument.Account?.TaxRegime)
				&& vatDocument.Vat == 0 && vatDocument.Cost is not (null or 0);
			vatSource.PropertyChanged += (_, e) => OnVatInputChanged(vatDocument, e.PropertyName);
		}
	}

	protected virtual bool VatApplies => true;

	/// <summary>отказаться от НДС имеет смысл только на счёте с НДС</summary>
	public bool ShowWithoutVat => VatApplies && Entity is IVatDocument document && TaxCalculator.HasVat(document.Account?.TaxRegime);

	/// <summary>у документа без НДС поле НДС не показывается</summary>
	public bool ShowVat => ShowWithoutVat && !WithoutVat;

	bool withoutVat;
	bool manualExpenseVat;
	bool calculatingVat;
	/// <summary>
	/// в базе документ без НДС - это просто НДС 0, галочка только для удобства:
	/// поставили - НДС обнуляется, сняли - снова считается сам
	/// </summary>
	public bool WithoutVat { get => withoutVat; set => ApplyWithoutVat(value); }

	protected void ApplyWithoutVat(bool value) {
		var changed = withoutVat != value;
		withoutVat = value;
		OnPropertyChanged(nameof(WithoutVat));
		if(Entity is ExpenseDocumentBase && changed && value)
			manualExpenseVat = false;
		if(Entity is IVatDocument document && (Entity is not ExpenseDocumentBase || changed))
			RecalculateVat(document);
	}

	// В расходах ручная или сохранённая сумма НДС сохраняется при изменении остальных полей.
	// В доходах НДС пересчитывается при изменении суммы, счёта или даты.
	void OnVatInputChanged(IVatDocument document, string? propertyName) {
		if(propertyName == nameof(IVatDocument.Vat) && document is ExpenseDocumentBase && !calculatingVat) {
			manualExpenseVat = true;
			return;
		}
		if(propertyName is not (nameof(IVatDocument.Cost) or nameof(IVatDocument.Account) or "Date"))
			return;

		RecalculateVat(document);
	}

	protected void RecalculateVat(IVatDocument document) {
		var vatApplies = VatApplies;
		if(!vatApplies)
			manualExpenseVat = false;
		if(document is not ExpenseDocumentBase || !manualExpenseVat || WithoutVat) {
			calculatingVat = true;
			try {
				document.Vat = !vatApplies || WithoutVat ? 0 : TaxCalculator.CalculateVat(document.Account?.TaxRegime, document.Cost, document.TaxDate);
			} finally {
				calculatingVat = false;
			}
		}
		OnPropertyChanged(nameof(ShowVat));
		OnPropertyChanged(nameof(ShowWithoutVat));
	}

	// в библиотечном диалоге Entity - поле, а вьюхи биндятся на свойства
	public new TEntity Entity => base.Entity;

	public ReactiveCommand<RxVoid, RxVoid> SaveCommand { get; }
	public ReactiveCommand<RxVoid, RxVoid> CancelCommand { get; }

	public override bool Save() {
		if(!base.Save())
			return false;

		HasChanges = false;
		return true;
	}

	protected override bool Validate() {
		if(base.Validate())
			return true;

		var errors = string.Join("\n• ", validator.Results.Select(r => r.ErrorMessage));
		Deps.Interactive.ShowMessage(ImportanceLevel.Warning, "Проверьте заполнение:\n• " + errors, "Не сохранено");
		return false;
	}
}
