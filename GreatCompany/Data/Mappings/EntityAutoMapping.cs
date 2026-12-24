using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text;
using FluentNHibernate;
using FluentNHibernate.Automapping;
using FluentNHibernate.Conventions;
using FluentNHibernate.Conventions.Instances;
using GreatCompany.Data.Models;
using GreatCompany.Data.Models.Personnel;
using NHibernate.Cfg;
using QS.DomainModel.Entity;
using QS.Project.DB;

namespace GreatCompany.Data.Mappings;

/// <summary>
/// маппинг сущностей выводится из их имён, свойство даёт колонку, ссылка - колонку с суффиксом _id.
/// руками задаются только отклонения
/// </summary>
public class EntityAutoMapping : IDatabaseConfigurationExposer {
	public void ExposeConfiguration(NHibernate.Cfg.Configuration config) => CreateModel().Configure(config);

	public static AutoPersistenceModel CreateModel() {
		var model = AutoMap.AssemblyOf<Account>(new DomainEntities());
		model.Conventions.Add(new SnakeCaseNames());
		// CustomSqlType нужен для проверки enum-колонок в SchemaValidator.
		model.Override<Account>(map => map.Map(x => x.TaxRegime)
			.CustomType<TaxRegimeType>()
			.CustomSqlType(EnumColumnType<TaxRegime>().ToLowerInvariant()));
		model.Override<Project>(map => map.Map(x => x.Kind).CustomSqlType(EnumColumnType<ProjectKind>()).Not.Nullable());
		model.Override<Employee>(map => {
			map.Map(x => x.LastName).Not.Nullable();
			map.Map(x => x.FirstName).Not.Nullable();
			map.References(x => x.Division).Not.Nullable();
			map.Map(x => x.TimeTrackingUserId).UniqueKey("uq_employees_time_tracking_user_id");
			map.Map(x => x.PayrollMode).CustomSqlType(EnumColumnType<PayrollCalculationMode>()).Not.Nullable();
			map.Map(x => x.PayrollCostAllocation).CustomSqlType(EnumColumnType<PayrollCostAllocationMode>()).Not.Nullable();
			map.Map(x => x.IsArchived).Not.Nullable();
			map.Map(x => x.OfficialSalary).Not.Nullable();
			map.Map(x => x.OfficialAdvance).Not.Nullable();
			map.Map(x => x.UnofficialAdvance).Not.Nullable();
		});
		model.Override<TimesheetEntry>(map => {
			map.Table("timesheet_entries");
			map.References(x => x.Employee).Not.Nullable();
			map.Map(x => x.Date).CustomType("Date").CustomSqlType("date").Not.Nullable();
			map.Map(x => x.Minutes).Not.Nullable();
			map.Map(x => x.Source).CustomSqlType(EnumColumnType<TimesheetTimeSource>()).Not.Nullable();
		});
		model.Override<TimesheetEvent>(map => {
			map.References(x => x.Employee).Not.Nullable();
			map.Map(x => x.StartDate).CustomType("Date").CustomSqlType("date").Not.Nullable();
			map.Map(x => x.EndDate).CustomType("Date").CustomSqlType("date").Not.Nullable();
			map.Map(x => x.Kind).CustomSqlType(EnumColumnType<TimesheetEventKind>()).Not.Nullable();
		});
		model.Override<LaborPlan>(map => {
			map.References(x => x.Employee).Not.Nullable().UniqueKey("uq_labor_plans_employee_month");
			map.Map(x => x.Month).CustomType("Date").CustomSqlType("date").Not.Nullable()
				.UniqueKey("uq_labor_plans_employee_month");
		});
		model.Override<LaborPlanLine>(map => {
			map.References(x => x.LaborPlan).Not.Nullable().UniqueKey("uq_labor_plan_lines_plan_project");
			map.References(x => x.Project).Not.Nullable().UniqueKey("uq_labor_plan_lines_plan_project");
			map.Map(x => x.Minutes).Not.Nullable();
		});
		model.Override<TimesheetCalendarDay>(map => {
			map.Map(x => x.Date).CustomType("Date").CustomSqlType("date").Not.Nullable().Unique();
			map.Map(x => x.DayType).CustomSqlType(EnumColumnType<CalendarDayType>()).Not.Nullable();
		});
		model.Override<PayrollAccrual>(map => {
			map.References(x => x.Employee).Not.Nullable().UniqueKey("uq_payroll_accruals_employee_month");
			map.Map(x => x.Month).CustomType("Date").CustomSqlType("date").Not.Nullable()
				.UniqueKey("uq_payroll_accruals_employee_month");
			map.Map(x => x.Salary).Not.Nullable();
			map.Map(x => x.OfficialSalary).Not.Nullable();
			map.HasMany(x => x.Lines).KeyColumn("payroll_accrual_id").Inverse().Cascade.AllDeleteOrphan();
		});
		model.Override<PayrollAccrualLine>(map => {
			map.References(x => x.PayrollAccrual).Not.Nullable();
			map.Map(x => x.Description).Not.Nullable();
			map.Map(x => x.Kind).CustomSqlType(EnumColumnType<PayrollAccrualLineKind>()).Not.Nullable();
		});
		model.Override<ActualExpense>(map => {
			map.Map(x => x.PayrollPaymentKind).CustomSqlType(EnumColumnType<PayrollPaymentKind>());
			map.Map(x => x.RecognitionStartMonth).CustomType("Date").CustomSqlType("date");
			map.Map(x => x.RecognitionEndMonth).CustomType("Date").CustomSqlType("date");
		});
		model.Override<PlannedExpense>(map => {
			map.Map(x => x.RecognitionStartMonth).CustomType("Date").CustomSqlType("date");
			map.Map(x => x.RecognitionEndMonth).CustomType("Date").CustomSqlType("date");
		});
		return model;
	}

	private static string EnumColumnType<TEnum>() where TEnum : struct, Enum =>
		"enum(" + String.Join(",", Enum.GetNames<TEnum>().Select(name => $"'{name}'")) + ")";

	/// <summary>
	/// сохраняем доменные объекты из Models.
	/// свойства без сеттера не сохраняются.
	/// абстрактные предки сущностью не становятся, их свойства раскладываются по таблицам наследников
	/// </summary>
	private sealed class DomainEntities : DefaultAutomappingConfiguration {
		private static readonly string ModelsNamespace = typeof(Account).Namespace!;

		public override bool ShouldMap(Type type) => base.ShouldMap(type)
			&& typeof(IDomainObject).IsAssignableFrom(type) && !type.IsAbstract
			&& (type.Namespace == ModelsNamespace || type.Namespace?.StartsWith(ModelsNamespace + ".", StringComparison.Ordinal) == true);

		public override bool ShouldMap(Member member) => base.ShouldMap(member) && member.CanWrite;
	}

	private sealed class SnakeCaseNames : IClassConvention, IIdConvention, IPropertyConvention, IReferenceConvention {
		public void Apply(IClassInstance instance) => instance.Table(ToSnakeCase(instance.EntityType.Name) + "s");

		public void Apply(IIdentityInstance instance) {
			instance.Column(ToSnakeCase(instance.Name));
			instance.GeneratedBy.Native();
		}

		public void Apply(IPropertyInstance instance) {
			instance.Column(ToSnakeCase(instance.Name));
			// загрузка пишет в поле напрямую, логика сеттеров при ней не срабатывает
			instance.Access.CamelCaseField();
			ApplyColumnType(instance);
		}

		public void Apply(IManyToOneInstance instance) {
			instance.Column(ToSnakeCase(instance.Name) + "_id");
			instance.Access.CamelCaseField();
		}

		/// <summary>
		/// строка с ограничением длины через MaxText или StringLength - varchar(n).
		/// строка без ограничения - text.
		/// деньги - decimal(19,2)
		/// </summary>
		private static void ApplyColumnType(IPropertyInstance instance) {
			var propertyType = instance.Property.PropertyType;

			if(propertyType == typeof(decimal) || propertyType == typeof(decimal?)) {
				instance.Precision(19);
				instance.Scale(2);
				return;
			}

			if(propertyType != typeof(string))
				return;

			var lengthLimit = instance.Property.MemberInfo.GetCustomAttribute<StringLengthAttribute>();
			if(lengthLimit != null)
				instance.Length(lengthLimit.MaximumLength);
			else
				instance.CustomSqlType("text");
		}

		private static string ToSnakeCase(string name) {
			var result = new StringBuilder(name.Length + 4);
			foreach(var symbol in name) {
				if(char.IsUpper(symbol) && result.Length > 0)
					result.Append('_');
				result.Append(char.ToLowerInvariant(symbol));
			}
			return result.ToString();
		}
	}
}
