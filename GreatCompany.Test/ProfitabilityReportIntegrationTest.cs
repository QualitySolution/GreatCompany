using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentNHibernate.Cfg.Db;
using GreatCompany.Data.Analytics;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using NHibernate;
using NHibernate.Dialect;
using NHibernate.Driver.MySqlConnector;
using NUnit.Framework;
using QS.Testing.DB;

namespace GreatCompany.Test;

[TestFixture]
[Explicit("Для запуска требуется Docker.")]
public class ProfitabilityReportIntegrationTest : MariaDbTestContainerSqlFixtureBase {
	static readonly DateTime November = new(2026, 11, 1);
	static readonly DateTime December = November.AddMonths(1);
	static readonly DateTime January = December.AddMonths(1);
	const string InternalLabor = "Трудозатраты внутренних проектов";

	ISessionFactory sessionFactory;
	int firstProjectId;
	int secondProjectId;
	int internalProjectId;
	int teamId;
	int middleId;
	int headId;
	int anotherId;

	public override async Task OneTimeSetUp() {
		await base.OneTimeSetUp();
		var scriptPath = Path.Combine(TestContext.CurrentContext.TestDirectory, "Base", "great_company.sql");
		await PrepareDatabase(await File.ReadAllTextAsync(scriptPath));
		sessionFactory = ConfigureOneTime.BuildNhConfiguration(MySQLConfiguration.Standard.Dialect<MySQL5Dialect>()
			.Driver<MySqlConnectorDriver>().ConnectionString(GetConnectionString())).BuildSessionFactory();
		SeedReportData();
	}

	public override async Task OneTimeTearDown() {
		try {
			sessionFactory?.Dispose();
		}
		finally {
			await base.OneTimeTearDown();
		}
	}

	[Test(Description = "Отчёт объединяет план поступления и два платежа по нему, распределяет расходы команды по часам и учитывает начисление сотрудника один раз.")]
	public void BuildsProjectProfitabilityFromStoredDocuments() {
		using var session = sessionFactory.OpenSession();
		var first = ProfitabilityReport.Build(session, new(firstProjectId, null, November, December, false));
		var second = ProfitabilityReport.Build(session, new(secondProjectId, null, November, December, false));
		var internalProject = ProfitabilityReport.Build(session, new(internalProjectId, null, November, December, false));
		var company = ProfitabilityReport.Build(session, new(null, null, November, December, false));

		var income = first.Income.Single();
		var labor = first.Labor.Single();
		Assert.Multiple(() => {
			Assert.That(income.Plan, Is.EqualTo(30_000m));
			Assert.That(income.Payments.Select(x => x.Amount), Is.EqualTo(new[] { 10_000m, 20_000m }));
			Assert.That(first.AllocatedExpenses.Where(x => !x.IsAncestor).Select(x => (x.Division, x.Article, x.Share, x.Actual)),
				Is.EquivalentTo(new[] {
					("Разработка", "Лицензии", .7m, (decimal?)7700m),
					("Разработка", InternalLabor, .7m, (decimal?)2800m)
				}));
			Assert.That(second.AllocatedExpenses.Where(x => !x.IsAncestor).Sum(x => x.Actual), Is.EqualTo(4500m));
			Assert.That(first.AllocatedExpenses.Where(x => x.IsAncestor).Select(x => (x.Division, x.Article, x.Share, x.Actual)),
				Is.EquivalentTo(new[] {
					("Производство", "Лицензии", .7m, (decimal?)14_000m),
					("Головное подразделение", "Лицензии", .35m, (decimal?)35_000m),
					("Головное подразделение", InternalLabor, .35m, (decimal?)700m)
				}));
			Assert.That(second.AllocatedExpenses.Where(x => x.IsAncestor).Sum(x => x.Actual), Is.EqualTo(72_300m));
			Assert.That(labor.Minutes, Is.EqualTo(70 * 60));
			Assert.That(labor.HourlyCost, Is.EqualTo(100m));
			Assert.That(labor.Actual, Is.EqualTo(7000m));
			Assert.That(first.DirectExpenses.Single().Actual, Is.EqualTo(1000m));
			Assert.That(first.Margin, Is.EqualTo(-38_200m));
			Assert.That(internalProject.AllocatedExpenses, Is.Empty);
			Assert.That(internalProject.ExpenseActual, Is.EqualTo(7000m));
			Assert.That(company.AllocatedExpenses, Is.Empty);
			Assert.That(company.ExpenseActual, Is.EqualTo(150_000m));
		});
	}

	[Test(Description = "В отчёте за несколько месяцев доля проекта меняется помесячно, а расходы месяца без проектных часов остаются у подразделения.")]
	public void RecalculatesAllocationForEachMonth() {
		using var session = sessionFactory.OpenSession();
		var until = January.AddMonths(1);
		var project = ProfitabilityReport.Build(session, new(firstProjectId, null, November, until, false));
		var division = ProfitabilityReport.Build(session, new(null, new[] { teamId }, January, until, false));
		var head = ProfitabilityReport.Build(session, new(null, new[] { headId, middleId, teamId, anotherId }, January, until, false));

		Assert.Multiple(() => {
			Assert.That(project.AllocatedExpenses.Where(x => !x.IsAncestor).Select(x => (x.Month, x.Share)).Distinct(),
				Is.EquivalentTo(new[] { (November, .7m), (December, .3m) }));
			Assert.That(project.AllocatedExpenses.Where(x => x.IsAncestor)
				.Select(x => (x.Month, x.Division, x.Share)).Distinct(), Is.EquivalentTo(new[] {
					(November, "Производство", .7m), (November, "Головное подразделение", .35m),
					(December, "Производство", .3m), (December, "Головное подразделение", .65m)
				}));
			Assert.That(project.AllocatedExpenses.Sum(x => x.Actual), Is.EqualTo(91_000m));
			Assert.That(project.AllocatedExpenses.Any(x => x.Month == December && x.Article == InternalLabor
				&& x.IsPreliminary && x.Actual == null), Is.True);
			Assert.That(division.AllocatedExpenses.Any(x => x.IsAncestor), Is.False);
			Assert.That(division.ExpenseActual, Is.EqualTo(13_000m));
			Assert.That(head.ExpenseActual, Is.EqualTo(24_000m));
		});
	}

	[Test(Description = "Если сотрудники родительского подразделения также работают над проектом, расходы этого подразделения распределяются по общей базе часов без задвоения.")]
	public void SeparatesOwnAndInheritedPortionsOfSameDivision() {
		using var session = sessionFactory.OpenSession();
		var february = January.AddMonths(1);
		var until = february.AddMonths(1);
		var first = ProfitabilityReport.Build(session, new(firstProjectId, null, february, until, false));
		var second = ProfitabilityReport.Build(session, new(secondProjectId, null, february, until, false));
		var company = ProfitabilityReport.Build(session, new(null, null, february, until, false));

		Assert.Multiple(() => {
			Assert.That(first.AllocatedExpenses.Select(x => (x.IsAncestor, x.Share, x.Actual)),
				Is.EquivalentTo(new[] { (false, .2m, (decimal?)4000m), (true, .3m, (decimal?)6000m) }));
			Assert.That(second.AllocatedExpenses.Single().Actual, Is.EqualTo(10_000m));
			Assert.That(first.ExpenseActual + second.ExpenseActual, Is.EqualTo(company.ExpenseActual));
		});
	}

	[Test(Description = "Сводный отчёт команды получает расходы родителей по часам своей ветки, а расходы внутренних проектов учитываются по МВЗ единожды.")]
	public void AllocatesAncestorExpensesToDivisionTree() {
		using var session = sessionFactory.OpenSession();
		var team = ProfitabilityReport.Build(session, new(null, new[] { teamId }, November, December, false));
		var middle = ProfitabilityReport.Build(session, new(null, new[] { middleId, teamId }, November, December, false));
		var another = ProfitabilityReport.Build(session, new(null, new[] { anotherId }, November, December, false));
		var head = ProfitabilityReport.Build(session, new(null, new[] { headId, middleId, teamId, anotherId }, November, December, false));
		var company = ProfitabilityReport.Build(session, new(null, null, November, December, false));

		Assert.Multiple(() => {
			Assert.That(team.AllocatedExpenses.Where(x => x.IsAncestor).Select(x => (x.Division, x.Article, x.Share, x.Actual)),
				Is.EquivalentTo(new[] {
					("Производство", "Лицензии", 1m, (decimal?)20_000m),
					("Головное подразделение", "Лицензии", .5m, (decimal?)50_000m),
					("Головное подразделение", InternalLabor, .5m, (decimal?)1000m)
				}));
			Assert.That(team.AllocatedExpenses.Where(x => !x.IsAncestor).Sum(x => x.Actual), Is.EqualTo(7000m));
			Assert.That(team.ExpenseActual, Is.EqualTo(96_000m));
			Assert.That(middle.ExpenseActual, Is.EqualTo(team.ExpenseActual));
			Assert.That(another.ExpenseActual, Is.EqualTo(54_000m));
			Assert.That(head.AllocatedExpenses.Any(x => x.IsAncestor), Is.False);
			Assert.That(head.ExpenseActual, Is.EqualTo(company.ExpenseActual));
			Assert.That(middle.ExpenseActual + another.ExpenseActual, Is.EqualTo(company.ExpenseActual));
		});
	}

	void SeedReportData() {
		using var session = sessionFactory.OpenSession();
		using var transaction = session.BeginTransaction();
		var head = new Division { Name = "Головное подразделение" };
		var middle = new Division { Name = "Производство", ParentDivision = head };
		var team = new Division { Name = "Разработка", ParentDivision = middle };
		var another = new Division { Name = "Продажи", ParentDivision = head };
		var first = new Project { Name = "Проект А", Division = team };
		var second = new Project { Name = "Проект Б", Division = another };
		var internalProject = new Project {
			Name = "Внутренний проект", Division = another, Kind = ProjectKind.Internal, CostAllocationDivision = team
		};
		var headInternalProject = new Project {
			Name = "Внутренний проект руководства", Division = team, Kind = ProjectKind.Internal, CostAllocationDivision = head
		};
		var employee = new Employee { FirstName = "Иван", LastName = "Петров", Division = team, PayrollMode = PayrollCalculationMode.FixedSalary };
		var withoutAccrual = new Employee { FirstName = "Пётр", LastName = "Иванов", Division = another, PayrollMode = PayrollCalculationMode.FixedSalary };
		var manager = new Employee { FirstName = "Анна", LastName = "Сидорова", Division = head, PayrollMode = PayrollCalculationMode.FixedSalary };
		var account = new Account { Name = "Счёт", TaxRegime = TaxRegime.Vat };
		var expenseArticle = new ExpenseArticle { Name = "Лицензии" };
		var incomeArticle = new IncomeArticle { Name = "Абонентская плата" };
		foreach(var item in new object[] { head, middle, team, another, first, second, internalProject, headInternalProject, employee, withoutAccrual, manager,
			account, expenseArticle, incomeArticle })
			session.Save(item);

		var accrual = new PayrollAccrual { Employee = employee, Month = November, Salary = 18_000m };
		accrual.Lines.Add(new PayrollAccrualLine { PayrollAccrual = accrual, Amount = 18_000m, Description = "Оклад" });
		session.Save(accrual);
		AddExpense(November, team, null, 5000m);
		AddExpense(November, team, null, 3020m, vat: 20m);
		AddExpense(November, another, internalProject, 3000m);
		AddExpense(November, team, first, 1000m);
		AddExpense(November, head, null, 90_000m);
		AddExpense(November, middle, null, 20_000m);
		AddExpense(November, team, headInternalProject, 10_000m);
		AddExpense(November, team, null, 18_000m, payroll: accrual);
		AddExpense(December, team, null, 10_000m);
		AddExpense(December, middle, null, 6000m);
		AddExpense(December, head, null, 40_000m);
		AddExpense(January, team, null, 12_000m);
		AddExpense(January, another, internalProject, 1000m);
		AddExpense(January, head, null, 11_000m);
		AddTime(November, employee, first, 70);
		AddTime(November, employee, second, 30);
		AddTime(November, employee, internalProject, 40);
		AddTime(November, employee, headInternalProject, 20);
		AddTime(November, employee, null, 20);
		AddTime(November, withoutAccrual, second, 100);
		AddTime(December, employee, first, 30);
		AddTime(December, employee, second, 70);
		AddTime(December, withoutAccrual, internalProject, 1);
		AddTime(December, withoutAccrual, first, 100);
		var february = January.AddMonths(1);
		AddExpense(february, head, null, 20_000m);
		AddTime(february, manager, first, 20);
		AddTime(february, employee, first, 30);
		AddTime(february, employee, second, 50);

		var plan = new PlannedIncome {
			Date = November, Account = account, Division = team, Project = first, IncomeArticle = incomeArticle,
			Cost = 30_000m, Purpose = "Абонентская плата за ноябрь"
		};
		session.Save(plan);
		AddPayment(November.AddDays(10), 10_000m);
		AddPayment(December.AddDays(10), 20_000m);
		transaction.Commit();
		firstProjectId = first.Id;
		secondProjectId = second.Id;
		internalProjectId = internalProject.Id;
		teamId = team.Id;
		middleId = middle.Id;
		headId = head.Id;
		anotherId = another.Id;

		void AddExpense(DateTime date, Division division, Project project, decimal amount, decimal vat = 0m, PayrollAccrual payroll = null) =>
			session.Save(new ActualExpense {
				Date = date, Project = project, Division = division, Account = account, ExpenseArticle = expenseArticle,
				Cost = amount, Vat = vat, Purpose = "Расход", PayrollAccrual = payroll
			});

		void AddTime(DateTime date, Employee person, Project project, int hours) =>
			session.Save(new TimesheetEntry {
				Date = date, Employee = person, Project = project, Minutes = hours * 60, Source = TimesheetTimeSource.Worklogs
			});

		void AddPayment(DateTime date, decimal amount) =>
			session.Save(new ActualIncome {
				Date = date, Account = account, Division = team, Project = first, IncomeArticle = incomeArticle,
				Cost = amount, Purpose = plan.Purpose, PlannedIncome = plan
			});
	}
}
