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

	[TestCase(0, 0, 0, 59000, Description = "При нулевой официальной части удержания нет")]
	[TestCase(50000, 6500, 43500, 52500, Description = "НДФЛ удерживается с официальной части, остаток уменьшается на выплату")]
	[TestCase(0.50, 0.06, 0.44, 58999.94, Description = "Официальная сумма на руки округляется до копеек")]
	public void SubtractsIncomeTaxFromOfficialSalary(decimal official, decimal tax, decimal officialNet, decimal remaining) {
		var accrual = new PayrollAccrual { OfficialSalary = official };
		accrual.Lines.Add(new PayrollAccrualLine { Amount = 60000m });
		accrual.Lines.Add(new PayrollAccrualLine { Amount = 9000m });
		var journal = new PayrollAccrualJournalNode { OfficialSalary = official, Gross = accrual.Gross, Paid = 10000m };

		Assert.That(accrual.IncomeTax, Is.EqualTo(tax));
		Assert.That(accrual.OfficialNet, Is.EqualTo(officialNet));
		Assert.That(accrual.Net, Is.EqualTo(remaining + 10000m));
		Assert.That(journal.Remaining, Is.EqualTo(remaining));
	}
}
