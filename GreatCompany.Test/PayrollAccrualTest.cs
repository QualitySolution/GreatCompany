using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Journal.ViewModels.Personnel;
using NUnit.Framework;

namespace GreatCompany.Test;

public class PayrollAccrualTest {
	[TestCase(PayrollCalculationMode.Actual, 9600, PayrollAccrualLineKind.Hourly, 30000,
		Description = "Режим по факту начисляет оплату пропорционально часам")]
	[TestCase(PayrollCalculationMode.DailyNorm, 9600, PayrollAccrualLineKind.Hourly, 30000,
		Description = "Режим с дневной нормой использует часы табеля")]
	[TestCase(PayrollCalculationMode.FixedSalary, 0, PayrollAccrualLineKind.FixedSalary, 60000,
		Description = "Фиксированная зарплата начисляется полным окладом даже при нулевой норме часов")]
	public void AddsBaseLineForEmployeeMode(PayrollCalculationMode mode, int normMinutes, PayrollAccrualLineKind kind, decimal amount) {
		var accrual = new PayrollAccrual {
			Employee = new Employee { PayrollMode = mode },
			Salary = 60000m,
			NormMinutes = normMinutes,
			PayrollMinutes = 4800
		};

		accrual.AddBaseLine();

		Assert.That(accrual.Lines, Has.Count.EqualTo(1));
		Assert.That(accrual.Lines[0].Kind, Is.EqualTo(kind));
		Assert.That(accrual.Gross, Is.EqualTo(amount));
		Assert.That(accrual.MissingHourlyNorm, Is.False);
	}

	[TestCase(0, 0, 0, 69000, Description = "При нулевой официальной части удержания нет")]
	[TestCase(50000, 6500, 43500, 62500, Description = "НДФЛ удерживается с официальной части начисления")]
	[TestCase(0.50, 0.06, 0.44, 68999.94, Description = "Официальная сумма на руки округляется до копеек")]
	public void SubtractsIncomeTaxFromOfficialSalary(decimal official, decimal tax, decimal officialNet, decimal net) {
		var accrual = new PayrollAccrual { OfficialSalary = official };
		accrual.Lines.Add(new PayrollAccrualLine { Amount = 60000m });
		accrual.Lines.Add(new PayrollAccrualLine { Amount = 9000m });
		Assert.That(accrual.IncomeTax, Is.EqualTo(tax));
		Assert.That(accrual.OfficialNet, Is.EqualTo(officialNet));
		Assert.That(accrual.Net, Is.EqualTo(net));
	}

	[Test(Description = "Расход закрывает начисление полной суммой, а сотрудник получает сумму за вычетом удержания")]
	public void OfficialPaymentSettlesGrossAccrual() {
		var expense = new ActualExpense { PayrollPaymentKind = PayrollPaymentKind.OfficialAdvance, Cost = 10000m };
		expense.WithheldIncomeTax = PayrollAccrual.CalculateIncomeTax(expense.Cost.Value);
		var journal = new PayrollAccrualJournalNode { Gross = 10000m, Paid = expense.Cost };

		Assert.That(expense.WithheldIncomeTax, Is.EqualTo(1300m));
		Assert.That(expense.PayrollAmountOnHand, Is.EqualTo(8700m));
		Assert.That(journal.Remaining, Is.Zero);
	}

	[Test(Description = "У старой официальной выплаты сумма на руки неизвестна, а смена вида выплаты очищает удержание")]
	public void UsesWithholdingOnlyForOfficialPayments() {
		var expense = new ActualExpense { PayrollPaymentKind = PayrollPaymentKind.OfficialSalary, Cost = 10000m };

		Assert.That(expense.PayrollAmountOnHand, Is.Null);
		expense.WithheldIncomeTax = 1200m;
		Assert.That(expense.PayrollAmountOnHand, Is.EqualTo(8800m));
		expense.PayrollPaymentKind = PayrollPaymentKind.UnofficialSalary;
		Assert.That(expense.WithheldIncomeTax, Is.Null);
		Assert.That(expense.PayrollAmountOnHand, Is.EqualTo(10000m));
	}

	[Test(Description = "Остаток зарплаты учитывает аванс и предыдущие выплаты только по своей части, официальная часть считается до удержания")]
	public void SuggestsRemainingSalaryByPaymentKind() {
		var accrual = new PayrollAccrual { OfficialSalary = 10000m };
		accrual.Lines.Add(new PayrollAccrualLine { Amount = 18000m });
		ActualExpense[] payments = [
			new() { PayrollPaymentKind = PayrollPaymentKind.OfficialAdvance, Cost = 4000m, WithheldIncomeTax = 520m },
			new() { PayrollPaymentKind = PayrollPaymentKind.OfficialSalary, Cost = 1500m, WithheldIncomeTax = 195m },
			new() { PayrollPaymentKind = PayrollPaymentKind.UnofficialAdvance, Cost = 2500m },
			new() { PayrollPaymentKind = PayrollPaymentKind.UnofficialSalary, Cost = 1000m },
			new() { Cost = 500m }
		];

		Assert.That(accrual.RemainingSalary(true, payments), Is.EqualTo(4500m));
		Assert.That(accrual.RemainingSalary(false, payments), Is.EqualTo(4500m));
		payments[1].Cost = 7500m;
		Assert.That(accrual.RemainingSalary(true, payments), Is.Zero);
	}
}
