using GreatCompany.Data.Models;
using GreatCompany.Integrations.Personnel;
using GreatCompany.Journal.ViewModels.Reference;
using GreatCompany.ViewModels.Reference;
using QS.Dialog;
using QS.DomainModel.UoW;
using QS.Journal;
using QS.Journal.Actions;
using QS.Navigation;
using QS.Permissions;
using QS.Project.Domain;
using QS.Project.Journal.DataLoader;

namespace GreatCompany.Journal.ViewModels.Personnel;

public record WorklogsProjectJournalNode(string Code, string Name, uint? ProjectId, string? ProjectName) {
	public string Mapping => ProjectName ?? (ProjectId.HasValue ? "Проект отсутствует" : "Не привязан");
}

public class WorklogsProjectJournalViewModel : JournalViewModelBase<WorklogsProjectJournalNode>, IDisposable {
	readonly WorklogsImport worklogs;
	readonly IUnitOfWorkFactory uowFactory;
	readonly IInteractiveService interactive;

	public WorklogsProjectJournalViewModel(INavigationManager navigation, WorklogsImport worklogs,
		IUnitOfWorkFactory uowFactory, IInteractiveService interactive, ICurrentPermissionService? permissions = null) : base(navigation) {
		this.worklogs = worklogs;
		this.uowFactory = uowFactory;
		this.interactive = interactive;
		Title = "Привязки проектов Worklogs";
		DataLoader = new AnyDataLoader<WorklogsProjectJournalNode>(LoadProjects);
		IsFilterShow = false;
		var actions = CreateButtonActionsViewModel();
		actions.AddAction("Создать проект", selected => RunAction(selected, CreateProject),
			selected => CanUseSelection(selected) && (permissions?.ValidateEntityPermission(typeof(Project)).CanCreate ?? true));
		var bindAction = new JournalAction<WorklogsProjectJournalNode>(
			selected => selected.Count == 1 && selected[0].ProjectId.HasValue ? "Перепривязать проект" : "Привязать проект",
			selected => RunAction(selected, ChooseProject),
			selected => CanUseSelection(selected) && (permissions?.ValidateEntityPermission(typeof(Project)).CanRead ?? true));
		actions.AddAction(bindAction);
		actions.DoubleClickAction = bindAction;
		actions.AddAction("Удалить привязку", selected => RunAction(selected, RemoveMapping),
			selected => CanUseSelection(selected) && selected[0].ProjectId.HasValue);
		actions.AddRightAction("Обновить", _ => Refresh(), _ => !IsBusy, hotkeys: "F5");
		PropertyChanged += (_, args) => {
			if(args.PropertyName == nameof(IsBusy))
				actions.OnSelectionChanged(actions.GetSelectedNodes().Cast<object>().ToArray());
		};
	}

	public bool MappingsChanged { get; private set; }

	IList<WorklogsProjectJournalNode> LoadProjects(CancellationToken cancellationToken) {
		var (error, sourceProjects) = worklogs.GetProjects(cancellationToken);
		if(error != null) {
			interactive.ShowMessage(ImportanceLevel.Warning, error, Title);
			return [];
		}
		var ids = sourceProjects.Where(x => x.HasProjectId && x.ProjectId is > 0 and <= int.MaxValue)
			.Select(x => (int)x.ProjectId).Distinct().ToArray();
		using var uow = uowFactory.Create();
		var projects = uow.Session.Query<Project>().Where(x => ids.Contains(x.Id))
			.ToDictionary(x => (uint)x.Id, x => x.Name);
		var terms = Search.SearchValues ?? [];
		return sourceProjects.Select(x => new WorklogsProjectJournalNode(x.Code, x.Name,
				x.HasProjectId ? x.ProjectId : null, projects.GetValueOrDefault(x.ProjectId)))
			.Where(x => terms.All(term => x.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)
				|| x.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
				|| x.Mapping.Contains(term, StringComparison.CurrentCultureIgnoreCase)
				|| (x.ProjectId?.ToString().Contains(term, StringComparison.Ordinal) ?? false)))
			.OrderBy(x => x.ProjectName != null).ThenBy(x => x.Name).ThenBy(x => x.Code).ToList();
	}

	bool CanUseSelection(IList<WorklogsProjectJournalNode> selected) => !IsBusy && !DataLoader.LoadInProgress && selected.Count == 1;

	async void RunAction(IList<WorklogsProjectJournalNode> selected, Func<WorklogsProjectJournalNode, Task> action) {
		if(!CanUseSelection(selected))
			return;

		try {
			using(BeginBusyOperation("Изменение привязки проекта"))
				await action(selected[0]);
		}
		catch(Exception ex) {
			RxAppExceptionHandler.Handler.OnNext(ex);
		}
	}

	async Task CreateProject(WorklogsProjectJournalNode node) {
		var page = NavigationManager.OpenViewModel<ProjectViewModel, IEntityUoWBuilder>(
			this, EntityUoWBuilder.ForCreate(), OpenPageOptions.AsSlave, viewModel => viewModel.Entity.Name = node.Name);
		if(page == null)
			return;

		await WaitForClose(page);
		if(page.ViewModel.Entity.Id > 0)
			await UpdateMapping(node, page.ViewModel.Entity.Id);
	}

	async Task ChooseProject(WorklogsProjectJournalNode node) {
		var page = NavigationManager.OpenViewModel<ProjectJournalViewModel>(this, OpenPageOptions.AsSlave);
		if(page == null)
			return;

		page.ViewModel.SelectionMode = QS.Project.Journal.JournalSelectionMode.Single;
		int? projectId = null;
		page.ViewModel.OnSelectResult += (_, args) => projectId = ((ProjectJournalNode)args.SelectedObjects[0]).Id;
		await WaitForClose(page);
		if(projectId.HasValue)
			await UpdateMapping(node, projectId);
	}

	async Task RemoveMapping(WorklogsProjectJournalNode node) {
		if(interactive.Question($"Удалить привязку проекта «{node.Name}»?", Title))
			await UpdateMapping(node, null);
	}

	async Task UpdateMapping(WorklogsProjectJournalNode node, int? projectId) {
		if(projectId is int id) {
			using var uow = uowFactory.Create();
			if(uow.GetById<Project>(id) == null) {
				interactive.ShowMessage(ImportanceLevel.Warning, "Выбранный проект отсутствует в базе. Выберите другой проект.", Title);
				return;
			}
		}

		var error = await worklogs.SetProjectMapping(node.Code, projectId);
		if(error != null) {
			interactive.ShowMessage(ImportanceLevel.Warning, error, Title);
			return;
		}
		MappingsChanged = true;
		// В AnyDataLoader вызов Refresh во время загрузки не запускает новую загрузку.
		if(DataLoader.LoadInProgress) {
			var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			void OnLoadingStateChanged(object? sender, LoadingStateChangedEventArgs args) {
				if(args.LoadingState == LoadingState.Idle)
					completion.TrySetResult();
			}
			DataLoader.LoadingStateChanged += OnLoadingStateChanged;
			try {
				if(DataLoader.LoadInProgress)
					await completion.Task;
			}
			finally {
				DataLoader.LoadingStateChanged -= OnLoadingStateChanged;
			}
		}
		Refresh();
	}

	static Task WaitForClose(IPage page) {
		var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		page.PageClosed += (_, _) => completion.TrySetResult();
		return completion.Task;
	}

	public void Dispose() => DataLoader.CancelLoading();
}
