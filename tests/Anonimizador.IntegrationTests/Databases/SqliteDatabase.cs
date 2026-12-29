using System.Data;
using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace Anonimizador.IntegrationTests.Databases;

/// <summary>SQLite em memória; não depende de Docker e roda sempre.</summary>
public sealed class SqliteDatabase : TestDatabase
{
    protected override string IdentityColumn => "INTEGER PRIMARY KEY AUTOINCREMENT";

    public override bool InformsOrigin(CommandBehavior behavior) => true;

    public override string FirstNineDigits(string column) => $"substr({column}, 1, 9)";

    protected override Task<DbConnection?> StartAsync() =>
        Task.FromResult<DbConnection?>(new SqliteConnection("Data Source=:memory:"));
}

[CollectionDefinition(Name)]
public sealed class SqliteGroup : ICollectionFixture<SqliteDatabase>
{
    public const string Name = "SQLite";
}
