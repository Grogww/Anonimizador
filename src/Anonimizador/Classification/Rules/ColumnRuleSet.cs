using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using Anonimizador.Classification.Columns;

namespace Anonimizador.Classification.Rules;

/// <summary>As regras explícitas, procuradas da mais específica para a mais geral.</summary>
/// <remarks>
/// <para>
/// Quando o provedor informa a origem da coluna, a busca usa <c>schema.tabela.coluna</c>,
/// <c>tabela.coluna</c> e <c>coluna</c> da origem, nessa ordem; só depois tenta o nome no resultado (o
/// alias). Pelo alias, valem apenas regras de transformação: um alias, que quem escreve a consulta escolhe,
/// nunca desliga a anonimização de uma coluna identificada pela origem.
/// </para>
/// <para>
/// Quando o provedor informa a tabela mas não o schema (SqlClient, SQLite), uma transformação para
/// <c>schema.tabela.coluna</c> casa só pela tabela e pela coluna, antes das regras mais gerais. As de ignorar
/// e de varrer não: liberariam a tabela de mesmo nome em outro schema. Transformações de tipos diferentes
/// para a mesma tabela e coluna são ambíguas (<see cref="IsAmbiguous"/>).
/// </para>
/// <para>
/// Sem origem, a única busca é pelo nome no resultado, com qualquer tipo de regra; o
/// <see cref="ColumnClassifier"/> descarta as de ignorar e de varrer quando a política é bloquear.
/// </para>
/// <para>O conjunto não muda depois de criado e pode ser usado por várias threads ao mesmo tempo.</para>
/// </remarks>
internal sealed class ColumnRuleSet
{
    private readonly FrozenDictionary<string, ColumnRule> _byTarget;

    /// <summary>As transformações com schema, por <c>tabela.coluna</c>; nulo quando os tipos divergem.</summary>
    private readonly FrozenDictionary<string, ColumnRule?> _transformsWithoutSchema;

    /// <summary>Indexa as regras pelo alvo.</summary>
    /// <exception cref="ArgumentException">Regra nula ou duas regras para o mesmo alvo.</exception>
    public ColumnRuleSet(IEnumerable<ColumnRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var byTarget = new Dictionary<string, ColumnRule>(StringComparer.OrdinalIgnoreCase);
        var withoutSchema = new Dictionary<string, ColumnRule?>(StringComparer.OrdinalIgnoreCase);
        foreach (ColumnRule rule in rules)
        {
            if (rule is null)
            {
                throw new ArgumentException("A lista de regras contém um item nulo.", nameof(rules));
            }

            if (!byTarget.TryAdd(rule.Target.Key, rule))
            {
                throw new ArgumentException($"Há mais de uma regra para a coluna '{rule.Target}'.", nameof(rules));
            }

            if (rule.Kind == ColumnRuleKind.Transform && rule.Target.Parts is [_, var table, var column])
            {
                string key = ColumnTarget.BuildKey(table, column);
                bool sameType = !withoutSchema.TryGetValue(key, out ColumnRule? other)
                    || string.Equals(other?.Type, rule.Type, StringComparison.OrdinalIgnoreCase);
                withoutSchema[key] = sameType ? rule : null;
            }
        }

        _byTarget = byTarget.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        _transformsWithoutSchema = withoutSchema.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Um conjunto sem regras.</summary>
    public static ColumnRuleSet Empty { get; } = new([]);

    /// <summary>As regras do conjunto.</summary>
    public IEnumerable<ColumnRule> Rules => _byTarget.Values;

    /// <summary>
    /// Se o provedor não informou o schema e há transformações de tipos diferentes para a mesma tabela e
    /// coluna em schemas distintos: não há como saber qual vale.
    /// </summary>
    public bool IsAmbiguous(ColumnInfo column)
    {
        ArgumentNullException.ThrowIfNull(column);
        return TryGetWithoutSchema(column, out ColumnRule? rule) && rule is null;
    }

    /// <summary>A regra que se aplica à coluna, se houver.</summary>
    public bool TryMatch(ColumnInfo column, [NotNullWhen(true)] out ColumnRule? rule)
    {
        ArgumentNullException.ThrowIfNull(column);

        if (!column.HasOrigin)
        {
            return TryGet(out rule, column.Name);
        }

        string name = column.BaseColumnName!.Trim();
        string? table = Blank(column.BaseTableName);
        string? schema = Blank(column.BaseSchemaName);

        if (table is not null && schema is not null && TryGet(out rule, schema, table, name))
        {
            return true;
        }

        if (TryGetWithoutSchema(column, out rule) && rule is not null)
        {
            return true;
        }

        if (table is not null && TryGet(out rule, table, name))
        {
            return true;
        }

        if (TryGet(out rule, name))
        {
            return true;
        }

        if (TryGet(out rule, column.Name) && rule.Kind == ColumnRuleKind.Transform)
        {
            return true;
        }

        rule = null;
        return false;
    }

    private bool TryGetWithoutSchema(ColumnInfo column, out ColumnRule? rule)
    {
        rule = null;
        return column.HasOrigin
            && Blank(column.BaseSchemaName) is null
            && Blank(column.BaseTableName) is { } table
            && _transformsWithoutSchema.TryGetValue(ColumnTarget.BuildKey(table, column.BaseColumnName!.Trim()), out rule);
    }

    private bool TryGet([NotNullWhen(true)] out ColumnRule? rule, params string[] parts) =>
        _byTarget.TryGetValue(ColumnTarget.BuildKey(parts), out rule);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
