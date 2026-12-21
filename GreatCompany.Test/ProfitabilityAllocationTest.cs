using System;
using System.Collections.Generic;
using System.Linq;
using GreatCompany.Data.Analytics;
using NUnit.Framework;
using static GreatCompany.Data.Analytics.ProfitabilityReport;

namespace GreatCompany.Test;

public class ProfitabilityAllocationTest {
	static readonly DateTime November = new(2026, 11, 1);
	static readonly DateTime December = November.AddMonths(1);
	static readonly IReadOnlyDictionary<int, string> Divisions = new Dictionary<int, string> {
		[1] = "Разработка",
		[2] = "Продажи"
	};

	[Test(Description = "Расходы команды группируются по статьям и полностью распределяются по долям 70% и 30%.")]
	public void AllocatesTeamExpensesByArticle() {
		AllocationCost[] costs = [
			new(1, November, 1, "Лицензии", 8000m),
			new(1, November, 1, "Лицензии", 3000m),
			new(1, November, null, "Трудозатраты внутренних проектов", 4000m)
		];

		var first = AllocateExpenses(costs, new Dictionary<(int, DateTime), (int, int)> { [(1, November)] = (4200, 6000) }, Divisions);
		var second = AllocateExpenses(costs, new Dictionary<(int, DateTime), (int, int)> { [(1, November)] = (1800, 6000) }, Divisions);

		Assert.Multiple(() => {
			Assert.That(first.Count, Is.EqualTo(2));
			Assert.That(first.Single(x => x.Article == "Лицензии").Actual, Is.EqualTo(7700m));
			Assert.That(first.Sum(x => x.Actual), Is.EqualTo(10500m));
			Assert.That(second.Sum(x => x.Actual), Is.EqualTo(4500m));
			Assert.That(first.Concat(second).Sum(x => x.Actual), Is.EqualTo(15000m));
		});
	}

	[Test(Description = "Каждая команда и месяц используют собственную долю, а расходы без доли проекта остаются у команды.")]
	public void UsesSeparateSharesByTeamAndMonth() {
		AllocationCost[] costs = [
			new(1, November, 1, "Лицензии", 10000m),
			new(1, December, 1, "Лицензии", 10000m),
			new(1, December.AddMonths(1), 1, "Лицензии", 10000m),
			new(2, November, 1, "Лицензии", 10000m)
		];
		var shares = new Dictionary<(int, DateTime), (int, int)> {
			[(1, November)] = (70, 100),
			[(1, December)] = (30, 100),
			[(2, November)] = (10, 100)
		};

		var rows = AllocateExpenses(costs, shares, Divisions);

		Assert.That(rows.Select(x => (x.Month, x.Division, x.Share, x.Actual)), Is.EqualTo(new[] {
			(November, "Продажи", 0.1m, (decimal?)1000m),
			(November, "Разработка", 0.7m, (decimal?)7000m),
			(December, "Разработка", 0.3m, (decimal?)3000m)
		}));
	}

	[Test(Description = "Неполные начисления сохраняют известную сумму, а полностью неизвестная сумма остаётся пустой.")]
	public void KeepsKnownAmountsAndMarksMissingCosts() {
		AllocationCost[] costs = [
			new(1, November, null, "Трудозатраты внутренних проектов", 4000m),
			new(1, November, null, "Трудозатраты внутренних проектов", null),
			new(1, December, null, "Трудозатраты внутренних проектов", null)
		];
		var shares = new Dictionary<(int, DateTime), (int, int)> {
			[(1, November)] = (70, 100),
			[(1, December)] = (30, 100)
		};
		var rows = AllocateExpenses(costs, shares, Divisions);
		var report = ProfitabilityReport.Empty with { AllocatedExpenses = rows };

		Assert.Multiple(() => {
			Assert.That(rows[0].Actual, Is.EqualTo(2800m));
			Assert.That(rows[1].Actual, Is.Null);
			Assert.That(rows.All(x => x.IsPreliminary), Is.True);
			Assert.That(report.ExpenseActual, Is.EqualTo(2800m));
			Assert.That(report.IsPreliminary, Is.True);
		});
	}
}
