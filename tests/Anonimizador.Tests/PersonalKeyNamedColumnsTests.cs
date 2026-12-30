using System.Data;
using System.Data.Common;
using Anonimizador.Tests.Data;
using Anonimizador.Tests.Transformation;

namespace Anonimizador.Tests;

/// <summary>Colunas com nome de ID e de dado pessoal, da API pública ao valor (issue 24).</summary>
public sealed class PersonalKeyNamedColumnsTests
{
    private const string Cpf = "12345678909";

    /// <summary>O exemplo da issue, com o reader do próprio <see cref="DataTable"/>, que informa a origem.</summary>
    [Fact]
    public void ExemploDaIssue_CpfNaoSaiIntacto()
    {
        using Anonymizer anonymizer = Build(UnclassifiedPolicy.Block);
        using var table = new DataTable("Clientes");
        table.Columns.Add("cpf_id", typeof(string));
        table.Rows.Add(Cpf);

        using DbDataReader reader = anonymizer.Wrap(table.CreateDataReader());

        Assert.True(reader.Read());
        Assert.Equal(ReferenceSubstitutes.Cpf(Cpf), reader.GetValue(0));
    }

    [Theory]
    [InlineData("cpf", Cpf, PersonalDataTypes.Cpf)]
    [InlineData("cpf_id", Cpf, PersonalDataTypes.Cpf)]
    [InlineData("IdCpf", Cpf, PersonalDataTypes.Cpf)]
    [InlineData("IdCpf", "123.456.789-09", PersonalDataTypes.Cpf)]
    [InlineData("fk_cpf", Cpf, PersonalDataTypes.Cpf)]
    [InlineData("cnpj_id", "11222333000181", PersonalDataTypes.Cnpj)]
    [InlineData("id_email", "joao@empresa.com.br", PersonalDataTypes.Email)]
    [InlineData("telefone_id", "11987654321", PersonalDataTypes.Phone)]
    [InlineData("documento_id", Cpf, PersonalDataTypes.Cpf)]
    [InlineData("nome_id", "Maria da Silva", PersonalDataTypes.Name)]
    [InlineData("IdCpf", 12345678909L, PersonalDataTypes.Cpf)]
    [InlineData("cnpj_id", 11222333000181L, PersonalDataTypes.Cnpj)]
    public void DadoPessoal_ETrocadoPeloSubstitutoDoTipo_ComPassEBlock(string column, object value, string type)
    {
        foreach (UnclassifiedPolicy policy in Enum.GetValues<UnclassifiedPolicy>())
        {
            using Anonymizer anonymizer = Build(policy);
            ValueKind kind = value is string ? ValueKind.Text : ValueKind.Number;
            Assert.True(anonymizer.TryAnonymize(value.ToString()!, type, kind, out string? expected));

            object actual = ReadSingle(anonymizer, column, value);

            Assert.Equal(value.GetType(), actual.GetType());
            Assert.Equal(expected, actual.ToString());
            Assert.NotEqual(value, actual);
        }
    }

    /// <summary>191 e 272, com os zeros à esquerda, são CPFs válidos: uma FK inteira não pode ser trocada por isso.</summary>
    [Theory]
    [InlineData("IdCliente", 191)]
    [InlineData("IdCliente", 12345678909L)]
    [InlineData("IdCliente", "C-191")]
    [InlineData("IdCpf", 191)]
    [InlineData("cpf_id", 272)]
    [InlineData("IdTelefone", 42)]
    [InlineData("IdTelefone", 42L)]
    [InlineData("telefone_id", 33334444L)]
    [InlineData("documento_id", 191L)]
    public void ChaveInterna_ContinuaIntacta_ComPassEBlock(string column, object value)
    {
        foreach (UnclassifiedPolicy policy in Enum.GetValues<UnclassifiedPolicy>())
        {
            using Anonymizer anonymizer = Build(policy);
            Assert.Equal(value, ReadSingle(anonymizer, column, value));
        }
    }

    [Fact]
    public void ValorQueNaoEDoTipo_ViraNuloComBlockEPassaComPass()
    {
        using Anonymizer pass = Build(UnclassifiedPolicy.Pass);
        using Anonymizer block = Build(UnclassifiedPolicy.Block);

        Assert.Equal("E123", ReadSingle(pass, "email_id", "E123"));
        Assert.Equal(DBNull.Value, ReadSingle(block, "email_id", "E123"));
    }

    /// <summary>A saída para uma FK bigint chamada IdCpf.</summary>
    [Fact]
    public void RegraDeIgnorar_MantemAChaveIntacta()
    {
        using Anonymizer anonymizer = new AnonymizerBuilder()
            .UseKey(ReferenceSubstitutes.MasterKey)
            .WithUnclassifiedPolicy(UnclassifiedPolicy.Block)
            .IgnoreColumn("Clientes.IdCpf")
            .Build();

        Assert.Equal(191L, ReadSingle(anonymizer, "IdCpf", 191L));
    }

    private static Anonymizer Build(UnclassifiedPolicy policy) =>
        new AnonymizerBuilder().UseKey(ReferenceSubstitutes.MasterKey).WithUnclassifiedPolicy(policy).Build();

    private static object ReadSingle(Anonymizer anonymizer, string column, object value)
    {
        using DataTable table = Tables.Create("Clientes", [(column, value.GetType())], [value]);
        using DbDataReader reader = anonymizer.Wrap(table.CreateDataReader());
        Assert.True(reader.Read());
        return reader.GetValue(0);
    }
}
