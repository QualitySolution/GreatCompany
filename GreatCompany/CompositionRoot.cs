using Autofac;
using MySqlConnector;
using QS.BaseParameters;
using Autofac.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using NHibernate.Tool.hbm2ddl;
using QS.Dialog;
using QS.Project;
using QS.Project.DB;
using QS.ViewModels.Resolve;

namespace GreatCompany;

internal static class CompositionRoot {
	public static ILifetimeScope BuildContainer(IDatabaseConnectionSettings settings, string login, string sessionId,
		ProgressPerformanceHelper? progress = null) {
		var builder = new ContainerBuilder()
			.AddApplicationInfo()
			.AddAvaloniaNavigation()
			.AddDeletion()
			.AddErrorReporting(withDatabase: true)
			.AddValidation()
			.AddViewModels();

		builder.Register(c => new AutofacViewModelResolver(c.Resolve<ILifetimeScope>()))
			.As<IViewModelResolver>().SingleInstance();

		builder.Register(c => new MySqlConnectionFactory(c.Resolve<MySqlConnectionStringBuilder>().ConnectionString))
			.As<IConnectionFactory>().SingleInstance();
		builder.Register(c => new ParametersService(c.Resolve<IConnectionFactory>().OpenConnection))
			.AsSelf().SingleInstance();

		var services = new ServiceCollection();
		services.AddDatabaseSettings(settings);
		services.AddClassConfig(login, sessionId);
		services.AddGuiClasses();
		services.AddInteractive();
		builder.Populate(services);

		var container = builder.Build();

		// Эти синглтоны самые долгие при запуске, создаём их здесь отдельными шагами ради прогресса
		progress?.CheckPoint("Загрузка маппинга базы данных");
		container.Resolve<NHibernate.Cfg.Configuration>();
		progress?.CheckPoint("Подключение к базе данных");
		container.Resolve<NHibernate.ISessionFactory>();
		progress?.CheckPoint("Проверка схемы базы данных");
		ValidateSchemaInDebug(container);
		return container;
	}

	private static void ValidateSchemaInDebug(ILifetimeScope container) {
#if DEBUG
		var configuration = container.Resolve<NHibernate.Cfg.Configuration>();

		try {
			new SchemaValidator(configuration).Validate();
		}
		catch(NHibernate.SchemaValidationException ex) {
			throw new InvalidOperationException(
				"Схема базы не совпадает с маппингом:\n" +
				String.Join("\n", ex.ValidationErrors), ex);
		}
#endif
	}
}
