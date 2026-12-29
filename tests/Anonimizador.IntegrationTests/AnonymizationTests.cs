using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Anonimizador.IntegrationTests.Databases;
using Anonimizador.IntegrationTests.Queries;

namespace Anonimizador.IntegrationTests;

/// <summary>As consultas que devolvem dado pessoal, executadas num provedor real e lidas pelo anonimizador.</summary>
public abstract class AnonymizationTests(TestDatabase database)
{
    private static readonly byte[] Key = SHA256.HashData(Encoding.UTF8.GetBytes("chave dos testes de integração"));

    public static TheoryData<string, CommandBehavior> Queries
    {
        get
        {
            var data = new TheoryData<string, CommandBehavior>();
            foreach (QueryCase query in QueryCase.All)
            {
                data.Add(query.Name, CommandBehavior.Default);
                data.Add(query.Name, CommandBehavior.KeyInfo);
            }

            return data;
        }
    }

    /// <summary>Se a consulta vaza com a política <c>Block</c> neste provedor: só para limitações conhecidas.</summary>
    protected virtual bool IsKnownLeakInBlock(string query) => false;

    /// <summary>Sem isto, os testes abaixo passariam com uma consulta que não trouxesse dado real.</summary>
    [Theory]
    [MemberData(nameof(Queries))]
    public void SemAnonimizador_AConsultaTrazDadoReal(string query, CommandBehavior behavior)
    {
        using DbDataReader reader = database.Execute(QueryCase.Get(query).Sql(database), behavior);

        Assert.Contains(ReadAll(reader), RealData.AppearsIn);
    }

    [Theory]
    [MemberData(nameof(Queries))]
    public void Block_NaoDevolveDadoReal(string query, CommandBehavior behavior)
    {
        List<object> values = ReadAnonymized(query, behavior, UnclassifiedPolicy.Block);

        if (IsKnownLeakInBlock(query))
        {
            // Se esta asserção falhar, a limitação foi corrigida: remova a exceção e atualize a documentação.
            Assert.Contains(values, RealData.AppearsIn);
            return;
        }

        Assert.DoesNotContain(values, RealData.AppearsIn);
    }

    /// <summary>
    /// <c>Pass</c> não promete proteger o que não reconhece. O teste registra o que sai hoje: o dado real sai
    /// quando falta o nome ou a origem que o identificaria.
    /// </summary>
    [Theory]
    [MemberData(nameof(Queries))]
    public void Pass_SoProtegeOQueReconhece(string query, CommandBehavior behavior)
    {
        bool recognized = QueryCase.Get(query).Recognition switch
        {
            Recognition.ByName => true,
            Recognition.ByOrigin => database.InformsOrigin(behavior),
            _ => false,
        };

        List<object> values = ReadAnonymized(query, behavior, UnclassifiedPolicy.Pass);

        Assert.Equal(!recognized, values.Any(RealData.AppearsIn));
    }

    /// <summary>Um <c>Block</c> que devolvesse tudo nulo passaria nos testes de vazamento sem servir para nada.</summary>
    [Theory]
    [InlineData(CommandBehavior.Default)]
    [InlineData(CommandBehavior.KeyInfo)]
    public void Block_SemAlias_DevolveSubstitutosEMantemOIdComOrigem(CommandBehavior behavior)
    {
        using Anonymizer anonymizer = CreateAnonymizer(UnclassifiedPolicy.Block);
        using DbDataReader reader = anonymizer.Wrap(database.Execute(QueryCase.Get(QueryCase.Plain).Sql(database), behavior));

        foreach (Person person in RealData.People)
        {
            Assert.True(reader.Read());
            if (database.InformsOrigin(behavior))
            {
                int position = RealData.People.TakeWhile(other => other != person).Count();
                Assert.Equal(position + 1, Convert.ToInt32(reader["Id"], CultureInfo.InvariantCulture));
            }

            Assert.True(anonymizer.TryAnonymize(person.Name, PersonalDataTypes.Name, out string? name));
            Assert.Equal(name, reader.GetString(1));
            Assert.True(anonymizer.TryAnonymize(person.Cpf.ToString(CultureInfo.InvariantCulture), PersonalDataTypes.Cpf, ValueKind.Number, out string? cpf));
            Assert.Equal(long.Parse(cpf, CultureInfo.InvariantCulture), reader.GetInt64(2));
        }

        Assert.False(reader.Read());
    }

    private static Anonymizer CreateAnonymizer(UnclassifiedPolicy policy) =>
        new AnonymizerBuilder()
            .UseKey(Key)
            .WithUnclassifiedPolicy(policy)
            .IgnoreColumn(QueryCase.IgnoredColumn)
            .Build();

    private List<object> ReadAnonymized(string query, CommandBehavior behavior, UnclassifiedPolicy policy)
    {
        using Anonymizer anonymizer = CreateAnonymizer(policy);
        using DbDataReader reader = anonymizer.Wrap(database.Execute(QueryCase.Get(query).Sql(database), behavior));
        return ReadAll(reader);
    }

    /// <summary>
    /// Os valores de todas as linhas e colunas, inclusive as ocultas que o <c>KeyInfo</c> acrescenta, por mais
    /// de um método de leitura.
    /// </summary>
    private static List<object> ReadAll(DbDataReader reader)
    {
        var values = new List<object>();
        int rows = 0;
        while (reader.Read())
        {
            rows++;
            for (int i = 0; i < reader.FieldCount; i++)
            {
                object value = reader.GetValue(i);
                values.Add(value);
                values.Add(reader.GetProviderSpecificValue(i));
                if (value is string)
                {
                    values.Add(reader.GetString(i));
                }
                else if (value is long)
                {
                    values.Add(reader.GetInt64(i));
                }
            }
        }

        Assert.True(rows >= RealData.People.Count, "A consulta não devolveu as linhas esperadas.");
        return values;
    }
}

[Collection(SqlServerGroup.Name)]
public sealed class SqlServerAnonymizationTests(SqlServerDatabase database) : AnonymizationTests(database);

[Collection(PostgreSqlGroup.Name)]
public sealed class PostgreSqlAnonymizationTests(PostgreSqlDatabase database) : AnonymizationTests(database);

[Collection(SqliteGroup.Name)]
public sealed class SqliteAnonymizationTests(SqliteDatabase database) : AnonymizationTests(database)
{
    /// <summary>Num <c>UNION ALL</c>, o SQLite informa só a origem do primeiro <c>SELECT</c>, aqui um ID.</summary>
    protected override bool IsKnownLeakInBlock(string query) => query == QueryCase.Union;
}
