using Avalonia.Platform;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using QS.Utilities.Enums;
using static QS.Utilities.Numeric.MoneyFormatter;

namespace GreatCompany.Reports.Personnel;

public static class PayslipPdf {
	static readonly Color Accent = Color.FromRgb(10, 86, 74);
	static readonly Color Pale = Color.FromRgb(232, 241, 238);

	static PayslipPdf() => GlobalFontSettings.FontResolver = new InterFontResolver();

	public static byte[] Generate(PayrollAccrual accrual, IReadOnlyList<PayrollAccrualLine> lines,
		IReadOnlyList<ActualExpense> payments) {
		payments = payments.Where(payment => !payment.IsInsuranceContribution).ToArray();
		var document = new Document();
		document.Info.Title = "Расчётный листок";
		var normal = document.Styles[StyleNames.Normal]!;
		normal.Font.Name = "Inter";
		normal.Font.Size = 9;
		normal.ParagraphFormat.SpaceAfter = 0;

		var page = document.AddSection();
		page.PageSetup.PageFormat = PageFormat.A4;
		page.PageSetup.LeftMargin = page.PageSetup.RightMargin = Unit.FromCentimeter(1.7);
		page.PageSetup.TopMargin = page.PageSetup.BottomMargin = Unit.FromCentimeter(1.6);
		var title = page.AddParagraph("Расчётный листок");
		title.Format.Font.Size = 21;
		title.Format.Font.Bold = true;
		title.Format.Font.Color = Accent;
		title.Format.SpaceAfter = 8;
		var employee = accrual.Employee;
		page.AddParagraph(string.Join(" ", new[] { employee.LastName, employee.FirstName, employee.Patronymic }
			.Where(part => !string.IsNullOrWhiteSpace(part)))).Format.Font.Bold = true;
		page.AddParagraph(accrual.Month.ToString("MMMM yyyy", ApplicationConstants.DisplayCulture));
		if(lines.Any(line => line.Kind == PayrollAccrualLineKind.Hourly))
			page.AddParagraph(string.Format(ApplicationConstants.DisplayCulture, "Часы табеля: {0:0.##} ч из {1:0.##} ч", accrual.Hours, accrual.NormHours));

		AddHeading(page, "Начисления");
		var accrued = AddTable(page, [5, 9.2, 3.4], 2, ["Вид начисления", "Назначение", "Сумма, руб."]);
		foreach(var line in lines)
			AddRow(accrued, 2, [line.Kind.GetEnumTitle(), line.Description, FormatWithDecimals(line.Amount)]);

		AddTotal(page, "Всего начислено", accrual.Gross, true);
		AddTotal(page, "Официальная часть до НДФЛ", accrual.OfficialSalary);
		AddTotal(page, "НДФЛ по начислению", accrual.IncomeTax);
		AddTotal(page, "Официальная часть на руки", accrual.OfficialNet);
		AddTotal(page, "Доплата", accrual.Gross - accrual.OfficialSalary);
		AddTotal(page, "Всего начислено на руки", accrual.Net, true);

		AddHeading(page, "Выплаты");
		if(payments.Count == 0) {
			page.AddParagraph("Выплат за этот период пока нет.");
		} else {
			var paid = AddTable(page, [2.4, 3.5, 3.9, 2.6, 2.6, 2.6], 3,
				["Дата", "Вид выплаты", "Назначение", "На руки", "НДФЛ", "До НДФЛ"]);
			foreach(var payment in payments)
				AddRow(paid, 3, [payment.Date?.ToString("dd.MM.yyyy", ApplicationConstants.DisplayCulture) ?? "-",
					payment.PayrollPaymentTitle, payment.Purpose ?? "",
					FormatWithDecimals(payment.PayrollAmountOnHand, nullText: "-"),
					FormatWithDecimals(payment.WithheldIncomeTax, nullText: "-"),
					FormatWithDecimals(payment.Cost, nullText: "-")]);
			AddTotal(page, "Всего выплат до НДФЛ", payments.Sum(payment => payment.Cost));
		}

		decimal? paidOnHand = payments.Any(payment => payment.PayrollAmountOnHand == null)
			? null : payments.Sum(payment => payment.PayrollAmountOnHand);
		AddTotal(page, "Итого выдано на руки", paidOnHand);
		var remaining = accrual.Net - paidOnHand;
		AddTotal(page, remaining < 0 ? "Переплата на руки" : "Осталось выдать на руки",
			remaining < 0 ? -remaining : remaining, true);

		var footer = page.Footers.Primary.AddParagraph();
		footer.Format.Alignment = ParagraphAlignment.Right;
		footer.Format.Font.Size = 8;
		footer.AddPageField();
		footer.AddText(" / ");
		footer.AddNumPagesField();
		var renderer = new PdfDocumentRenderer { Document = document };
		renderer.RenderDocument();
		using var stream = new MemoryStream();
		renderer.PdfDocument.Save(stream, closeStream: false);
		return stream.ToArray();
	}

	static void AddHeading(Section section, string text) {
		var heading = section.AddParagraph(text);
		heading.Format.Font.Bold = true;
		heading.Format.Font.Size = 12;
		heading.Format.Font.Color = Accent;
		heading.Format.SpaceBefore = 12;
		heading.Format.SpaceAfter = 4;
		heading.Format.KeepWithNext = true;
	}

	static Table AddTable(Section section, double[] widths, int numericStart, string[] headings) {
		var table = section.AddTable();
		table.Rows.LeftIndent = 0;
		table.TopPadding = table.BottomPadding = 4;
		table.Borders.Bottom.Width = 0.4;
		table.Borders.Bottom.Color = Pale;
		foreach(var width in widths)
			table.AddColumn(Unit.FromCentimeter(width));
		var header = AddRow(table, numericStart, headings);
		header.HeadingFormat = true;
		header.Shading.Color = Pale;
		header.Format.Font.Bold = true;
		return table;
	}

	static Row AddRow(Table table, int numericStart, string[] values) {
		var row = table.AddRow();
		for(var index = 0; index < values.Length; index++) {
			var paragraph = row.Cells[index].AddParagraph(values[index]);
			if(index >= numericStart)
				paragraph.Format.Alignment = ParagraphAlignment.Right;
		}
		return row;
	}

	static void AddTotal(Section section, string label, decimal? amount, bool bold = false) {
		var paragraph = section.AddParagraph();
		paragraph.Format.SpaceBefore = 4;
		paragraph.Format.TabStops.AddTabStop(Unit.FromCentimeter(17.6), TabAlignment.Right);
		paragraph.Format.Font.Bold = bold;
		paragraph.AddText(label);
		paragraph.AddTab();
		paragraph.AddText(FormatWithDecimals(amount, unit: "руб.", nullText: "-"));
	}

	sealed class InterFontResolver : IFontResolver {
		readonly StandardAssetLoader assets = new();

		public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
			new(bold ? "Bold" : "Regular", false, italic);

		public byte[] GetFont(string faceName) {
			using var font = assets.Open(new Uri($"avares://Avalonia.Fonts.Inter/Assets/Inter-{faceName}.ttf"));
			using var buffer = new MemoryStream();
			font.CopyTo(buffer);
			return buffer.ToArray();
		}
	}
}
