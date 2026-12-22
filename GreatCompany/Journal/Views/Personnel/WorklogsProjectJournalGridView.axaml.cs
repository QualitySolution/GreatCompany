using Avalonia.Controls;
using GreatCompany.Journal.ViewModels.Personnel;

namespace GreatCompany.Journal.Views.Personnel;

public partial class WorklogsProjectJournalGridView : UserControl {
	public WorklogsProjectJournalGridView() {
		InitializeComponent();
		dataGrid.LoadingRow += (_, args) =>
			args.Row.Classes.Set("unmapped", args.Row.DataContext is WorklogsProjectJournalNode { ProjectName: null });
	}
}
