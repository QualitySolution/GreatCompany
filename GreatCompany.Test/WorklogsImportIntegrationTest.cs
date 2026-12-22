using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FluentNHibernate.Cfg.Db;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using GreatCompany.Integrations.Personnel;
using NHibernate;
using NHibernate.Dialect;
using NHibernate.Driver.MySqlConnector;
using NHibernate.Linq;
using NUnit.Framework;
using QS.DomainModel.UoW;
using QS.Project.DB;
using QS.Testing.DB;
using QS.Worklogs;
using Project = GreatCompany.Data.Models.Project;

namespace GreatCompany.Test;

[TestFixture]
[Explicit("Для запуска требуется Docker.")]
public class WorklogsImportIntegrationTest : MariaDbTestContainerSqlFixtureBase {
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
		}
		finally {
			await base.OneTimeTearDown();
		}
	}

	[Test(Description = "Импорт сохраняет часы без привязки и часы удалённого проекта, а после настройки привязок заменяет их проектными часами, сохраняя ручной итог.")]
	public void ImportsUnmappedHoursAndReplacesThemAfterMapping() {
		var factory = new NotTrackedUnitOfWorkFactory(new DefaultSessionProvider(sessionFactory));
		var month = new DateTime(2026, 12, 1);
		var division = new Division { Name = "Разработка" };
		var employee = new Employee {
			FirstName = "Иван", LastName = "Петров", Division = division,
			TimeTrackingUserId = 1, PayrollMode = PayrollCalculationMode.FixedSalary
		};
		var project = new Project { Name = "Поддержка", Division = division };
		using(var uow = factory.Create()) {
			uow.Save(division);
			uow.Save(employee);
			uow.Save(project);
			uow.Save(new TimesheetEntry { Employee = employee, Date = month, Minutes = 420, Source = TimesheetTimeSource.Manual });
			uow.Commit();
		}

		var response = new GetWorklogsResponse {
			Month = "2026-12",
			Users = { new UserWorklogs {
				Id = 1,
				Entries = {
					new Worklog { Date = "2026-12-01", ProjectId = (uint)project.Id, Minutes = 120 },
					new Worklog { Date = "2026-12-01", Minutes = 60 },
					new Worklog { Date = "2026-12-01", ProjectId = (uint)(project.Id + 1000), Minutes = 90 }
				}
			} }
		};
		var import = new WorklogsImport(null, factory);
		var first = import.ReplaceMonth(month, employee.Id, response);
		using(var session = sessionFactory.OpenSession()) {
			var entries = session.Query<TimesheetEntry>().Where(x => x.Employee.Id == employee.Id).ToList();
			Assert.Multiple(() => {
				Assert.That(first.Error, Is.Null);
				Assert.That(first.HasUnmappedHours, Is.True);
				Assert.That(entries.Count, Is.EqualTo(4));
				Assert.That(entries.Where(x => x.Source == TimesheetTimeSource.Worklogs && x.Project == null).Sum(x => x.Minutes), Is.EqualTo(150));
			});
		}

		foreach(var entry in response.Users[0].Entries)
			entry.ProjectId = (uint)project.Id;
		var second = import.ReplaceMonth(month, employee.Id, response);
		using(var session = sessionFactory.OpenSession()) {
			var entries = session.Query<TimesheetEntry>().Where(x => x.Employee.Id == employee.Id).ToList();
			Assert.Multiple(() => {
				Assert.That(second.Error, Is.Null);
				Assert.That(second.HasUnmappedHours, Is.False);
				Assert.That(entries.Count, Is.EqualTo(4));
				Assert.That(entries.Single(x => x.Source == TimesheetTimeSource.Manual).Minutes, Is.EqualTo(420));
				Assert.That(entries.Where(x => x.Source == TimesheetTimeSource.Worklogs && x.Project?.Id == project.Id).Sum(x => x.Minutes),
					Is.EqualTo(270));
			});
		}
	}
}
