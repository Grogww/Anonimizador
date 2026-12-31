using System.Collections.Frozen;
using Anonimizador.Classification.Columns;

namespace Anonimizador.Classification.Rules;

/// <summary>Reconhece as chaves internas do sistema, que passam intactas e mantêm os relacionamentos.</summary>
/// <remarks>
/// <para>
/// É chave interna a coluna identity ou de autoincremento, a de tipo <see cref="Guid"/> (ou declarada como
/// <c>uniqueidentifier</c>, <c>uuid</c> ou <c>rowversion</c>) e a que tem nome de ID: começa ou termina com
/// <c>id</c>, <c>pk</c>, <c>fk</c>, <c>uuid</c> ou <c>guid</c> (<c>id_usuario</c>, <c>cliente_id</c>,
/// <c>ClienteId</c>). O nome usado é o de origem, quando o provedor o informa, para que
/// um alias como <c>telefone AS id</c> não desligue a anonimização. Sem origem, o nome pode ser um alias:
/// <see cref="HasKeyType"/> diz se a coluna é chave sem depender dele.
/// </para>
/// <para>
/// O nome de ID não basta quando também indica um dado pessoal que a coluna comporta: <c>cpf_id</c> e
/// <c>id_email</c> de texto e <c>IdCpf</c> <see cref="long"/> não são chaves internas, mas um
/// <c>IdTelefone</c> inteiro é (<see cref="ColumnNameHeuristic.TryMatchKeyName"/>). O que o banco informa
/// (identity, tipo de chave) vale sempre.
/// </para>
/// <para>
/// Ser chave primária não basta: um CPF pode ser chave natural, e o FF1, por ser bijetor, mantém a
/// unicidade e as junções depois da transformação. Uma regra explícita tem precedência sobre esta proteção.
/// </para>
/// </remarks>
internal static class InternalKeyGuard
{
    private static readonly FrozenSet<string> KeyTokens =
        new[] { "id", "pk", "fk", "uuid", "guid" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> KeyTypeNames =
        new[] { "uniqueidentifier", "uuid", "rowversion" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Se a coluna é uma chave interna do sistema.</summary>
    public static bool IsInternalKey(ColumnInfo column) =>
        HasKeyType(column)
        || (HasKeyName(ColumnNameTokens.Split(column.IdentifyingName))
            && !ColumnNameHeuristic.TryMatchKeyName(column.IdentifyingName, column.DataType, out _));

    /// <summary>Se a coluna é chave pelo que o banco informa (identity ou tipo), qualquer que seja o nome.</summary>
    public static bool HasKeyType(ColumnInfo column)
    {
        ArgumentNullException.ThrowIfNull(column);

        if (column.IsIdentity)
        {
            return true;
        }

        Type plain = Nullable.GetUnderlyingType(column.DataType) ?? column.DataType;
        if (plain == typeof(Guid))
        {
            return true;
        }

        return column.DataTypeName is { } typeName && KeyTypeNames.Contains(typeName.Trim());
    }

    /// <summary>Se a parte do nome indica uma chave (<c>id</c>, <c>pk</c>, <c>fk</c>, <c>uuid</c>, <c>guid</c>).</summary>
    public static bool IsKeyToken(string token) => KeyTokens.Contains(token);

    /// <summary>Se as partes do nome indicam um ID; dígitos no fim (<c>cliente_id_2</c>) não contam.</summary>
    public static bool HasKeyName(IReadOnlyList<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        int last = tokens.Count - 1;
        while (last >= 0 && char.IsAsciiDigit(tokens[last][0]))
        {
            last--;
        }

        return last >= 0 && (KeyTokens.Contains(tokens[0]) || KeyTokens.Contains(tokens[last]));
    }
}
