using GreatCompany.Data.Models;
using NHibernate;

namespace GreatCompany.Data;

public static class ProjectDocuments {
	public static bool HasReferences(ISession session, int projectId) {
		bool Used<T>() where T : ProjectDocumentBase => session.Query<T>().Any(x => x.Project!.Id == projectId);
		return Used<ActualExpense>() || Used<ActualIncome>() || Used<PlannedExpense>() || Used<PlannedIncome>()
			|| Used<PaymentTemplate>() || Used<AccrualTemplate>();
	}
}
