using ApiSDD.Data.NoSql;

namespace ApiSDD.Services.NoSql;

/// <summary>
/// Resuelve el municipio o demarcación territorial a partir del valor explícito,
/// el nombre de la entidad o sus coordenadas geográficas cuando el catálogo OSM
/// registra "No especificado".
/// </summary>
internal static class MunicipalityResolver
{
    private static readonly (string Keyword, string Municipality)[] KeywordMap =
    [
        ("tula", "Tula de Allende, Hgo."),
        ("tepeji", "Tepeji del Río, Hgo."),
        ("mezquital", "Valle del Mezquital, Hgo."),
        ("mixquiahuala", "Mixquiahuala, Hgo."),
        ("actopan", "Actopan, Hgo."),
        ("pachuca", "Pachuca de Soto, Hgo."),
        ("tuzobus", "Pachuca de Soto, Hgo."),
        ("tuzobús", "Pachuca de Soto, Hgo."),
        ("atitalaquia", "Atitalaquia, Hgo."),
        ("atotonilco", "Atotonilco de Tula, Hgo."),
        ("cuautitl", "Cuautitlán Izcalli, EdoMéx"),
        ("tlalnepantla", "Tlalnepantla, EdoMéx"),
        ("naucalpan", "Naucalpan, EdoMéx"),
        ("ecatepec", "Ecatepec, EdoMéx"),
        ("mexibus", "Estado de México"),
        ("suburbano", "Buenavista - Cuautitlán"),
        ("xochimilco", "Xochimilco, CDMX"),
        ("tasqueña", "Coyoacán, CDMX"),
        ("taxqueña", "Coyoacán, CDMX"),
        ("indios verdes", "Gustavo A. Madero, CDMX"),
        ("buenavista", "Cuauhtémoc, CDMX"),
        ("insurgentes", "Cuauhtémoc, CDMX"),
        ("caminero", "Tlalpan, CDMX"),
        ("chalco", "Tláhuac / Chalco"),
        ("pumabús", "Coyoacán (CU), CDMX"),
        ("pumabus", "Coyoacán (CU), CDMX"),
        ("cablebus", "Ciudad de México"),
        ("cablebús", "Ciudad de México"),
        ("metrobus", "Ciudad de México"),
        ("metrobús", "Ciudad de México"),
        ("tren ligero", "Coyoacán - Xochimilco, CDMX"),
        ("trolebús", "Ciudad de México"),
        ("trolebus", "Ciudad de México"),
        ("rtp", "Ciudad de México"),
        ("corredores concesionados", "Ciudad de México"),
        ("halcones blancos", "Hidalgo / EdoMéx"),
    ];

    public static bool IsUnspecified(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || string.Equals(value.Trim(), "No especificado", StringComparison.OrdinalIgnoreCase)
        || string.Equals(value.Trim(), "N/A", StringComparison.OrdinalIgnoreCase);

    public static string Resolve(string? current, string? name, double? lat = null, double? lon = null)
    {
        if (!IsUnspecified(current))
        {
            return current!.Trim();
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            var lower = name.Trim().ToLowerInvariant();
            foreach (var (keyword, municipality) in KeywordMap)
            {
                if (lower.Contains(keyword, StringComparison.Ordinal))
                {
                    return municipality;
                }
            }
        }

        if (lat.HasValue && lon.HasValue)
        {
            return ResolveFromCoordinates(lat.Value, lon.Value);
        }

        return "Zona Metropolitana";
    }

    public static string ResolveForEmpresa(EmpresaDoc empresa, IEnumerable<RutaDoc> rutas)
    {
        if (!IsUnspecified(empresa.MunicipioBase))
        {
            return empresa.MunicipioBase.Trim();
        }

        var firstCoord = rutas
            .Where(r => r.EmpresaId == empresa.Id)
            .SelectMany(r => r.Trazado ?? [])
            .FirstOrDefault(c => c.Length >= 2);

        double? lon = firstCoord is not null ? firstCoord[0] : null;
        double? lat = firstCoord is not null ? firstCoord[1] : null;

        return Resolve(empresa.MunicipioBase, $"{empresa.Nombre} {empresa.Siglas}", lat, lon);
    }

    private static string ResolveFromCoordinates(double lat, double lon)
    {
        if (lat is >= 19.98 and <= 20.12 && lon is >= -99.42 and <= -99.26)
        {
            return "Tula de Allende, Hgo.";
        }

        if (lat is >= 19.84 and < 19.98 && lon is >= -99.42 and <= -99.24)
        {
            return "Tepeji del Río, Hgo.";
        }

        if (lat is >= 20.04 and <= 20.22 && lon is >= -98.85 and <= -98.68)
        {
            return "Pachuca de Soto, Hgo.";
        }

        if (lat >= 19.80 && lon is >= -99.65 and <= -98.40)
        {
            return "Hidalgo";
        }

        if (lat is >= 19.55 and < 19.80 && lon is >= -99.35 and <= -98.90)
        {
            return "Estado de México";
        }

        if (lat is >= 19.15 and < 19.55 && lon is >= -99.36 and <= -98.94)
        {
            return ResolveCdmxFromCoordinates(lat, lon);
        }

        return "Zona Metropolitana";
    }

    private static string ResolveCdmxFromCoordinates(double lat, double lon)
    {
        if (lat >= 19.46)
        {
            return "Gustavo A. Madero, CDMX";
        }

        if (lat >= 19.38)
        {
            return lon < -99.16 ? "Miguel Hidalgo, CDMX" : "Cuauhtémoc, CDMX";
        }

        if (lat >= 19.32)
        {
            return lon < -99.16 ? "Álvaro Obregón, CDMX" : "Coyoacán / Iztapalapa, CDMX";
        }

        return lon < -99.15 ? "Tlalpan, CDMX" : "Xochimilco / Tláhuac, CDMX";
    }
}
