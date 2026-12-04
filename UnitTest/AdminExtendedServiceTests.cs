using System.Security.Claims;
using ApiSDD.Common;
using ApiSDD.Data.NoSql;
using ApiSDD.Dtos.Operational;
using ApiSDD.Security;
using ApiSDD.Services.NoSql;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace UnitTest;

public sealed class AdminExtendedServiceTests
{
    [Fact]
    public void MunicipalityResolverInfersFromKeywordsAndCoordinatesWhenUnspecified()
    {
        MunicipalityResolver.Resolve("No especificado", "Tuzobús Troncal").Should().Be("Pachuca de Soto, Hgo.");
        MunicipalityResolver.Resolve("", "Ruta genérica", 20.0525, -99.3422).Should().Be("Tula de Allende, Hgo.");
        MunicipalityResolver.Resolve(null, "Indios Verdes", 19.4968, -99.1197).Should().Be("Gustavo A. Madero, CDMX");
        MunicipalityResolver.Resolve("Atitalaquia, Hgo.", "Cualquiera").Should().Be("Atitalaquia, Hgo.");
    }

    [Fact]
    public async Task AdminCatalogServiceCachesSaludFor15SecondsAndSupportsForce()
    {
        var store = new InMemoryBusTrackStore();
        var fakeTime = new StubTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        var catalog = new TransportCatalogService(store, new Microsoft.Extensions.Caching.Distributed.MemoryDistributedCache(
            Microsoft.Extensions.Options.Options.Create(new Microsoft.Extensions.Caching.Memory.MemoryDistributedCacheOptions())), fakeTime);
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var service = new AdminCatalogService(store, catalog, new StubHttpClientFactory(), config, fakeTime);

        var first = await service.GetSaludServiciosAsync(false, CancellationToken.None);
        first.DesdeCache.Should().BeFalse();
        first.Servicios.Should().HaveCount(4);

        fakeTime.Advance(TimeSpan.FromSeconds(5));
        var second = await service.GetSaludServiciosAsync(false, CancellationToken.None);
        second.DesdeCache.Should().BeTrue();

        var forced = await service.GetSaludServiciosAsync(true, CancellationToken.None);
        forced.DesdeCache.Should().BeFalse();
    }

    [Fact]
    public async Task AdminCatalogServicePersistsAndClampsConfiguration()
    {
        var store = new InMemoryBusTrackStore();
        var fakeTime = new StubTimeProvider(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        var catalog = new TransportCatalogService(store, new Microsoft.Extensions.Caching.Distributed.MemoryDistributedCache(
            Microsoft.Extensions.Options.Options.Create(new Microsoft.Extensions.Caching.Memory.MemoryDistributedCacheOptions())), fakeTime);
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var service = new AdminCatalogService(store, catalog, new StubHttpClientFactory(), config, fakeTime);

        var updated = await service.UpdateConfiguracionAsync(
            new AdminConfiguracionUpdateRequest(false, true, 999, "en-US", 42),
            CancellationToken.None);

        updated.AnaliticaConsentimiento.Should().BeFalse();
        updated.ModoMantenimiento.Should().BeTrue();
        updated.RetencionAuditoriaDias.Should().Be(365);
        updated.IdiomaPanel.Should().Be("en-US");
        updated.IntervaloSondaSegundos.Should().Be(60);

        var loaded = await service.GetConfiguracionAsync(CancellationToken.None);
        loaded.RetencionAuditoriaDias.Should().Be(365);
        loaded.IdiomaPanel.Should().Be("en-US");
    }

    [Fact]
    public async Task MongoUsuarioPerfilServiceBlocksSelfDisableAndSelfDelete()
    {
        var store = new InMemoryBusTrackStore();
        var adminId = Guid.NewGuid();
        await store.CreateUsuarioAsync(new UsuarioDoc
        {
            Id = adminId,
            NombreCompleto = "Admin Test",
            Correo = "admin.test@uttt.edu.mx",
            PasswordHash = "hash",
            RolNombre = "Admin",
            Activo = true,
            FechaCreacion = DateTime.UtcNow,
        }, CancellationToken.None);

        var service = new MongoUsuarioPerfilService(store, new StubPasswordHasher());
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("sub", adminId.ToString()),
            new Claim(ClaimTypes.Role, "Admin"),
        ], "Bearer"));

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.SetEstadoAdminAsync(principal, adminId, false, CancellationToken.None));

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            service.DeleteAdminAsync(principal, adminId, CancellationToken.None));
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        private static readonly HttpClient Shared = new();
        public HttpClient CreateClient(string name) => Shared;
    }

    private sealed class StubTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }

    private sealed class StubPasswordHasher : IPasswordHasher
    {
        public string Hash(string plainPassword) => plainPassword;
        public bool Verify(string? storedHash, string plainPassword) => storedHash == plainPassword;
        public bool NeedsRehash(string? storedHash) => false;
    }
}
