using System.Collections.ObjectModel;
using System.Data;
using System.Data.Common;
using Anonimizador.IntegrationTests.Databases;

namespace Anonimizador.IntegrationTests;

/// <summary>
/// Registra o que o <c>GetColumnSchema()</c> de cada provedor informa, base de toda a classificação. Uma
/// mudança aqui, ao atualizar um provedor, pede a revisão de <c>ColumnSchema</c> e da documentação.
/// </summary>
public abstract class ColumnSchemaTests(TestDatabase database)
{
    protected const string None = "sem origem";

    /// <summary>A origem de cada coluna, como <c>nome: schema.tabela.coluna</c>, com as marcas informadas.</summary>
    protected string[] Describe(string sql, CommandBehavior behavior)
    {
        using DbDataReader reader = database.Execute(sql, behavior);
        ReadOnlyCollection<DbColumn> schema = reader.GetColumnSchema();
        return [.. schema.Select(Describe)];
    }

    protected string AppendEmpty(string column) => database.Append(column, string.Empty);

    private static string Describe(DbColumn column)
    {
        bool hasOrigin = new[] { column.BaseSchemaName, column.BaseTableName, column.BaseColumnName }.Any(part => !string.IsNullOrEmpty(part));
        string origin = hasOrigin
            ? $"{Text(column.BaseSchemaName)}.{Text(column.BaseTableName)}.{Text(column.BaseColumnName)}"
            : None;
        string identity = column.IsIdentity == true || column.IsAutoIncrement == true ? " identity" : string.Empty;
        string hidden = column.IsHidden == true ? " oculta" : string.Empty;
        return $"{column.ColumnName}: {origin}{identity}{hidden}";
    }

    private static string Text(string? part) => string.IsNullOrEmpty(part) ? "?" : part;
}

[Collection(SqlServerGroup.Name)]
public sealed class SqlServerColumnSchemaTests(SqlServerDatabase database) : ColumnSchemaTests(database)
{
    [Fact]
    public void SemKeyInfo_SoInformaIdentity()
    {
        Assert.Equal([$"Id: {None} identity", $"Nome: {None}"], Describe("SELECT Id, Nome FROM Clientes", CommandBehavior.Default));
        Assert.Equal([$"X: {None}"], Describe("SELECT Cpf AS X FROM Clientes", CommandBehavior.Default));
    }

    [Fact]
    public void KeyInfo_SemAlias_InformaATabelaMasNaoAColuna() =>
        Assert.Equal(["Id: ?.Clientes.? identity", "Nome: ?.Clientes.?"], Describe("SELECT Id, Nome FROM Clientes", CommandBehavior.KeyInfo));

    [Fact]
    public void KeyInfo_ComAlias_InformaAColunaEAcrescentaAChaveOculta() =>
        Assert.Equal(["X: ?.Clientes.Cpf", "Id: ?.Clientes.? identity oculta"], Describe("SELECT Cpf AS X FROM Clientes", CommandBehavior.KeyInfo));

    [Fact]
    public void KeyInfo_Expressao_NaoTemOrigem() =>
        Assert.Equal($"Y: {None}", Describe($"SELECT {AppendEmpty("Nome")} AS Y FROM Clientes", CommandBehavior.KeyInfo)[0]);

    [Fact]
    public void KeyInfo_Uniao_NaoTemOrigem() =>
        Assert.Equal([$"Codigo: {None}"], Describe("SELECT Id AS Codigo FROM Clientes UNION ALL SELECT Cpf FROM Clientes", CommandBehavior.KeyInfo));
}

[Collection(PostgreSqlGroup.Name)]
public sealed class PostgreSqlColumnSchemaTests(PostgreSqlDatabase database) : ColumnSchemaTests(database)
{
    [Fact]
    public void SemKeyInfo_NaoInformaNada() =>
        Assert.Equal([$"id: {None}", $"x: {None}"], Describe("SELECT Id, Cpf AS X FROM Clientes", CommandBehavior.Default));

    [Fact]
    public void KeyInfo_InformaSchemaTabelaEColuna() =>
        Assert.Equal(
            ["id: public.clientes.id identity", "x: public.clientes.cpf"],
            Describe("SELECT Id, Cpf AS X FROM Clientes", CommandBehavior.KeyInfo));

    [Fact]
    public void KeyInfo_Expressao_NaoTemOrigem() =>
        Assert.Equal([$"y: {None}"], Describe($"SELECT {AppendEmpty("Nome")} AS Y FROM Clientes", CommandBehavior.KeyInfo));

    [Fact]
    public void KeyInfo_Uniao_NaoTemOrigem() =>
        Assert.Equal([$"codigo: {None}"], Describe("SELECT Id AS Codigo FROM Clientes UNION ALL SELECT Cpf FROM Clientes", CommandBehavior.KeyInfo));
}

[Collection(SqliteGroup.Name)]
public sealed class SqliteColumnSchemaTests(SqliteDatabase database) : ColumnSchemaTests(database)
{
    [Theory]
    [InlineData(CommandBehavior.Default)]
    [InlineData(CommandBehavior.KeyInfo)]
    public void InformaTabelaEColuna_ComOuSemKeyInfo(CommandBehavior behavior) =>
        Assert.Equal(
            ["Id: ?.Clientes.Id identity", "X: ?.Clientes.Cpf"],
            Describe("SELECT Id, Cpf AS X FROM Clientes", behavior));

    [Fact]
    public void Expressao_NaoTemOrigem() =>
        Assert.Equal([$"Y: {None}"], Describe($"SELECT {AppendEmpty("Nome")} AS Y FROM Clientes", CommandBehavior.Default));

    [Fact]
    public void Uniao_InformaSoAOrigemDoPrimeiroSelect() =>
        Assert.Equal(
            ["Codigo: ?.Clientes.Id identity"],
            Describe("SELECT Id AS Codigo FROM Clientes UNION ALL SELECT Cpf FROM Clientes", CommandBehavior.Default));
}
