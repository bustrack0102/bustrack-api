using System.Net;
using ApiSDD.Data.NoSql;
using ApiSDD.Services.NoSql;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using UnitTest.Common;

namespace UnitTest.Transport;

/// <summary>
/// Regresiones de EP-RP-04: la bÃºsqueda debe aceptar un solo criterio y no
/// agotar memoria al expandir horarios por frecuencia que cruzan medianoche.
/// </summary>
public sealed class SearchRutasTests
{
    private static readonly Guid RutaId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid EmpresaId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static async Task<TransportCatalogService> CreateServiceAsync()
    {
        var store = new InMemoryBusTrackStore();
        await store.UpsertRutaAsync(new RutaDoc
        {
            Id = RutaId,
            Codigo = "T-1",
            Nombre = "Ruta de prueba",
            EmpresaId = EmpresaId,
            EmpresaNombre = "Empresa de prueba",
            MedioTransporteId = 1,
            MedioTransporteNombre = "AutobÃºs",
            ParadaOrigen = "Origen",
            ParadaDestino = "Destino",
            Municipio = "No especificado",
            TarifaBaseMxn = 10m,
            DuracionEstimadaMin = 30,
            CalificacionPromedio = 4.2,
            Activa = true,
            Paradas =
            [
                new ParadaEnRutaDoc
                {
                    ParadaId = "P1",
                    Nombre = "Origen",
                    Latitud = 19.4,
                    Longitud = -99.1,
                    OrdenSecuencia = 1,
                    TiempoDesdeOrigenMin = 0,
                },
                new ParadaEnRutaDoc
                {
                    ParadaId = "P2",
                    Nombre = "Intermedia",
                    Latitud = 19.5,
                    Longitud = -99.2,
                    OrdenSecuencia = 2,
                    TiempoDesdeOrigenMin = 10,
                },
                new ParadaEnRutaDoc
                {
                    ParadaId = "P3",
                    Nombre = "Destino",
                    Latitud = 19.6,
                    Longitud = -99.3,
                    OrdenSecuencia = 3,
                    TiempoDesdeOrigenMin = 30,
                },
            ],
        }, default).ConfigureAwait(false);

        // Horario amplio sin salidas fijas: la expansiÃ³n por frecuencia cruza
        // medianoche (00:05 + 7 min ... 23:59) y antes provocaba OutOfMemory.
        await store.UpsertHorarioAsync(new HorarioDoc
        {
            Id = "HOR-T-1",
            RutaId = RutaId,
            DiaSemana = "LunesADomingo",
            HoraInicio = "00:05",
            HoraFin = "23:59",
            FrecuenciaMin = 7,
            SalidasFijas = [],
            Activo = true,
        }, default).ConfigureAwait(false);

        IDistributedCache cache = new MemoryDistributedCache(
            Options.Create(new MemoryDistributedCacheOptions()));
        return new TransportCatalogService(store, cache, TimeProvider.System);
    }

    [Fact]
    public async Task BuscarSoloOrigenDevuelveAlternativasYHorario()
    {
        var service = await CreateServiceAsync();

        var result = await service.SearchRutasAsync(
            "P1", null, null, null, null, null, null, null, null, null, null, default);

        result.TotalAlternativas.Should().Be(1);
        result.Alternativas[0].ParadaSubida.Should().Be("Origen");
        result.Alternativas[0].SiguienteHorario.Should().NotBeNull();
    }

    [Fact]
    public async Task BuscarSoloDestinoDevuelveAlternativas()
    {
        var service = await CreateServiceAsync();

        var result = await service.SearchRutasAsync(
            null, "P3", null, null, null, null, null, null, null, null, null, default);

        result.TotalAlternativas.Should().Be(1);
        result.Alternativas[0].ParadaBajada.Should().Be("Destino");
    }

    [Fact]
    public async Task BuscarAmbosCriteriosCalculaTramo()
    {
        var service = await CreateServiceAsync();

        var result = await service.SearchRutasAsync(
            "P1", "P3", null, null, null, null, null, null, null, null, null, default);

        result.TotalAlternativas.Should().Be(1);
        result.Alternativas[0].CantidadParadasTramo.Should().Be(3);
        result.Alternativas[0].TiempoEstimadoMin.Should().Be(30);
    }

    [Fact]
    public async Task BuscarConSoloEmpresaDevuelveRutasSinBloquearse()
    {
        var service = await CreateServiceAsync();

        var result = await service.SearchRutasAsync(
            null, null, null, EmpresaId, null, null, null, null, null, null, null, default);

        result.TotalAlternativas.Should().Be(1);
    }

    [Fact]
    public async Task BuscarSinCriteriosResponde422()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/v1/rutas/buscar", UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task BuscarConUnSoloCriterioResponde200()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/v1/rutas/buscar?empresaId=" + EmpresaId, UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}


