using System.Data;
using System.Data.Common;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Anonimizador.IntegrationTests.Databases;

/// <summary>PostgreSQL com o Npgsql.</summary>
public sealed class PostgreSqlDatabase : ContainerDatabase<PostgreSqlContainer>
{
    protected override string IdentityColumn => "INT GENERATED ALWAYS AS IDENTITY PRIMARY KEY";

    public override bool InformsOrigin(CommandBehavior behavior) => behavior.HasFlag(CommandBehavior.KeyInfo);

    public override string FirstNineDigits(string column) => $"LEFT({column}::text, 9)";

    protected override PostgreSqlContainer Build() => new PostgreSqlBuilder("postgres:18-alpine").Build();

    protected override DbConnection Connect(string connectionString) => new NpgsqlConnection(connectionString);
}

[CollectionDefinition(Name)]
public sealed class PostgreSqlGroup : ICollectionFixture<PostgreSqlDatabase>
{
    public const string Name = "PostgreSQL";
}
