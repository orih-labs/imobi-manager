using ImobiManager.Api.Data;
using ImobiManager.Api.Domain;
using ImobiManager.Api.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ImobiManager.Api.Tests.Integration;

/// <summary>
/// Production startup must never seed demo data and must not need CREATE DATABASE
/// privileges; the initial Admin comes only from Bootstrap__AdminEmail/Password.
/// </summary>
public class ProductionStartupTests : IAsyncLifetime
{
    private const string ValidPassword = "Bootstrap-Pass1!";
    private readonly string _database = "imobi_prod_test_" + Guid.NewGuid().ToString("N")[..12];
    private readonly string _storageRoot =
        Path.Combine(Path.GetTempPath(), "imobi-seed-" + Guid.NewGuid().ToString("N")[..12]);

    private string ConnectionString => new NpgsqlConnectionStringBuilder(ApiFixture.BaseConnectionString)
    {
        Database = _database
    }.ConnectionString;

    // In production the database is provisioned outside the application (restricted user).
    public async Task InitializeAsync() =>
        await ExecuteOnAdminDbAsync($"CREATE DATABASE \"{_database}\"");

    public async Task DisposeAsync()
    {
        try
        {
            await ExecuteOnAdminDbAsync($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)");
        }
        finally
        {
            if (Directory.Exists(_storageRoot)) Directory.Delete(_storageRoot, recursive: true);
        }
    }

    private static async Task ExecuteOnAdminDbAsync(string sql)
    {
        var admin = new NpgsqlConnectionStringBuilder(ApiFixture.BaseConnectionString) { Database = "postgres" };
        await using var conn = new NpgsqlConnection(admin.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<bool> DatabaseExistsAsync(string database)
    {
        var admin = new NpgsqlConnectionStringBuilder(ApiFixture.BaseConnectionString) { Database = "postgres" };
        await using var conn = new NpgsqlConnection(admin.ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM pg_database WHERE datname = @nome", conn);
        cmd.Parameters.AddWithValue("nome", database);
        return await cmd.ExecuteScalarAsync() is not null;
    }

    private static IHostEnvironment Environment(string name) => new FakeEnvironment(name);

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "ImobiManager.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private ServiceProvider BuildServices(string? bootstrapPassword, string? bootstrapEmail = null,
        string? adminNome = null, string? seedAdminPassword = null)
    {
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:Database"] = ConnectionString };
        if (bootstrapPassword != null) settings["Bootstrap:AdminPassword"] = bootstrapPassword;
        if (bootstrapEmail != null) settings["Bootstrap:AdminEmail"] = bootstrapEmail;
        if (adminNome != null) settings["Bootstrap:AdminNome"] = adminNome;
        if (seedAdminPassword != null) settings["Seed:AdminPassword"] = seedAdminPassword;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(ConnectionString));
        services.AddSingleton<IFileStorage>(new LocalDiskStorage(Microsoft.Extensions.Options.Options.Create(
            new StorageOptions { LocalRoot = _storageRoot })));
        return services.BuildServiceProvider();
    }

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);

    [Fact]
    public async Task Production_applies_migrations_without_demo_seed()
    {
        using (var services = BuildServices(ValidPassword))
            await DbInitializer.InitializeAsync(services, Environment("Production"));

        using var db = NewContext();
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
        Assert.Single(await db.Usuarios.ToListAsync());
        Assert.Empty(await db.Pessoas.ToListAsync());
        Assert.Empty(await db.Imoveis.ToListAsync());
        Assert.Empty(await db.Contratos.ToListAsync());
        Assert.Empty(await db.Clausulas.ToListAsync());
    }

    [Fact]
    public async Task Production_bootstrap_fails_fast_when_the_password_is_missing()
    {
        using var services = BuildServices(bootstrapPassword: null);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DbInitializer.InitializeAsync(services, Environment("Production")));
        Assert.Contains("Bootstrap__AdminPassword", ex.Message);
    }

    [Fact]
    public async Task Production_restarts_without_the_bootstrap_password_once_an_admin_exists()
    {
        using (var first = BuildServices(ValidPassword))
            await DbInitializer.InitializeAsync(first, Environment("Production"));

        using (var restart = BuildServices(bootstrapPassword: null))
            await DbInitializer.InitializeAsync(restart, Environment("Production"));

        using var db = NewContext();
        Assert.Single(await db.Usuarios.ToListAsync());
    }

    [Fact]
    public async Task Production_bootstraps_single_admin_from_environment_and_is_idempotent()
    {
        using (var services = BuildServices(ValidPassword, "ops@imobiliaria.local"))
            await DbInitializer.InitializeAsync(services, Environment("Production"));

        using (var db = NewContext())
        {
            var admin = Assert.Single(await db.Usuarios.ToListAsync());
            Assert.Equal(UsuarioRole.Admin, admin.Role);
            Assert.Equal("ops@imobiliaria.local", admin.Email);
            Assert.True(BCrypt.Net.BCrypt.Verify(ValidPassword, admin.SenhaHash));
        }

        // A second boot (even with a different password) must not duplicate or overwrite.
        using (var services = BuildServices("Other-Pass456!"))
            await DbInitializer.InitializeAsync(services, Environment("Production"));

        using (var db = NewContext())
            Assert.Single(await db.Usuarios.ToListAsync());
    }

    [Fact]
    public async Task Production_bootstrap_falls_back_to_defaults_when_env_values_are_blank()
    {
        using (var services = BuildServices(ValidPassword, bootstrapEmail: "", adminNome: "   "))
            await DbInitializer.InitializeAsync(services, Environment("Production"));

        using var db = NewContext();
        var admin = Assert.Single(await db.Usuarios.ToListAsync());
        Assert.Equal("admin@imobiliaria.local", admin.Email);
        Assert.Equal("Administrador", admin.Nome);
    }

    [Fact]
    public async Task Production_bootstrap_lowercases_the_admin_email()
    {
        using (var services = BuildServices(ValidPassword, "Ops@Imobiliaria.Local"))
            await DbInitializer.InitializeAsync(services, Environment("Production"));

        using var db = NewContext();
        var admin = Assert.Single(await db.Usuarios.ToListAsync());
        Assert.Equal("ops@imobiliaria.local", admin.Email);
    }

    [Fact]
    public async Task Production_bootstrap_rejects_an_invalid_admin_email()
    {
        using var services = BuildServices(ValidPassword, "not-an-email");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DbInitializer.InitializeAsync(services, Environment("Production")));
        Assert.Contains("Bootstrap__AdminEmail", ex.Message);
    }

    [Fact]
    public async Task Production_bootstrap_accepts_a_password_at_the_minimum_length()
    {
        const string twelve = "Abcdefgh12!x"; // 12 chars, exactly SenhaMinLength
        using (var services = BuildServices(twelve, "ops@imobiliaria.local"))
            await DbInitializer.InitializeAsync(services, Environment("Production"));

        using var db = NewContext();
        var admin = Assert.Single(await db.Usuarios.ToListAsync());
        Assert.True(BCrypt.Net.BCrypt.Verify(twelve, admin.SenhaHash));
    }

    [Fact]
    public async Task Production_bootstrap_trims_surrounding_whitespace_from_the_password()
    {
        using (var services = BuildServices(ValidPassword + " \r\n", "ops@imobiliaria.local"))
            await DbInitializer.InitializeAsync(services, Environment("Production"));

        using var db = NewContext();
        var admin = Assert.Single(await db.Usuarios.ToListAsync());
        Assert.True(BCrypt.Net.BCrypt.Verify(ValidPassword, admin.SenhaHash));
    }

    [Theory]
    [InlineData("Short1!Pass")]      // 11 chars
    [InlineData("alllowercase1!")]   // no uppercase
    [InlineData("ALLUPPERCASE1!")]   // no lowercase
    [InlineData("NoDigitsHere!!")]   // no digit
    [InlineData("NoSpecialChar12")]  // no special character
    public async Task Production_bootstrap_rejects_a_password_that_violates_the_policy(string senha)
    {
        using var services = BuildServices(senha, "ops@imobiliaria.local");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DbInitializer.InitializeAsync(services, Environment("Production")));

        Assert.StartsWith("Bootstrap__AdminPassword is invalid: ", ex.Message);
        Assert.DoesNotContain(senha, ex.Message);
        Assert.DoesNotContain(senha, ex.ToString());
        using var db = NewContext();
        Assert.Empty(await db.Usuarios.ToListAsync());
    }

    [Fact]
    public async Task Development_seed_rejects_a_password_that_violates_the_policy()
    {
        const string weak = "weakseedpass1"; // 14 chars, no uppercase and no special character
        using var services = BuildServices(bootstrapPassword: null, seedAdminPassword: weak);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DbInitializer.InitializeAsync(services, Environment("Development")));

        Assert.StartsWith("Seed__AdminPassword is invalid: ", ex.Message);
        Assert.DoesNotContain(weak, ex.Message);
    }

    [Fact]
    public async Task Production_fails_fast_instead_of_creating_a_missing_database()
    {
        var missing = "imobi_prod_missing_" + Guid.NewGuid().ToString("N")[..12];
        var cs = new NpgsqlConnectionStringBuilder(ApiFixture.BaseConnectionString) { Database = missing }.ConnectionString;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Database"] = cs }).Build());
        services.AddDbContext<AppDbContext>(o => o.UseNpgsql(cs));
        using var provider = services.BuildServiceProvider();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DbInitializer.InitializeAsync(provider, Environment("Production")));
        Assert.Contains(missing, ex.Message);
        Assert.False(await DatabaseExistsAsync(missing));
    }
}
