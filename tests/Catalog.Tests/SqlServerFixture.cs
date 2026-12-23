using Catalog.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;

namespace Catalog.Tests;

/// <summary>Testler için geçici bir SQL Server 2022 container'ı açar, testler bitince siler.</summary>
public class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
            .WithEnvironment("MSSQL_MEMORY_LIMIT_MB", "1536")
            .Build();

    /// <summary>Uygulamanın kendisi: testler gerçek HTTP isteği gönderir.</summary>
    public WebApplicationFactory<Program> App { get; private set; } = null!;

    /// <summary>Aynı veritabanını kullanan ikinci kopya: eş zamanlılık testleri istekleri ikisine dağıtır.</summary>
    public WebApplicationFactory<Program> SecondApp { get; private set; } = null!;

    public string DataDirectory { get; } = Directory.CreateTempSubdirectory("catalog-tests-").FullName;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        App = CreateApp();
        App.CreateClient(); // Uygulamayı başlatır, şema bu sırada oluşur.
        SecondApp = CreateApp();
    }

    private WebApplicationFactory<Program> CreateApp() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host => host
            .UseSetting("ConnectionStrings:Catalog", ConnectionString("Catalog"))
            .UseSetting("DataDirectory", DataDirectory));

    public async Task DisposeAsync()
    {
        await SecondApp.DisposeAsync();
        await App.DisposeAsync();
        await _container.DisposeAsync();
        Directory.Delete(DataDirectory, recursive: true);
    }

    public CatalogDbContext CreateContext(string database = "Catalog") =>
        new(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlServer(ConnectionString(database)).Options);

    private string ConnectionString(string database) =>
        new SqlConnectionStringBuilder(_container.GetConnectionString()) { InitialCatalog = database }
            .ConnectionString;
}

[CollectionDefinition("sql")]
public class SqlServerCollection : ICollectionFixture<SqlServerFixture>;
