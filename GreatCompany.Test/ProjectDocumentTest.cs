using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using GreatCompany.Data.Models;
using NUnit.Framework;

namespace GreatCompany.Test;

public class ProjectDocumentTest {
	[TestCase(typeof(PlannedIncome), Description = "План прихода требует подразделение выбранного проекта при сохранении.")]
	[TestCase(typeof(ActualIncome), Description = "Факт прихода требует подразделение выбранного проекта при сохранении.")]
	[TestCase(typeof(PlannedExpense), Description = "План расхода требует подразделение выбранного проекта при сохранении.")]
	[TestCase(typeof(ActualExpense), Description = "Факт расхода требует подразделение выбранного проекта при сохранении.")]
	[TestCase(typeof(AccrualTemplate), Description = "Шаблон начисления требует подразделение выбранного проекта при сохранении.")]
	[TestCase(typeof(PaymentTemplate), Description = "Шаблон платежа требует подразделение выбранного проекта при сохранении.")]
	public void AllowsEditingButRejectsWrongDivisionOnValidation(Type type) {
		var expected = new Division { Id = 1, Name = "Разработка" };
		var other = new Division { Id = 2, Name = "Продажи" };
		var document = (ProjectDocumentBase)Activator.CreateInstance(type);
		document.Project = new Project { Id = 10, Name = "Сайт", Division = expected };
		Assert.That(document.Division, Is.SameAs(expected));
		document.Division = other;
		Assert.That(document.Division, Is.SameAs(other));
		var error = document.Validate(new ValidationContext(document)).Single();
		Assert.That(error.ErrorMessage, Does.Contain(expected.Name));
		Assert.That(error.MemberNames, Does.Contain(nameof(document.Division)));
		document.Division = expected;
		Assert.That(document.Validate(new ValidationContext(document)), Is.Empty);
		document.Project = null;
		document.Division = other;
		Assert.That(document.Validate(new ValidationContext(document)), Is.Empty);
	}
}
