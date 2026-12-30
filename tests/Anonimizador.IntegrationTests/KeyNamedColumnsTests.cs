using System.Data;
using System.Data.Common;
using System.Globalization;
using Anonimizador.IntegrationTests.Databases;
using Anonimizador.IntegrationTests.Queries;

namespace Anonimizador.IntegrationTests;

/// <summary>Colunas com nome de ID num provedor real: as de dado pessoal são trocadas, e as chaves, mantidas.</summary>
public abstract class KeyNamedColumnsTests(TestDatabase database)
{
    private static readonly byte[] Key = [.. Enumerable.Range(1, 32).Select(i => (byte)i)];

    public static TheoryData<UnclassifiedPolicy, CommandBehavior> Modes => new()
    {
        { UnclassifiedPolicy.Pass, CommandBehavior.Default },
        { UnclassifiedPolicy.Pass, CommandBehavior.KeyInfo },
        { UnclassifiedPolicy.Block, CommandBehavior.Default },
        { UnclassifiedPolicy.Block, CommandBehavior.KeyInfo },
    };

    /// <summary>Se o provedor informa a coluna <c>INT</c> como <see cref="int"/>.</summary>
    protected virtual bool KeepsIntType => true;

    [Theory]
    [MemberData(nameof(Modes))]
    public void DadoPessoal_ETrocadoPeloSubstitutoDoTipo(UnclassifiedPolicy policy, CommandBehavior behavior)
    {
        using Anonymizer anonymizer = Create(policy);
        using DbDataReader reader = anonymizer.Wrap(database.Execute(
            "SELECT cpf_id, id_cpf, cnpj_id, id_email, telefone_id, nome_id FROM Vinculos ORDER BY Id", behavior));

        foreach (Person person in RealData.People)
        {
            Assert.True(reader.Read());
            Assert.Equal(Substitute(anonymizer, person.MaskedCpf, PersonalDataTypes.Cpf), reader.GetString(0));
            Assert.Equal(
                Substitute(anonymizer, person.Cpf.ToString(CultureInfo.InvariantCulture), PersonalDataTypes.Cpf, ValueKind.Number),
                reader.GetInt64(1).ToString(CultureInfo.InvariantCulture));
            Assert.Equal(Substitute(anonymizer, "11222333000181", PersonalDataTypes.Cnpj), reader.GetString(2));
            Assert.Equal(Substitute(anonymizer, "joao@empresa.com.br", PersonalDataTypes.Email), reader.GetString(3));
            Assert.Equal(Substitute(anonymizer, "11987654321", PersonalDataTypes.Phone), reader.GetString(4));
            Assert.Equal(Substitute(anonymizer, person.Name, PersonalDataTypes.Name), reader.GetString(5));
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void ChavesInteiras_ContinuamIntactas_ESemOrigemComBlockSaemNulas(UnclassifiedPolicy policy, CommandBehavior behavior)
    {
        using Anonymizer anonymizer = Create(policy);
        using DbDataReader reader = anonymizer.Wrap(database.Execute(
            "SELECT id_cliente, id_telefone, documento_id, fk_cpf FROM Vinculos", behavior));
        bool passes = policy == UnclassifiedPolicy.Pass || database.InformsOrigin(behavior);

        Assert.True(reader.Read());
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(!passes, reader.IsDBNull(i));
            if (passes)
            {
                Assert.Equal(191, Convert.ToInt64(reader.GetValue(i), CultureInfo.InvariantCulture));
            }
        }

        if (!KeepsIntType)
        {
            // Limitação documentada: sem distinguir int de bigint, a chave é tratada como CPF.
            Assert.NotEqual(191L, reader.GetValue(3));
        }
        else if (passes)
        {
            Assert.Equal(191, reader.GetInt32(3));
        }
        else
        {
            Assert.True(reader.IsDBNull(3));
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void MesmoCpf_EmClientesEVinculos_ContinuaRelacionado(UnclassifiedPolicy policy, CommandBehavior behavior)
    {
        using Anonymizer anonymizer = Create(policy);

        List<object> clientes = ReadFirstColumn(anonymizer, "SELECT Cpf FROM Clientes ORDER BY Id", behavior);
        List<object> vinculos = ReadFirstColumn(anonymizer, "SELECT id_cpf FROM Vinculos ORDER BY Id", behavior);

        Assert.Equal(clientes, vinculos);
        Assert.Equal(RealData.People.Count, vinculos.Distinct().Count());
    }

    /// <summary>A regra que o README indica para uma chave tratada como CPF.</summary>
    [Fact]
    public void IgnoreColumn_ComOrigem_MantemAChave()
    {
        using Anonymizer anonymizer = new AnonymizerBuilder()
            .UseKey(Key)
            .WithUnclassifiedPolicy(UnclassifiedPolicy.Block)
            .IgnoreColumn("Vinculos.fk_cpf")
            .Build();

        List<object> values = ReadFirstColumn(anonymizer, "SELECT fk_cpf FROM Vinculos", CommandBehavior.KeyInfo);

        Assert.All(values, value => Assert.Equal(191, Convert.ToInt64(value, CultureInfo.InvariantCulture)));
    }

    private static Anonymizer Create(UnclassifiedPolicy policy) =>
        new AnonymizerBuilder().UseKey(Key).WithUnclassifiedPolicy(policy).Build();

    private static string Substitute(Anonymizer anonymizer, string value, string type, ValueKind kind = ValueKind.Text)
    {
        Assert.True(anonymizer.TryAnonymize(value, type, kind, out string? substitute));
        Assert.NotEqual(value, substitute);
        return substitute;
    }

    private List<object> ReadFirstColumn(Anonymizer anonymizer, string sql, CommandBehavior behavior)
    {
        using DbDataReader reader = anonymizer.Wrap(database.Execute(sql, behavior));
        var values = new List<object>();
        while (reader.Read())
        {
            values.Add(reader.GetValue(0));
        }

        return values;
    }
}

[Collection(SqlServerGroup.Name)]
public sealed class SqlServerKeyNamedColumnsTests(SqlServerDatabase database) : KeyNamedColumnsTests(database);

[Collection(PostgreSqlGroup.Name)]
public sealed class PostgreSqlKeyNamedColumnsTests(PostgreSqlDatabase database) : KeyNamedColumnsTests(database);

[Collection(SqliteGroup.Name)]
public sealed class SqliteKeyNamedColumnsTests(SqliteDatabase database) : KeyNamedColumnsTests(database)
{
    /// <summary>O SQLite informa todo inteiro como <see cref="long"/>.</summary>
    protected override bool KeepsIntType => false;
}
