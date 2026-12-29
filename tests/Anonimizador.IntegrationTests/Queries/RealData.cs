using System.Globalization;

namespace Anonimizador.IntegrationTests.Queries;

/// <summary>Uma pessoa fictícia que faz o papel de dado real.</summary>
public sealed record Person(string Name, long Cpf, string MaskedCpf);

/// <summary>Os dados que não podem sair e a busca por eles num valor devolvido.</summary>
public static class RealData
{
    /// <summary>Nomes fora dos dicionários da biblioteca, para um substituto nunca coincidir com eles.</summary>
    public static IReadOnlyList<Person> People { get; } =
    [
        new("Valdirene Quaresma", 52998224725, "529.982.247-25"),
        new("Gumercindo Tramontina", 11144477735, "111.444.777-35"),
    ];

    /// <summary>Se o valor contém parte do nome ou os nove primeiros dígitos do CPF de alguém.</summary>
    public static bool AppearsIn(object value)
    {
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        string digits = string.Concat(text.Where(char.IsAsciiDigit));
        return People.Any(person =>
            person.Name.Split(' ').Any(part => text.Contains(part, StringComparison.OrdinalIgnoreCase))
            || digits.Contains(person.MaskedCpf.Replace(".", string.Empty, StringComparison.Ordinal)[..9], StringComparison.Ordinal));
    }
}
