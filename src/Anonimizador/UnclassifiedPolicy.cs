namespace Anonimizador;

/// <summary>O que fazer com as colunas que nenhuma regra nem a heurística por nome classificou.</summary>
/// <remarks>
/// Vale também para o valor de uma coluna classificada que não é do tipo dela (um CPF com dígito verificador
/// errado, um documento no meio de outro texto). Com <see cref="Block"/>, ele sai como <see cref="DBNull"/>. Com
/// <see cref="Pass"/>, se for texto, é varrido e sai com os dados detectados trocados e o resto como está; se
/// não for, passa como está. Texto vazio ou só com espaços passa nas duas.
/// </remarks>
public enum UnclassifiedPolicy
{
    /// <summary>
    /// Passar (padrão): as colunas de texto são varridas em busca de dados pessoais; as demais passam
    /// intactas.
    /// </summary>
    Pass,

    /// <summary>
    /// Bloquear: nada que não tenha sido classificado como seguro sai. Só passam as chaves internas e as
    /// colunas ignoradas por configuração; as demais saem como <see cref="DBNull"/>, e só são varridas as
    /// colunas configuradas para varredura.
    /// </summary>
    /// <remarks>
    /// <para>
    /// O nome da coluna só a libera quando o provedor informa a origem dela; sem isso, o nome pode ser um
    /// alias (<c>Cpf AS Id</c>). Sem origem, chaves reconhecidas só pelo nome saem como <see cref="DBNull"/>, e
    /// <see cref="AnonymizerBuilder.IgnoreColumn"/> e <see cref="AnonymizerBuilder.ScanColumn"/> não se
    /// aplicam. Colunas identity, <see cref="Guid"/> e de tipo de chave continuam passando.
    /// </para>
    /// <para>
    /// SqlClient e Npgsql só informam a origem quando a consulta é executada com
    /// <see cref="System.Data.CommandBehavior.KeyInfo"/>; expressões nunca têm origem. O SQLite, num
    /// <c>UNION ALL</c>, informa só a origem do primeiro <c>SELECT</c>: os valores dos demais podem sair
    /// com a classificação errada.
    /// </para>
    /// <para>
    /// No PostgreSQL, a origem de uma coluna de view é a própria view: uma view que renomeie <c>cpf</c> para
    /// <c>id_x</c> libera o valor. Configure essas colunas com <see cref="AnonymizerBuilder.TransformColumn"/>.
    /// </para>
    /// </remarks>
    Block,
}
