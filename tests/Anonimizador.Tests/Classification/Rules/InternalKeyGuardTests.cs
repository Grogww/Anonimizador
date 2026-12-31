using Anonimizador.Classification.Columns;
using Anonimizador.Classification.Rules;
using CsCheck;

namespace Anonimizador.Tests.Classification.Rules;

public sealed class InternalKeyGuardTests
{
    [Theory]
    [InlineData("id")]
    [InlineData("ID")]
    [InlineData("id_usuario")]
    [InlineData("IdUsuario")]
    [InlineData("cliente_id")]
    [InlineData("ClienteId")]
    [InlineData("ClienteID")]
    [InlineData("IdTelefone")]
    [InlineData("telefone_id")]
    [InlineData("fk_cliente")]
    [InlineData("pk_pessoa")]
    [InlineData("pessoa_uuid")]
    [InlineData("cliente_id_2")]
    public void NomeDeId_EhChaveInterna(string name) =>
        Assert.True(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, name, typeof(long))));

    [Theory]
    [InlineData("id_email", typeof(string))]
    [InlineData("telefone_id", typeof(string))]
    [InlineData("documento_id", typeof(string))]
    [InlineData("cpf_id_2", typeof(string))]
    [InlineData("IdCpf", typeof(string))]
    [InlineData("IdCpf", typeof(long))]
    [InlineData("IdCpf", typeof(long?))]
    [InlineData("fk_cnpj", typeof(decimal))]
    public void NomeDeIdComDadoPessoalQueCabeNaColuna_NaoEhChaveInterna(string name, Type type) =>
        Assert.False(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, name, type)));

    [Theory]
    [InlineData("IdCpf", typeof(int))]
    [InlineData("IdCpf", typeof(int?))]
    [InlineData("IdCpf", typeof(uint))]
    [InlineData("cnpj_id", typeof(int))]
    [InlineData("documento_id", typeof(long))]
    [InlineData("id_email", typeof(long))]
    [InlineData("nome_id", typeof(long))]
    [InlineData("cpf_id", typeof(Guid))]
    [InlineData("id_tipo_telefone", typeof(string))]
    [InlineData("cliente_id", typeof(string))]
    public void NomeDeIdSemDadoPessoalOuQueNaoCabe_EhChaveInterna(string name, Type type) =>
        Assert.True(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, name, type)));

    [Fact]
    public void Identity_ComNomeDeIdEDadoPessoal_EhChaveInterna() =>
        Assert.True(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, "IdCpf", typeof(long)) { IsIdentity = true }));

    [Theory]
    [InlineData("cpf")]
    [InlineData("identidade")]
    [InlineData("idade")]
    [InlineData("cpf_identificador")]
    [InlineData("telefone")]
    [InlineData("valido")]
    [InlineData("")]
    public void OutrosNomes_NaoSaoChaveInterna(string name) =>
        Assert.False(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, name, typeof(string))));

    [Fact]
    public void Identity_EhChaveInterna() =>
        Assert.True(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, "numero", typeof(int)) { IsIdentity = true }));

    [Theory]
    [InlineData(typeof(Guid))]
    [InlineData(typeof(Guid?))]
    public void Guid_EhChaveInterna(Type type) =>
        Assert.True(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, "codigo", type)));

    [Theory]
    [InlineData("uniqueidentifier")]
    [InlineData("UUID")]
    [InlineData("rowversion")]
    public void TipoDeChaveNoBanco_EhChaveInterna(string typeName) =>
        Assert.True(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, "codigo", typeof(string)) { DataTypeName = typeName }));

    [Fact]
    public void ComOrigem_UsaONomeDeOrigem_NaoOAlias()
    {
        var aliasedPhone = new ColumnInfo(0, "id", typeof(string)) { BaseColumnName = "telefone" };
        var aliasedKey = new ColumnInfo(0, "telefone", typeof(long)) { BaseColumnName = "IdTelefone" };

        Assert.False(InternalKeyGuard.IsInternalKey(aliasedPhone));
        Assert.True(InternalKeyGuard.IsInternalKey(aliasedKey));
    }

    [Fact]
    public void ColunaInt_ComNomeDeIdEQualquerPalavra_EhSempreChaveInterna()
    {
        string[] words = ["cpf", "cnpj", "telefone", "celular", "email", "nome", "documento", "cliente"];
        Gen.Select(Gen.OneOfConst(words), Gen.Int[0, 5], Gen.Int[0, 3]).Sample((word, form, digits) =>
        {
            string pascal = char.ToUpperInvariant(word[0]) + word[1..];
            string suffix = digits == 0 ? string.Empty : $"_{digits}";
            string name = form switch
            {
                0 => $"id_{word}{suffix}",
                1 => $"{word}_id{suffix}",
                2 => $"Id{pascal}",
                3 => $"{pascal}Id",
                4 => $"FK_{word.ToUpperInvariant()}",
                _ => $"{pascal}ID{suffix}",
            };

            Assert.True(InternalKeyGuard.IsInternalKey(new ColumnInfo(0, name, typeof(int))), name);
        });
    }
}
