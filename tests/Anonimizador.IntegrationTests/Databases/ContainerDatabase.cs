using System.Data.Common;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Anonimizador.IntegrationTests.Databases;

/// <summary>Um banco num contêiner Docker.</summary>
/// <remarks>
/// Sem Docker, os testes são pulados numa máquina de desenvolvimento e falham na CI (variável <c>CI</c>, que o
/// GitHub Actions define). Com o Docker ligado, qualquer erro ao subir o banco é falha nos dois casos.
/// </remarks>
public abstract class ContainerDatabase<TContainer> : TestDatabase
    where TContainer : class, IDatabaseContainer
{
    private TContainer? _container;

    private static bool IsCi =>
        string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Configura o contêiner, sem iniciá-lo.</summary>
    protected abstract TContainer Build();

    /// <summary>Uma conexão fechada com o banco do contêiner.</summary>
    protected abstract DbConnection Connect(string connectionString);

    protected sealed override async Task<DbConnection?> StartAsync()
    {
        try
        {
            _container = Build();
            await _container.StartAsync();
        }
        catch (DockerUnavailableException) when (!IsCi)
        {
            Unavailable = "O Docker não está disponível: inicie-o para testar com este banco.";
            return null;
        }

        return Connect(_container.GetConnectionString());
    }

    protected sealed override ValueTask StopAsync() => _container?.DisposeAsync() ?? ValueTask.CompletedTask;
}
