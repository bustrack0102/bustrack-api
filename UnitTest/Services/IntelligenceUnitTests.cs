using ApiSDD.Controllers.V1;
using ApiSDD.Data.NoSql;
using ApiSDD.Dtos.Intelligence;
using ApiSDD.Services.Integrations;
using ApiSDD.Services.NoSql;
using FluentAssertions;

namespace UnitTest.Services;

/// <summary>Etapa 3 Unit: Inferencia inercial determinista ML, anonimización sin PII y selección de candidatos GenAI.</summary>
public sealed class IntelligenceUnitTests
{
    [Fact]
    public void EvaluacionLocalClasificaBacheParadaYViaRegularConHashAnonimo()
    {
        var potholeSamples = new[]
        {
            new SensorMuestraDto(0, 0.1, 0.1, 9.8),
            new SensorMuestraDto(100, 2.5, 3.0, 20.1),
        };
        var severe = MlServiceClient.EvaluateDeterministicLocal("VJ-PII-TULA-1", "R-01", potholeSamples);
        severe.ClasificacionPrincipal.Should().Be("BACHE_SEVERO");
        severe.SeveridadMaxima.Should().Be(3);
        severe.ViajeAnonimoHash.Should().HaveLength(16);
        severe.ViajeAnonimoHash.Should().NotContain("VJ-PII-TULA-1");

        var stopSamples = Enumerable.Range(0, 6)
            .Select(i => new SensorMuestraDto(i * 100, 0.02, 0.01, 9.81))
            .ToArray();
        var stop = MlServiceClient.EvaluateDeterministicLocal("VJ-STOP-1", "R-01", stopSamples);
        stop.ClasificacionPrincipal.Should().Be("PARADA_DETECTADA");
        stop.SeveridadMaxima.Should().Be(1);
    }

    [Fact]
    public void SelectCandidateRoutesExtraeTerminosDePreguntaLibreYPriorizaCoincidencias()
    {
        var routes = new List<RutaDoc>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Nombre = "RA 07 Ida",
                ParadaOrigen = "Estación Felipe Ángeles",
                ParadaDestino = "Rancho La Colonia",
                Municipio = "Pachuca",
                TarifaBaseMxn = 9m,
                DuracionEstimadaMin = 10,
                Activa = true,
            },
            new()
            {
                Id = Guid.NewGuid(),
                Nombre = "Terminal → Ojo de Agua",
                ParadaOrigen = "Terminal",
                ParadaDestino = "Ojo de Agua",
                Municipio = "Tula de Allende",
                TarifaBaseMxn = 15m,
                DuracionEstimadaMin = 20,
                Activa = true,
            },
        };

        var req = new RecomendacionRequest(
            null,
            null,
            "equilibrado",
            null,
            "¿Qué rutas salen de Terminal hacia Ojo de Agua?");

        var selected = IntelligenceService.SelectCandidateRoutes(routes, req);
        selected.Should().NotBeEmpty();
        selected[0].Nombre.Should().Be("Terminal → Ojo de Agua");
    }
}
