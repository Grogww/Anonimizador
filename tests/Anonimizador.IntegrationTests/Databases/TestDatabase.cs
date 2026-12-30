using System.Data;
using System.Data.Common;
using Anonimizador.IntegrationTests.Queries;

namespace Anonimizador.IntegrationTests.Databases;

/// <summary>Um banco real, criado para os testes e descartado no fim.</summary>
public abstract class TestDatabase : IAsyncLifetime
{
    private DbConnection? _connection;

    /// <summary>Por que o banco não está disponível; nulo quando está.</summary>
    protected string? Unavailable { get; set; }

    /// <summary>Se o provedor informa a coluna de origem ao executar a consulta com esse comportamento.</summary>
    public abstract bool InformsOrigin(CommandBehavior behavior);

    /// <summary>A expressão que concatena um texto fixo a uma expressão de texto.</summary>
    public virtual string Append(string expression, string text) => $"{expression} || '{text}'";

    /// <summary>A expressão que concatena uma expressão de texto a um texto fixo.</summary>
    public virtual string Prepend(string text, string expression) => $"'{text}' || {expression}";

    /// <summary>A expressão com os nove primeiros dígitos de uma coluna numérica.</summary>
    public abstract string FirstNineDigits(string column);

    /// <summary>O tipo da chave primária gerada pelo banco.</summary>
    protected abstract string IdentityColumn { get; }

    /// <summary>Sobe o banco, se preciso, e devolve uma conexão ainda fechada.</summary>
    protected abstract Task<DbConnection?> StartAsync();

    /// <summary>Derruba o banco.</summary>
    protected virtual ValueTask StopAsync() => ValueTask.CompletedTask;

    public async ValueTask InitializeAsync()
    {
        _connection = await StartAsync();
        if (_connection is null)
        {
            return;
        }

        await _connection.OpenAsync();
        await ExecuteAsync($"CREATE TABLE Clientes (Id {IdentityColumn}, Nome VARCHAR(100) NOT NULL, Cpf BIGINT NOT NULL)");
        await ExecuteAsync($"CREATE TABLE Cadastros (Id {IdentityColumn}, Cpf VARCHAR(40) NOT NULL)");
        await ExecuteAsync(
            $"CREATE TABLE Vinculos (Id {IdentityColumn}, id_cliente INT NOT NULL, id_telefone INT NOT NULL, " +
            "documento_id BIGINT NOT NULL, fk_cpf INT NOT NULL, cpf_id VARCHAR(20) NOT NULL, id_cpf BIGINT NOT NULL, " +
            "cnpj_id VARCHAR(20) NOT NULL, id_email VARCHAR(100) NOT NULL, telefone_id VARCHAR(20) NOT NULL, " +
            "nome_id VARCHAR(100) NOT NULL)");
        foreach (Person person in RealData.People)
        {
            // 191 é um CPF válido com os zeros à esquerda: o pior valor para uma chave estrangeira.
            await ExecuteAsync(
                "INSERT INTO Vinculos (id_cliente, id_telefone, documento_id, fk_cpf, cpf_id, id_cpf, cnpj_id, id_email, telefone_id, nome_id) " +
                $"VALUES (191, 191, 191, 191, '{person.MaskedCpf}', {person.Cpf}, '11222333000181', 'joao@empresa.com.br', '11987654321', '{person.Name}')");
            await ExecuteAsync($"INSERT INTO Clientes (Nome, Cpf) VALUES ('{person.Name}', {person.Cpf})");
            await ExecuteAsync($"INSERT INTO Cadastros (Cpf) VALUES ('CPF: {person.MaskedCpf}')");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        await StopAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>Executa a consulta no provedor, sem anonimizar; pula o teste se o banco não está disponível.</summary>
    public DbDataReader Execute(string sql, CommandBehavior behavior)
    {
        Assert.SkipWhen(Unavailable is not null, Unavailable ?? string.Empty);
        // Sem `using`: no SQLite, descartar o comando fecha o reader devolvido.
        DbCommand command = _connection!.CreateCommand();
        command.CommandText = sql;

        // A sobrecarga sem argumento é a que a maioria dos usuários chama.
        return behavior == CommandBehavior.Default ? command.ExecuteReader() : command.ExecuteReader(behavior);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using DbCommand command = _connection!.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
