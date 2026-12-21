using FluentNHibernate.Cfg;
using FluentNHibernate.Cfg.Db;
using GreatCompany.Data;
using GreatCompany.Data.Mappings;
using QS.Deletion.Configuration;
using QS.Project.HibernateMapping;

namespace GreatCompany.Test;

public static class ConfigureOneTime {
    private static NHibernate.Cfg.Configuration configuration;
    private static DeleteConfiguration deletion;

    public static NHibernate.Cfg.Configuration GetConfigureNh() {
        return configuration ??= BuildNhConfiguration(SQLiteConfiguration.Standard.InMemory());
    }

    internal static NHibernate.Cfg.Configuration BuildNhConfiguration(IPersistenceConfigurer database) {
        var config = Fluently.Configure().Database(database)
            .Mappings(m => m.FluentMappings.AddFromAssemblyOf<UserBaseMap>())
            .BuildConfiguration();
        EntityAutoMapping.CreateModel().Configure(config);
        return config;
    }

    public static DeleteConfiguration GetConfigureDeletion() {
        if(deletion == null) {
            deletion = new DeleteConfiguration(GetConfigureNh());
            DeletionConfiguration.ConfigureDeletion(deletion);
        }
        return deletion;
    }
}
