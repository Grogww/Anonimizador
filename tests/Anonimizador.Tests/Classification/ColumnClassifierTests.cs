using System.Diagnostics.CodeAnalysis;
using Anonimizador.Classification;
using Anonimizador.Classification.Columns;
using Anonimizador.Classification.Rules;
using Anonimizador.Tests.Transformation;
using Anonimizador.Transformation;
using CsCheck;

namespace Anonimizador.Tests.Classification;

public sealed class ColumnClassifierTests : IDisposable
{
    private readonly TransformerSet _transformers = new(ReferenceSubstitutes.MasterKey, [new FixedTransformer("matricula")]);

    public void Dispose() => _transformers.Dispose();

    [Fact]
    public void TabelaTipica_CadaColunaRecebeUmaDecisao()
    {
        ColumnInfo[] columns =
        [
            Identity(0, "Id"),
            Origin(1, "Nome", typeof(string)),
            Origin(2, "Cpf", typeof(long)),
            Origin(3, "Email", typeof(string)),
            Origin(4, "Celular", typeof(string)),
            Origin(5, "DataNascimento", typeof(DateTime)),
            Origin(6, "Observacao", typeof(string)),
            Origin(7, "Ativo", typeof(bool)),
            Origin(8, "IdCidade", typeof(int)),
            Origin(9, "Codigo", typeof(Guid)),
        ];

        ColumnDecision[] decisions = new ColumnClassifier(_transformers).Classify(columns);

        Assert.Equal(
            [
                "#0 Pass (InternalKey)",
                "#1 Transform (ColumnName)",
                "#2 Transform (ColumnName)",
                "#3 Transform (ColumnName)",
                "#4 Transform (ColumnName)",
                "#5 Pass (Policy)",
                "#6 Scan (TextScan)",
                "#7 Pass (Policy)",
                "#8 Pass (InternalKey)",
                "#9 Pass (InternalKey)",
            ],
            decisions.Select(d => d.ToString()));
        Assert.Same(_transformers[DocumentType.Name], Assert.Single(decisions[1].Transformers));
        Assert.Same(_transformers[DocumentType.Cpf], Assert.Single(decisions[2].Transformers));
        Assert.Equal(ValueKind.Number, decisions[2].Kind);
        Assert.Same(_transformers[DocumentType.Email], Assert.Single(decisions[3].Transformers));
        Assert.Same(_transformers[DocumentType.Phone], Assert.Single(decisions[4].Transformers));
        Assert.Equal(ValueKind.Text, decisions[4].Kind);
        Assert.All(decisions.Where(d => d.Action != ColumnAction.Transform), d => Assert.Empty(d.Transformers));
    }

    [Fact]
    public void Bloquear_SoPassamChavesInternasEIgnoradas()
    {
        var rules = new ColumnRuleSet([ColumnRule.Ignore("Clientes.Ativo"), ColumnRule.Scan("Clientes.Observacao")]);
        ColumnInfo[] columns =
        [
            Identity(0, "Id"),
            Origin(1, "Cpf", typeof(string)),
            Origin(2, "Observacao", typeof(string)),
            Origin(3, "Descricao", typeof(string)),
            Origin(4, "Ativo", typeof(bool)),
            Origin(5, "DataNascimento", typeof(DateTime)),
            Origin(6, "Valor", typeof(decimal)),
        ];

        ColumnDecision[] decisions = new ColumnClassifier(_transformers, rules, UnclassifiedBehavior.Block).Classify(columns);

        Assert.Equal(
            [
                "#0 Pass (InternalKey)",
                "#1 Transform (ColumnName)",
                "#2 Scan (Explicit)",
                "#3 Block (Policy)",
                "#4 Pass (Explicit)",
                "#5 Block (Policy)",
                "#6 Block (Policy)",
            ],
            decisions.Select(d => d.ToString()));
    }

    [Fact]
    public void Explicita_VenceAProtecaoDeChave()
    {
        var rules = new ColumnRuleSet([ColumnRule.Transform("Clientes.IdCliente", "cpf")]);

        ColumnDecision decision = new ColumnClassifier(_transformers, rules).Classify(Origin(0, "IdCliente", typeof(long)));

        Assert.Equal("#0 Transform (Explicit)", decision.ToString());
        Assert.Same(_transformers[DocumentType.Cpf], Assert.Single(decision.Transformers));
    }

    [Theory]
    [InlineData(nameof(UnclassifiedBehavior.Pass))]
    [InlineData(nameof(UnclassifiedBehavior.Block))]
    public void SchemaNaoInformado_RegrasDeTiposDiferentes_Bloqueia(string policy)
    {
        var rules = new ColumnRuleSet(
        [
            ColumnRule.Transform("dbo.Clientes.campo", "cpf"),
            ColumnRule.Transform("auditoria.Clientes.campo", "cnpj"),
            ColumnRule.Transform("dbo.Clientes.outro", "cpf"),
            ColumnRule.Transform("auditoria.Clientes.outro", "CPF"),
        ]);
        var classifier = new ColumnClassifier(_transformers, rules, Enum.Parse<UnclassifiedBehavior>(policy));

        Assert.Equal("#0 Block (Explicit)", classifier.Classify(WithoutSchema("campo")).ToString());
        Assert.Equal("#0 Transform (Explicit)", classifier.Classify(WithoutSchema("outro")).ToString());
        Assert.Equal("#0 Transform (Explicit)", classifier.Classify(Origin(0, "campo", typeof(long))).ToString());

        static ColumnInfo WithoutSchema(string column) =>
            new(0, column, typeof(long)) { BaseColumnName = column, BaseTableName = "Clientes" };
    }

    [Fact]
    public void Explicita_VenceAHeuristica()
    {
        var rules = new ColumnRuleSet([ColumnRule.Ignore("Clientes.Nome"), ColumnRule.Scan("Clientes.Email")]);
        var classifier = new ColumnClassifier(_transformers, rules);

        Assert.Equal("#0 Pass (Explicit)", classifier.Classify(Origin(0, "Nome", typeof(string))).ToString());
        Assert.Equal("#0 Scan (Explicit)", classifier.Classify(Origin(0, "Email", typeof(string))).ToString());
    }

    [Fact]
    public void Explicita_ComTipoProprio_UsaOTransformadorRegistrado()
    {
        var rules = new ColumnRuleSet([ColumnRule.Transform("Alunos.Ra", "MATRICULA")]);
        Assert.True(_transformers.TryGet("matricula", out IValueTransformer? custom));

        ColumnDecision decision = new ColumnClassifier(_transformers, rules).Classify(Origin(0, "Ra", typeof(string), "Alunos"));

        Assert.Same(custom, Assert.Single(decision.Transformers));
    }

    [Fact]
    public void Explicita_ComTipoDesconhecido_LancaNaConstrucao()
    {
        var rules = new ColumnRuleSet([ColumnRule.Transform("Clientes.Rg", "rg")]);

        Assert.Throws<ArgumentException>(() => new ColumnClassifier(_transformers, rules));
    }

    [Fact]
    public void CpfOuCnpj_TentaCpfAntes()
    {
        ColumnDecision decision = new ColumnClassifier(_transformers).Classify(Origin(0, "CpfCnpj", typeof(string)));

        Assert.Equal([_transformers[DocumentType.Cpf], _transformers[DocumentType.Cnpj]], decision.Transformers);
    }

    [Fact]
    public void Heuristica_UsaAOrigemEDepoisOAlias()
    {
        var classifier = new ColumnClassifier(_transformers);
        var aliasedCpf = new ColumnInfo(0, "documento_valor", typeof(string)) { BaseColumnName = "cpf" };
        var cpfByAlias = new ColumnInfo(0, "cpf", typeof(string)) { BaseColumnName = "valor" };

        Assert.Same(_transformers[DocumentType.Cpf], Assert.Single(classifier.Classify(aliasedCpf).Transformers));
        Assert.Same(_transformers[DocumentType.Cpf], Assert.Single(classifier.Classify(cpfByAlias).Transformers));
    }

    [Fact]
    public void AliasDeId_NaoProtegeUmaColunaDeTelefone()
    {
        var aliased = new ColumnInfo(0, "id", typeof(string)) { BaseColumnName = "telefone" };

        Assert.Equal("#0 Transform (ColumnName)", new ColumnClassifier(_transformers).Classify(aliased).ToString());
    }

    [Fact]
    public void ColunaCalculadaSemOrigem_TextoVaiParaAVarredura()
    {
        var computed = new ColumnInfo(0, string.Empty, typeof(string));

        Assert.Equal("#0 Scan (TextScan)", new ColumnClassifier(_transformers).Classify(computed).ToString());
    }

    [Fact]
    public void NomesRepetidos_CadaPosicaoTemSuaDecisao()
    {
        ColumnInfo[] columns = [Origin(0, "cpf", typeof(string), "Clientes"), Origin(1, "cpf", typeof(string), "Pedidos")];

        ColumnDecision[] decisions = new ColumnClassifier(_transformers).Classify(columns);

        Assert.Equal(["#0 Transform (ColumnName)", "#1 Transform (ColumnName)"], decisions.Select(d => d.ToString()));
    }

    [Fact]
    public void ColunasForaDeOrdem_Lanca() =>
        Assert.Throws<ArgumentException>(() => new ColumnClassifier(_transformers).Classify(
            [new ColumnInfo(1, "a", typeof(string)), new ColumnInfo(0, "b", typeof(string))]));

    [Fact]
    public void PoliticaDesconhecida_Lanca() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ColumnClassifier(_transformers, null, (UnclassifiedBehavior)7));

    [Fact]
    public void ResultadoVazio_DevolveVazio() =>
        Assert.Empty(new ColumnClassifier(_transformers).Classify([]));

    [Fact]
    public void NomeDeIdComDadoPessoal_ETransformado_ComESemOrigem_EmQualquerPolitica()
    {
        (string Word, DocumentType Type)[] words =
        [
            ("cpf", DocumentType.Cpf),
            ("cnpj", DocumentType.Cnpj),
            ("telefone", DocumentType.Phone),
            ("email", DocumentType.Email),
            ("nome", DocumentType.Name),
            ("documento", DocumentType.Cpf),
        ];

        foreach (UnclassifiedBehavior policy in Enum.GetValues<UnclassifiedBehavior>())
        {
            var classifier = new ColumnClassifier(_transformers, null, policy);
            foreach ((string word, DocumentType type) in words)
            {
                foreach (string name in new[] { $"id_{word}", $"{word}_id", $"fk_{word}" })
                {
                    ColumnInfo[] columns = [new(0, name, typeof(string)), Origin(0, name, typeof(string))];
                    Assert.All(columns, column =>
                    {
                        ColumnDecision decision = classifier.Classify(column);
                        Assert.Equal("#0 Transform (ColumnName)", decision.ToString());
                        Assert.Same(_transformers[type], decision.Transformers[0]);
                    });
                }
            }
        }
    }

    [Fact]
    public void ChavesInternas_NuncaSaoTransformadas_EmNenhumaPolitica()
    {
        string[] words = ["cliente", "pedido", "produto", "cidade", "tipo_telefone", "nome_produto"];
        Type[] types = [typeof(int), typeof(long), typeof(string), typeof(Guid)];
        var pass = new ColumnClassifier(_transformers);
        var block = new ColumnClassifier(_transformers, null, UnclassifiedBehavior.Block);

        Gen.Select(Gen.OneOfConst(words), Gen.OneOfConst(types), Gen.Bool).Sample((word, type, prefix) =>
        {
            var column = new ColumnInfo(0, prefix ? $"id_{word}" : $"{word}_id", type);

            Assert.Equal("#0 Pass (InternalKey)", pass.Classify(column).ToString());

            // Bloqueando, o nome só vale quando vem da origem; o tipo de chave vale sempre.
            string withoutOrigin = type == typeof(Guid) ? "#0 Pass (InternalKey)" : "#0 Block (Policy)";
            Assert.Equal(withoutOrigin, block.Classify(column).ToString());
            Assert.Equal("#0 Pass (InternalKey)", block.Classify(Origin(0, column.Name, type)).ToString());
        });
    }

    [Theory]
    [InlineData("Id", typeof(long))]
    [InlineData("Id", typeof(string))]
    [InlineData("codigo_interno", typeof(long))]
    [InlineData("observacao", typeof(long))]
    [InlineData("observacao", typeof(string))]
    public void Bloquear_SemOrigem_ONomeNaoLiberaAColuna(string alias, Type type)
    {
        // SELECT Cpf AS Id, Cpf AS codigo_interno, Nome AS observacao, sem a origem do provedor.
        var rules = new ColumnRuleSet([ColumnRule.Ignore("codigo_interno"), ColumnRule.Scan("observacao")]);
        var column = new ColumnInfo(0, alias, type);

        Assert.Equal(
            "#0 Block (Policy)",
            new ColumnClassifier(_transformers, rules, UnclassifiedBehavior.Block).Classify(column).ToString());
        Assert.NotEqual(ColumnAction.Block, new ColumnClassifier(_transformers, rules).Classify(column).Action);
    }

    [Fact]
    public void Bloquear_SemOrigem_IdentityETipoDeChavePassam()
    {
        var classifier = new ColumnClassifier(_transformers, null, UnclassifiedBehavior.Block);

        Assert.Equal("#0 Pass (InternalKey)", classifier.Classify(new ColumnInfo(0, "Id", typeof(int)) { IsIdentity = true }).ToString());
        Assert.Equal("#0 Pass (InternalKey)", classifier.Classify(new ColumnInfo(0, "Codigo", typeof(Guid))).ToString());
    }

    [Fact]
    public void Bloquear_SemOrigem_ORestoDaClassificacaoContinua()
    {
        var rules = new ColumnRuleSet([ColumnRule.Transform("valor", "cpf"), ColumnRule.Ignore("cpf"), ColumnRule.Scan("email")]);
        var classifier = new ColumnClassifier(_transformers, rules, UnclassifiedBehavior.Block);

        Assert.Equal("#0 Transform (Explicit)", classifier.Classify(new ColumnInfo(0, "valor", typeof(long))).ToString());
        Assert.Equal("#0 Transform (ColumnName)", classifier.Classify(new ColumnInfo(0, "cpf", typeof(long))).ToString());
        Assert.Equal("#0 Transform (ColumnName)", classifier.Classify(new ColumnInfo(0, "email", typeof(string))).ToString());
    }

    private static ColumnInfo Origin(int ordinal, string column, Type type, string table = "Clientes") =>
        new(ordinal, column, type) { BaseColumnName = column, BaseTableName = table, BaseSchemaName = "dbo" };

    private static ColumnInfo Identity(int ordinal, string column) =>
        new(ordinal, column, typeof(int))
        {
            BaseColumnName = column,
            BaseTableName = "Clientes",
            BaseSchemaName = "dbo",
            IsIdentity = true,
        };

    private sealed class FixedTransformer(string type) : IValueTransformer
    {
        public string Type { get; } = type;

        public bool TryTransform(ReadOnlySpan<char> value, ValueKind kind, [NotNullWhen(true)] out string? substitute)
        {
            substitute = new string('X', value.Length);
            return true;
        }
    }
}
