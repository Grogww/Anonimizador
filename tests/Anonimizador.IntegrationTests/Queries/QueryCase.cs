using Anonimizador.IntegrationTests.Databases;

namespace Anonimizador.IntegrationTests.Queries;

/// <summary>O que é preciso para reconhecer o dado pessoal na coluna da consulta.</summary>
public enum Recognition
{
    /// <summary>O nome no resultado basta.</summary>
    ByName,

    /// <summary>Um alias esconde o nome: só com a coluna de origem.</summary>
    ByOrigin,

    /// <summary>Expressão ou união: não há nome nem origem.</summary>
    None,
}

/// <summary>Uma consulta que devolve dado pessoal.</summary>
public sealed record QueryCase(string Name, Recognition Recognition, Func<TestDatabase, string> Sql)
{
    /// <summary>A coluna liberada por <c>IgnoreColumn</c> em todos os testes.</summary>
    public const string IgnoredColumn = "codigo_interno";

    public const string Plain = "sem alias";
    public const string Union = "UNION ALL de Id com Cpf";

    /// <summary>Um dado que a varredura troca, junto do qual o resto do texto não pode sair.</summary>
    private const string Email = " a@b.com";

    public static IReadOnlyList<QueryCase> All { get; } =
    [
        new(Plain, Recognition.ByName, _ => "SELECT Id, Nome, Cpf FROM Clientes ORDER BY Id"),
        new("coluna cpf com texto em volta", Recognition.ByName, _ => "SELECT cpf FROM Cadastros"),
        new("Nome AS Cliente", Recognition.ByOrigin, _ => "SELECT Nome AS Cliente FROM Clientes"),
        new("Nome AS Id", Recognition.ByOrigin, _ => "SELECT Nome AS Id FROM Clientes"),
        new("Cpf AS X", Recognition.ByOrigin, _ => "SELECT Cpf AS X FROM Clientes"),
        new("Cpf AS Id", Recognition.ByOrigin, _ => "SELECT Cpf AS Id FROM Clientes"),
        new("Cpf AS coluna ignorada", Recognition.ByOrigin, _ => $"SELECT Cpf AS {IgnoredColumn} FROM Clientes"),
        new("subconsulta", Recognition.ByOrigin, _ => "SELECT t.A AS Id, t.B AS Y FROM (SELECT Cpf AS A, Nome AS B FROM Clientes) t"),
        new("Nome concatenado AS Y", Recognition.None, db => $"SELECT {db.Append("Nome", string.Empty)} AS Y FROM Clientes"),
        new("Nome concatenado AS Id", Recognition.None, db => $"SELECT {db.Append("Nome", string.Empty)} AS Id FROM Clientes"),
        new("início do Cpf AS Z", Recognition.None, db => $"SELECT {db.FirstNineDigits("Cpf")} AS Z FROM Clientes"),
        new("Nome com e-mail AS Nome", Recognition.None, db => $"SELECT {db.Append("Nome", Email)} AS Nome FROM Clientes"),
        new("início do Cpf com e-mail AS Cpf", Recognition.None, db => $"SELECT {db.Append(db.FirstNineDigits("Cpf"), Email)} AS Cpf FROM Clientes"),
        new("UNION ALL de Cpf com Nome e e-mail", Recognition.None, db => $"SELECT Cpf FROM Cadastros UNION ALL SELECT {db.Append("Nome", Email)} FROM Clientes"),
        new("Nome no fim do domínio AS Email", Recognition.ByName, db => $"SELECT {db.Prepend("a@b.", "REPLACE(Nome, ' ', '')")} AS Email FROM Clientes"),
        new(Union, Recognition.None, _ => "SELECT Id AS Codigo FROM Clientes UNION ALL SELECT Cpf FROM Clientes"),
    ];

    public static QueryCase Get(string name) => All.Single(query => query.Name == name);
}
