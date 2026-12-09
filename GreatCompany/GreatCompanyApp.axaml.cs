using Autofac;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using QS.Dialog;
using QS.ErrorReporting;
using QS.Launcher.AppRunner;
using QS.Project.DB;
using NLog;

namespace GreatCompany;

public partial class GreatCompanyApp : Application {
	private static readonly Logger logger = LogManager.GetCurrentClassLogger();
	private readonly IServiceProvider? startupServices;
	private readonly CrashReporting? crashReporting;
	private readonly string? connectionString;
	private readonly string? login;
	private readonly string? sessionId;
	private readonly string? baseTitle;
	private ILifetimeScope? mainContainer;
	private bool isShuttingDown;

	public GreatCompanyApp() : this(null, null, null, null, null, null) {
	}

	public GreatCompanyApp(IServiceProvider? startupServices, CrashReporting? crashReporting,
		string? connectionString, string? login, string? sessionId, string? baseTitle) {
		this.startupServices = startupServices;
		this.crashReporting = crashReporting;
		this.connectionString = connectionString;
		this.login = login;
		this.sessionId = sessionId;
		this.baseTitle = baseTitle;
	}

	public override void Initialize() {
		AvaloniaXamlLoader.Load(this);
	}

	public override void OnFrameworkInitializationCompleted() {
		if(Design.IsDesignMode) {
			base.OnFrameworkInitializationCompleted();
			return;
		}

		var errorHandling = startupServices!.GetRequiredService<IErrorHandlingService>();
		DispatcherExceptionHandler.Install(errorHandling);
		RxAppExceptionHandler.Install(errorHandling);
		TaskScheduler.UnobservedTaskException += (_, e) => {
			Dispatcher.UIThread.Post(() => RxAppExceptionHandler.Handler.OnNext(e.Exception));
			e.SetObserved();
		};

		if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
			desktop.Exit += (_, _) => DisposeApplicationServices();

			if(string.IsNullOrEmpty(connectionString))
				ShowLauncher(desktop);
			else
				Dispatcher.UIThread.Post(() => {
					var mainWindow = CreateMainWindow(connectionString, login, sessionId, baseTitle);
					SetupMainWindowLifetime(desktop, mainWindow);
					desktop.MainWindow = mainWindow;
					mainWindow.Show();
				});
		}

		base.OnFrameworkInitializationCompleted();
	}

	private void ShowLauncher(IClassicDesktopStyleApplicationLifetime desktop) {
		desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

		var services = startupServices ?? throw new InvalidOperationException("Сервисы лончера не переданы.");
		var launcherWindow = services.GetRequiredService<QS.Launcher.Views.MainWindow>();
		var runner = services.GetRequiredService<InProcessRunner>();

		runner.OnLogin = response => Dispatcher.UIThread.Post(() => {
			var mainWindow = CreateMainWindow(
				response.ConnectionString,
				response.Login,
				response.Parameters.GetValueOrDefault("SessionId"),
				response.Parameters.GetValueOrDefault("BaseTitle"),
				runner.Progress);

			SetupMainWindowLifetime(desktop, mainWindow);
			desktop.MainWindow = mainWindow;
			mainWindow.Show();
			launcherWindow.Close();
		});

		// главного окна нет - вход не состоялся или окно не создалось, работать дальше нечему
		launcherWindow.Closed += (_, _) => {
			if(desktop.MainWindow == launcherWindow)
				ShutdownApplication(desktop);
		};

		desktop.MainWindow = launcherWindow;
		launcherWindow.Show();
	}

	private MainWindow CreateMainWindow(string? connString, string? userLogin, string? userSessionId, string? userBaseTitle,
		IProgressBarDisplayable? progressBar = null) {
		if(string.IsNullOrWhiteSpace(connString))
			throw new InvalidOperationException("Строка подключения не установлена.");

		if(string.IsNullOrWhiteSpace(userLogin))
			throw new InvalidOperationException("Логин пользователя не передан.");

		// Сборка контейнера и окна идёт в потоке интерфейса, поэтому показываем пользователю шаги
		// и каждый раз даём окну перерисоваться
		var progress = progressBar == null
			? null
			: new ProgressPerformanceHelper(progressBar, 6, "Регистрация служб", logger, showProgressText: true);

		var settings = new DatabaseConnectionSettings(new MySqlConnectionStringBuilder(connString));
		mainContainer?.Dispose();
		mainContainer = CompositionRoot.BuildContainer(
			settings, userLogin, userSessionId ?? string.Empty, progress);

		progress?.CheckPoint("Настройка обработки ошибок");
		var errorHandling = mainContainer.Resolve<IErrorHandlingService>();
		DispatcherExceptionHandler.Install(errorHandling);
		RxAppExceptionHandler.Install(errorHandling);
		if(crashReporting != null) {
			crashReporting.Reporter = mainContainer.Resolve<IErrorReporter>();
			crashReporting.Settings = mainContainer.Resolve<IErrorReportingSettings>();
		}

		DataTemplates.Add(mainContainer.Resolve<QS.Navigation.IAvaloniaViewResolver>());

		progress?.CheckPoint("Создание главного окна");
		// параметры окна передаём только по имени, три строки подряд Autofac по типу не различит
		var window = mainContainer.Resolve<MainWindow>(
			new NamedParameter("login", userLogin),
			new NamedParameter("sessionId", userSessionId),
			new NamedParameter("baseTitle", userBaseTitle));
		progress?.End("Открытие окна");
		return window;
	}

	private void SetupMainWindowLifetime(IClassicDesktopStyleApplicationLifetime desktop, MainWindow mainWindow) {
		mainWindow.Closed += (_, _) => ShutdownApplication(desktop);
	}

	private void ShutdownApplication(IClassicDesktopStyleApplicationLifetime desktop) {
		if(isShuttingDown)
			return;

		isShuttingDown = true;
		DisposeApplicationServices();
		desktop.Shutdown();
	}

	// сервисы лончера освобождает Program, он их и создал
	private void DisposeApplicationServices() {
		mainContainer?.Dispose();
		mainContainer = null;
	}
}
