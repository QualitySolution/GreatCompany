using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentNHibernate.Cfg.Db;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Data.Planning;
using NHibernate;
using NHibernate.Dialect;
using NHibernate.Driver.MySqlConnector;
using NUnit.Framework;
using QS.Testing.DB;

namespace GreatCompany.Test;

[TestFixture]
[Explicit("Для запуска требуется Docker.")]
public class LaborPlanningIntegrationTest : MariaDbTestContainerSqlFixtureBase {
	ISessionFactory sessionFactory;

	public override async Task OneTimeSetUp() {
		await base.OneTimeSetUp();
		var scriptPath = Path.Combine(TestContext.CurrentContext.TestDirectory, "Base", "great_company.sql");
		await PrepareDatabase(await File.ReadAllTextAsync(scriptPath));
		sessionFactory = ConfigureOneTime.BuildNhConfiguration(MySQLConfiguration.Standard.Dialect<MySQL5Dialect>()
			.Driver<MySqlConnectorDriver>().ConnectionString(GetConnectionString())).BuildSessionFactory();
	}

	public override async Task OneTimeTearDown() {
		try {
			sessionFactory?.Dispose();
		} finally {
			await base.OneTimeTearDown();
		}
	}

	[Test(Description = "План распределяет рабочую норму по проектным часам трёх предыдущих месяцев, исключает архивные проекты и сотрудников, сохраняет пустые планы и ручные изменения при повторном заполнении.")]
	public void FillsAndEditsMonthlyLaborPlans() {
		var month = new DateTime(2027, 1, 1);
		var division = new Division { Name = "Разработка" };
		var other = new Division { Name = "Продажи" };
		var first = new Project { Name = "Поддержка", Division = division };
		var second = new Project { Name = "Внутренний проект", Division = other, Kind = ProjectKind.Internal, CostAllocationDivision = division };
		var archived = new Project { Name = "Завершённый проект", Division = division, IsArchived = true };
		var employee = new Employee { FirstName = "Иван", LastName = "Петров", Division = division, PayrollMode = PayrollCalculationMode.FixedSalary };
		var newcomer = new Employee { FirstName = "Пётр", LastName = "Иванов", Division = division, PayrollMode = PayrollCalculationMode.FixedSalary };
		var former = new Employee { FirstName = "Анна", LastName = "Иванова", Division = division, PayrollMode = PayrollCalculationMode.FixedSalary, IsArchived = true };
		var otherEmployee = new Employee { FirstName = "Олег", LastName = "Смирнов", Division = other, PayrollMode = PayrollCalculationMode.FixedSalary };
		using(var session = sessionFactory.OpenSession())
		using(var transaction = session.BeginTransaction()) {
			foreach(var entity in new object[] { division, other, first, second, archived, employee, newcomer, former, otherEmployee })
				session.Save(entity);
			session.Save(new TimesheetCalendarDay { Date = month, DayType = CalendarDayType.Holiday });
			AddHours(month.AddMonths(-3), first, 120);
			AddHours(month.AddMonths(-2), second, 180);
			AddHours(month.AddDays(-1), second, 120);
			AddHours(month.AddMonths(-4), first, 4000);
			AddHours(month, first, 4000);
			AddHours(month.AddDays(-1), archived, 600);
			AddHours(month.AddDays(-1), null, 600);
			transaction.Commit();

			void AddHours(DateTime date, Project project, int minutes) => session.Save(new TimesheetEntry {
				Employee = employee, Project = project, Date = date, Minutes = minutes, Source = TimesheetTimeSource.Worklogs
			});
		}

		using(var session = sessionFactory.OpenSession())
		using(var transaction = session.BeginTransaction()) {
			Assert.That(LaborPlanning.Fill(session, month, new[] { division.Id }), Is.EqualTo(2));
			transaction.Commit();
		}
		using(var session = sessionFactory.OpenSession()) {
			var plans = session.Query<LaborPlan>().Where(x => x.Month == month).ToList();
			var lines = session.Query<LaborPlanLine>().ToList();
			Assert.Multiple(() => {
				Assert.That(plans.Select(x => x.Employee.Id), Is.EquivalentTo(new[] { employee.Id, newcomer.Id }));
				Assert.That(lines.Select(x => (x.Project.Id, x.Minutes)), Is.EquivalentTo(new[] {
					(first.Id, 2743), (second.Id, 6857)
				}));
				Assert.That(lines.All(x => x.LaborPlan.Employee.Id == employee.Id), Is.True);
				Assert.That(lines.Sum(x => x.Minutes), Is.EqualTo(9600));
			});
		}
		using(var session = sessionFactory.OpenSession())
		using(var transaction = session.BeginTransaction()) {
			Assert.That(LaborPlanning.SaveHours(session, month, employee.Id, first.Id, 5000), Is.Null);
			Assert.That(LaborPlanning.SaveHours(session, month, employee.Id, second.Id, 0), Is.Null);
			Assert.That(LaborPlanning.SaveHours(session, month, newcomer.Id, first.Id, 600), Is.Null);
			Assert.That(LaborPlanning.Fill(session, month, new[] { division.Id }), Is.Zero);
			transaction.Commit();
		}
		using(var session = sessionFactory.OpenSession()) {
			var lines = session.Query<LaborPlanLine>().ToList();
			Assert.That(lines.Select(x => (x.LaborPlan.Employee.Id, x.Project.Id, x.Minutes)), Is.EquivalentTo(new[] {
				(employee.Id, first.Id, 5000), (newcomer.Id, first.Id, 600)
			}));
			Assert.That(session.Query<TimesheetEntry>().Count(), Is.EqualTo(7));
		}
	}
}
