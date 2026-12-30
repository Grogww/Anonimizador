using Anonimizador.Classification;
using Anonimizador.Classification.Columns;
using Anonimizador.Tests.Transformation;
using Anonimizador.Transformation;

namespace Anonimizador.Tests.Classification;

/// <summary>Todas as combinações de nome de ID, tipo CLR, origem e política contra a tabela de decisão do README.</summary>
public sealed class KeyNamedColumnMatrixTests : IDisposable
{
    private readonly TransformerSet _transformers = new(ReferenceSubstitutes.MasterKey);

    public void Dispose() => _transformers.Dispose();

    /// <summary>As grafias de um nome de ID; <c>{0}</c> é a palavra em minúsculas e <c>{1}</c>, em Pascal.</summary>
    public static TheoryData<string> Forms =>
    [
        "id_{0}", "{0}_id", "Id{1}", "{1}Id", "{1}ID", "ID{1}", "pk_{0}", "{0}_pk", "FK_{0}", "fk{1}", "{0}_uuid", "guid_{0}",
        "{0}-id", "{0} id", "{0}_id_2", "{1}Id2", "id_{0}_cliente", "fk_cliente_{0}", "id_{0}_id",
    ];

    [Theory]
    [MemberData(nameof(Forms))]
    public void Decisao_SegueATabela(string form)
    {
        (string Word, string Pascal, DocumentType? Type)[] words =
        [
            ("cpf", "Cpf", DocumentType.Cpf),
            ("cnpj", "Cnpj", DocumentType.Cnpj),
            ("telefone", "Telefone", DocumentType.Phone),
            ("celular", "Celular", DocumentType.Phone),
            ("email", "Email", DocumentType.Email),
            ("nome", "Nome", DocumentType.Name),
            ("documento", "Documento", DocumentType.Cpf),
            ("pedido", "Pedido", null),
            ("tipo_cpf", "TipoCpf", null),
        ];
        Type[] wide = [typeof(long), typeof(ulong), typeof(decimal), typeof(long?), typeof(decimal?)];
        Type[] narrow = [typeof(byte), typeof(short), typeof(int), typeof(uint), typeof(int?)];
        Type[] text = [typeof(string), typeof(char[])];
        Type[] others = [typeof(DateTime), typeof(bool), typeof(double), typeof(byte[])];

        foreach ((string word, string pascal, DocumentType? type) in words)
        {
            string name = form.Replace("{0}", word, StringComparison.Ordinal).Replace("{1}", pascal, StringComparison.Ordinal);
            foreach (Type clr in (Type[])[.. wide, .. narrow, .. text, .. others])
            {
                bool transforms = type is not null
                    && (text.Contains(clr) || (wide.Contains(clr) && (word is "cpf" or "cnpj")));
                foreach (bool origin in new[] { true, false })
                {
                    foreach (UnclassifiedBehavior policy in Enum.GetValues<UnclassifiedBehavior>())
                    {
                        var column = new ColumnInfo(0, name, clr) { BaseColumnName = origin ? name : null };
                        ColumnDecision decision = new ColumnClassifier(_transformers, null, policy).Classify(column);

                        string expected = transforms ? "#0 Transform (ColumnName)"
                            : origin || policy == UnclassifiedBehavior.Pass ? "#0 Pass (InternalKey)"
                            : "#0 Block (Policy)";
                        Assert.True(expected == decision.ToString(), $"{name} {clr.Name} origem={origin} {policy}: {decision}, esperado {expected}");
                        if (transforms)
                        {
                            Assert.Same(_transformers[type!.Value], decision.Transformers[0]);
                        }
                    }
                }
            }

            // O que o banco informa vale mais que o nome.
            Assert.Equal(ColumnAction.Pass, new ColumnClassifier(_transformers).Classify(new ColumnInfo(0, name, typeof(Guid))).Action);
            Assert.Equal(
                ColumnAction.Pass,
                new ColumnClassifier(_transformers).Classify(new ColumnInfo(0, name, typeof(long)) { IsIdentity = true }).Action);
        }
    }

    /// <summary>O alias só acrescenta proteção: não desliga a do nome de origem, nem vira a de uma chave.</summary>
    [Theory]
    [InlineData("cpf_id", "Id", typeof(string), "Transform")]
    [InlineData("cpf_id", "IdCliente", typeof(long), "Transform")]
    [InlineData("id_email", "codigo", typeof(string), "Transform")]
    [InlineData("codigo", "cpf_id", typeof(string), "Transform")]
    [InlineData("codigo", "cpf_id", typeof(long), "Transform")]
    [InlineData("IdCliente", "cpf", typeof(int), "Pass")]
    [InlineData("IdTelefone", "telefone", typeof(long), "Pass")]
    public void OrigemEAlias(string origin, string alias, Type type, string expected)
    {
        foreach (UnclassifiedBehavior policy in Enum.GetValues<UnclassifiedBehavior>())
        {
            var column = new ColumnInfo(0, alias, type) { BaseColumnName = origin };
            Assert.Equal(expected, new ColumnClassifier(_transformers, null, policy).Classify(column).Action.ToString());
        }
    }
}
