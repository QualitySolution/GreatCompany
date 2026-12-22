using System.Globalization;
using System.Net.Http;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using Grpc.Core;
using Grpc.Net.Client;
using QS.BaseParameters;
using QS.DomainModel.UoW;
using QS.Worklogs;
using Project = GreatCompany.Data.Models.Project;

namespace GreatCompany.Integrations.Personnel;

public sealed class WorklogsImport(ParametersService parameters, IUnitOfWorkFactory uowFactory) {
	public async Task<(string? Error, int UnlinkedUsers, bool HasUnmappedHours)> Import(DateTime month, int? employeeId) {
		var (address, token, error) = ReadConnection();
		if(error != null)
			return (error, 0, false);

		var request = new GetWorklogsRequest { Month = month.ToString("yyyy-MM", CultureInfo.InvariantCulture) };
		if(employeeId is int id) {
			using var uow = uowFactory.Create();
			var userId = uow.Session.Get<Employee>(id)?.TimeTrackingUserId;
			if(userId is null or 0)
				return ("У выбранного сотрудника не задан ID в системе учёта трудозатрат.", 0, false);
			request.UserIds.Add(userId.Value);
		}

		using var channel = OpenChannel(address!);
		using var call = new Worklogs.WorklogsClient(channel).GetWorklogsAsync(request,
			Authorization(token!), deadline: DateTime.UtcNow.AddSeconds(30));
		var response = await call.ResponseAsync;
		if(response.Month != request.Month || (request.UserIds.Count > 0 && (response.Users.Count != 1 || response.Users[0].Id != request.UserIds[0])))
			return ("Worklogs вернул ответ за другой месяц или для другого сотрудника.", 0, false);

		return ReplaceMonth(month, employeeId, response);
	}

	public (string? Error, IReadOnlyList<QS.Worklogs.Project> Projects) GetProjects(CancellationToken cancellationToken) {
		var (address, token, error) = ReadConnection();
		if(error != null)
			return (error, []);

		using var channel = OpenChannel(address!);
		var response = new Worklogs.WorklogsClient(channel).GetProjects(new GetProjectsRequest(),
			Authorization(token!), deadline: DateTime.UtcNow.AddSeconds(30), cancellationToken: cancellationToken);
		return (null, response.Projects.ToArray());
	}

	public async Task<string?> SetProjectMapping(string code, int? projectId) {
		if(projectId is <= 0)
			throw new ArgumentOutOfRangeException(nameof(projectId));

		var (address, token, error) = ReadConnection();
		if(error != null)
			return error;

		var request = new SetProjectMappingRequest {
			ProjectCode = code, ProjectId = (uint)(projectId ?? 0)
		};
		using var channel = OpenChannel(address!);
		using var call = new Worklogs.WorklogsClient(channel).SetProjectMappingAsync(request,
			Authorization(token!), deadline: DateTime.UtcNow.AddSeconds(30));
		await call.ResponseAsync;
		return null;
	}

	public async Task<IReadOnlyList<(string Description, decimal Amount)>> GetAccruals(
		DateTime month, uint userId, CancellationToken cancellationToken) {
		var (address, token, error) = ReadConnection();
		if(error != null)
			throw new InvalidOperationException(error);

		var request = new GetAccrualsRequest {
			Month = month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
			UserIds = { userId }
		};
		using var channel = OpenChannel(address!);
		using var call = new Accruals.AccrualsClient(channel).GetAccrualsAsync(request, Authorization(token!),
			deadline: DateTime.UtcNow.AddSeconds(30), cancellationToken: cancellationToken);
		var response = await call.ResponseAsync;
		if(response.Users.Count != 1 || response.Users[0].Id != userId)
			throw new InvalidDataException("Worklogs вернул начисления для другого сотрудника.");

		return response.Users[0].Entries.Select(entry => {
			if(string.IsNullOrWhiteSpace(entry.Description) || entry.Description.Length > PayrollAccrualLine.DescriptionMaxLength)
				throw new InvalidDataException("Worklogs вернул некорректное описание начисления.");
			return (entry.Description, entry.AmountMinor / 100m);
		}).ToArray();
	}

	(Uri? Address, string? Token, string? Error) ReadConnection() {
		lock(parameters) {
			parameters.ReloadParameters();
			var token = parameters.All.GetValueOrDefault("WorklogsApiToken");
			if(string.IsNullOrWhiteSpace(token))
				return (null, null, "Укажите токен в параметре базы WorklogsApiToken.");
			if(!Uri.TryCreate(parameters.All.GetValueOrDefault("WorklogsApiUrl"), UriKind.Absolute, out var address)
				|| address.Scheme != Uri.UriSchemeHttps)
				return (null, null, "Укажите HTTPS-адрес в параметре базы WorklogsApiUrl.");
			return (address, token.Trim(), null);
		}
	}

	static GrpcChannel OpenChannel(Uri address) => GrpcChannel.ForAddress(address, new GrpcChannelOptions {
		HttpHandler = new HttpClientHandler(), DisposeHttpClient = true, ThrowOperationCanceledOnCancellation = true
	});

	static Metadata Authorization(string token) => new() { { "authorization", $"Bearer {token}" } };

	internal (string? Error, int UnlinkedUsers, bool HasUnmappedHours) ReplaceMonth(DateTime month, int? employeeId, GetWorklogsResponse response) {
		var end = month.AddMonths(1);
		using var uow = uowFactory.Create();
		var session = uow.Session;
		using var transaction = session.BeginTransaction();
		var query = session.QueryOver<Employee>().Where(e => e.TimeTrackingUserId != null);
		if(employeeId is int id)
			query.Where(e => e.Id == id);
		var employees = query.OrderBy(e => e.Id).Asc.Lock().Upgrade.List().ToDictionary(e => e.TimeTrackingUserId!.Value);
		if(employeeId.HasValue && (employees.Count != 1 || !employees.ContainsKey(response.Users[0].Id)))
			return ("ID сотрудника изменился. Обновите трудозатраты ещё раз.", 0, false);

		var entries = new List<TimesheetEntry>();
		var unlinkedUsers = 0;
		foreach(var user in response.Users) {
			if(!employees.TryGetValue(user.Id, out var employee)) {
				unlinkedUsers++;
				continue;
			}

			foreach(var worklog in user.Entries) {
				if(!DateTime.TryParseExact(worklog.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
					|| date < month || date >= end || worklog.Minutes > int.MaxValue)
					return ("Worklogs вернул некорректную дату или количество минут.", 0, false);

				var project = worklog.HasProjectId && worklog.ProjectId is > 0 and <= int.MaxValue
					? session.Get<Project>((int)worklog.ProjectId) : null;

				entries.Add(new TimesheetEntry {
					Employee = employee, Date = date, Source = TimesheetTimeSource.Worklogs, Project = project, Minutes = (int)worklog.Minutes
				});
			}
		}

		var ids = employees.Values.Select(e => e.Id).ToArray();
		if(ids.Length > 0) {
			var previous = session.Query<TimesheetEntry>().Where(e => e.Source == TimesheetTimeSource.Worklogs
				&& e.Date >= month && e.Date < end && ids.Contains(e.Employee.Id)).ToList();
			if(previous.Count == 0 && entries.Count == 0)
				return (null, unlinkedUsers, false);

			// UoW продолжает транзакцию, открытую до блокировки сотрудников, и уведомляет об изменениях после коммита.
			foreach(var entry in previous)
				uow.Delete(entry);
			foreach(var entry in entries)
				uow.Save(entry, orUpdate: false);
			uow.Commit();
		}
		return (null, unlinkedUsers, entries.Any(x => x.Project == null && x.Minutes > 0));
	}
}
