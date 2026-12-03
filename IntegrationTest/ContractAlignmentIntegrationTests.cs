using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using UnitTest.Common;

namespace IntegrationTest;

/// <summary>
/// Pruebas de alineación de contratos entre Flutter y la API REST (paradas cercanas, mapa bbox y horarios paginados).
/// </summary>
public sealed class ContractAlignmentIntegrationTests : IClassFixture<ApiFactory>
{
    private readonly WebApplicationFactory<Program> _factory;

    public ContractAlignmentIntegrationTests(ApiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Persistence:Provider", "MongoDB");
            b.UseSetting("MongoDb:ConnectionString", "REEMPLAZAR_TEST_INMEMORY");
        });
    }

    [Fact]
    public async Task ParadasCercanasAceptaLonYLng()
    {
        using var client = _factory.CreateClient();

        var withLon = await client.GetAsync(
            new Uri("/api/v1/paradas/cercanas?lat=20.05&lon=-99.34&radioKm=10", UriKind.Relative))
            .ConfigureAwait(true);
        withLon.StatusCode.Should().Be(HttpStatusCode.OK);

        var withLng = await client.GetAsync(
            new Uri("/api/v1/paradas/cercanas?lat=20.05&lng=-99.34&radioKm=10", UriKind.Relative))
            .ConfigureAwait(true);
        withLng.StatusCode.Should().Be(HttpStatusCode.OK);

        var missing = await client.GetAsync(
            new Uri("/api/v1/paradas/cercanas?lat=20.05", UriKind.Relative))
            .ConfigureAwait(true);
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task MapaElementosAceptaBboxYCoordenadasExplicitas()
    {
        using var client = _factory.CreateClient();

        var withBbox = await client.GetAsync(
            new Uri("/api/v1/mapa/elementos?bbox=-99.5,19.9,-99.1,20.2", UriKind.Relative))
            .ConfigureAwait(true);
        withBbox.StatusCode.Should().Be(HttpStatusCode.OK);

        var invalidBbox = await client.GetAsync(
            new Uri("/api/v1/mapa/elementos?bbox=invalido", UriKind.Relative))
            .ConfigureAwait(true);
        invalidBbox.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task HorariosSoportaPaginacionOpcionalSinRomperArreglo()
    {
        using var client = _factory.CreateClient();

        var paged = await client.GetAsync(
            new Uri("/api/v1/horarios?pagina=1&tamanoPagina=2", UriKind.Relative))
            .ConfigureAwait(true);
        paged.StatusCode.Should().Be(HttpStatusCode.OK);
        paged.Headers.Contains("X-Total-Count").Should().BeTrue();

        using var doc = JsonDocument.Parse(await paged.Content.ReadAsStringAsync().ConfigureAwait(true));
        doc.RootElement.ValueKind.Should().Be(JsonValueKind.Array);
        doc.RootElement.GetArrayLength().Should().BeLessThanOrEqualTo(2);
    }
}
