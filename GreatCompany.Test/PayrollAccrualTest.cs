using GreatCompany.Data.Models.Personnel;
using GreatCompany.Journal.ViewModels.Personnel;
using NUnit.Framework;

namespace GreatCompany.Test;

public class PayrollAccrualTest {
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
