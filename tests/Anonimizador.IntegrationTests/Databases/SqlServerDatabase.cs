using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Anonimizador.IntegrationTests.Databases;

/// <summary>SQL Server (edição Developer) com o Microsoft.Data.SqlClient.</summary>
public sealed class SqlServerDatabase : ContainerDatabase<MsSqlContainer>
{
    protected override string IdentityColumn => "INT IDENTITY PRIMARY KEY";

    public override bool InformsOrigin(CommandBehavior behavior) => behavior.HasFlag(CommandBehavior.KeyInfo);

    public override string Append(string expression, string text) => $"{expression} + '{text}'";

    public override string Prepend(string text, string expression) => $"'{text}' + {expression}";

    public override string FirstNineDigits(string column) => $"LEFT({column}, 9)";

    protected override MsSqlContainer Build() =>
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-CU9-ubuntu-24.04").Build();

    protected override DbConnection Connect(string connectionString) => new SqlConnection(connectionString);
}

[CollectionDefinition(Name)]
public sealed class SqlServerGroup : ICollectionFixture<SqlServerDatabase>
{
    public const string Name = "SQL Server";
}
