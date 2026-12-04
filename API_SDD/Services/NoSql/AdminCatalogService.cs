using System.Diagnostics;
using System.Security.Claims;
using ApiSDD.Common;
using ApiSDD.Data.NoSql;
using ApiSDD.Dtos.Operational;
using Microsoft.Extensions.Configuration;

namespace ApiSDD.Services.NoSql;

/// <summary>
/// Gestión de fuentes de datos oficiales y bitácora de importaciones administrativas (EP-AD-02 a EP-AD-07).
/// </summary>
public interface IAdminCatalogService
{
    Task<IReadOnlyList<FuenteDatoItemDto>> ListFuentesAsync(bool? soloActivas, CancellationToken ct);
    Task<FuenteDatoItemDto> CreateFuenteAsync(FuenteDatoUpsertRequest request, CancellationToken ct);
    Task<FuenteDatoItemDto> UpdateFuenteAsync(Guid id, FuenteDatoUpsertRequest request, CancellationToken ct);
    Task DeactivateFuenteAsync(Guid id, CancellationToken ct);

    Task<ImportacionItemDto> ExecuteImportacionAsync(ClaimsPrincipal admin, ImportacionExecuteRequest request, CancellationToken ct);
    Task<IReadOnlyList<ImportacionItemDto>> ListImportacionesAsync(Guid? fuenteDatoId, CancellationToken ct);

    Task<AdminAuditoriaResponse> GetAuditoriaAsync(int limite, CancellationToken ct);
    Task<AdminSaludServiciosResponse> GetSaludServiciosAsync(bool forzar, CancellationToken ct);
    Task<AdminConfiguracionDto> GetConfiguracionAsync(CancellationToken ct);
    Task<AdminConfiguracionDto> UpdateConfiguracionAsync(AdminConfiguracionUpdateRequest request, CancellationToken ct);
}

internal sealed class AdminCatalogService : IAdminCatalogService
{
    private const int SaludCacheTtlSegundos = 15;
    private readonly IBusTrackNoSqlStore _store;
    private readonly ITransportCatalogService _catalog;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _configuration;
    private readonly TimeProvider _time;
    private AdminSaludServiciosResponse? _cachedSalud;
    private DateTime _cachedSaludUntilUtc = DateTime.MinValue;

    public AdminCatalogService(
        IBusTrackNoSqlStore store,
        ITransportCatalogService catalog,
        IHttpClientFactory httpFactory,
        IConfiguration configuration,
        TimeProvider time)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _httpFactory = httpFactory ?? throw new ArgumentNullException(nameof(httpFactory));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    public async Task<IReadOnlyList<FuenteDatoItemDto>> ListFuentesAsync(bool? soloActivas, CancellationToken ct)
    {
        var list = await _store.ListFuentesAsync(ct).ConfigureAwait(false);
        if (soloActivas == true)
        {
            list = list.Where(f => f.Activa).ToList();
        }

        return list.Select(MapFuente).ToList();
    }

    public async Task<FuenteDatoItemDto> CreateFuenteAsync(FuenteDatoUpsertRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateFuente(request);

        var doc = new FuenteDatoDoc
        {
            Id = Guid.NewGuid(),
            Nombre = request.Nombre.Trim(),
            TipoFuente = request.TipoFuente.Trim(),
            Responsable = request.Responsable.Trim(),
            ReferenciaUrl = request.ReferenciaUrl?.Trim(),
            Activa = request.Activa,
            ActualizadaEnUtc = _time.GetUtcNow().UtcDateTime,
        };

        await _store.UpsertFuenteAsync(doc, ct).ConfigureAwait(false);
        return MapFuente(doc);
    }

    public async Task<FuenteDatoItemDto> UpdateFuenteAsync(Guid id, FuenteDatoUpsertRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateFuente(request);

        var existing = await _store.GetFuenteByIdAsync(id, ct).ConfigureAwait(false)
                       ?? throw new NotFoundException("Fuente de datos no encontrada.");

        existing.Nombre = request.Nombre.Trim();
        existing.TipoFuente = request.TipoFuente.Trim();
        existing.Responsable = request.Responsable.Trim();
        existing.ReferenciaUrl = request.ReferenciaUrl?.Trim();
        existing.Activa = request.Activa;
        existing.ActualizadaEnUtc = _time.GetUtcNow().UtcDateTime;

        await _store.UpsertFuenteAsync(existing, ct).ConfigureAwait(false);
        return MapFuente(existing);
    }

    public async Task DeactivateFuenteAsync(Guid id, CancellationToken ct)
    {
        var existing = await _store.GetFuenteByIdAsync(id, ct).ConfigureAwait(false)
                       ?? throw new NotFoundException("Fuente de datos no encontrada.");

        existing.Activa = false;
        existing.ActualizadaEnUtc = _time.GetUtcNow().UtcDateTime;
        await _store.UpsertFuenteAsync(existing, ct).ConfigureAwait(false);
    }

    public async Task<ImportacionItemDto> ExecuteImportacionAsync(
        ClaimsPrincipal admin,
        ImportacionExecuteRequest request,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var adminId = ResolveAdminAuditId(admin);

        var fuente = await _store.GetFuenteByIdAsync(request.FuenteDatoId, ct).ConfigureAwait(false)
                     ?? throw new NotFoundException("Fuente de datos no encontrada.");
        if (!fuente.Activa)
        {
            throw new RequestValidationException("No se puede importar desde una fuente inactiva.");
        }

        if (string.IsNullOrWhiteSpace(request.TipoEntidad) || request.RegistrosProcesados < 1)
        {
            throw new RequestValidationException("Especifica tipoEntidad y registrosProcesados >= 1.");
        }

        var doc = new ImportacionDoc
        {
            Id = $"imp-{Guid.NewGuid():N}",
            FuenteDatoId = request.FuenteDatoId,
            UsuarioAdminId = adminId,
            TipoEntidad = request.TipoEntidad.Trim(),
            RegistrosProcesados = request.RegistrosProcesados,
            Estado = "Completada",
            EjecutadoEnUtc = _time.GetUtcNow().UtcDateTime,
        };

        await _store.CreateImportacionAsync(doc, ct).ConfigureAwait(false);
        await _catalog.InvalidateCatalogCacheAsync(ct).ConfigureAwait(false);
        return MapImportacion(doc);
    }

    public async Task<IReadOnlyList<ImportacionItemDto>> ListImportacionesAsync(Guid? fuenteDatoId, CancellationToken ct)
    {
        var list = await _store.ListImportacionesAsync(fuenteDatoId, ct).ConfigureAwait(false);
        return list.Select(MapImportacion).ToList();
    }

    private static Guid ResolveAdminAuditId(ClaimsPrincipal admin)
    {
        var guid = admin.TryGetUserId();
        if (guid.HasValue)
        {
            return guid.Value;
        }

        if (!admin.IsAdmin())
        {
            throw new UnauthorizedException("Token de administrador inválido.");
        }

        var sub = admin.FindFirst("sub")?.Value ?? "admin";
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("admin:" + sub));
        return new Guid(hash.AsSpan(0, 16));
    }

    private static void ValidateFuente(FuenteDatoUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Nombre)
            || string.IsNullOrWhiteSpace(request.TipoFuente)
            || string.IsNullOrWhiteSpace(request.Responsable))
        {
            throw new RequestValidationException("Nombre, tipoFuente y responsable son obligatorios.");
        }

        if (!string.IsNullOrWhiteSpace(request.ReferenciaUrl)
            && (!Uri.TryCreate(request.ReferenciaUrl, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
        {
            throw new RequestValidationException("La referenciaUrl debe ser una URL HTTP/HTTPS válida.");
        }
    }

    private static FuenteDatoItemDto MapFuente(FuenteDatoDoc d) =>
        new(d.Id, d.Nombre, d.TipoFuente, d.Responsable, d.ReferenciaUrl, d.Activa, d.ActualizadaEnUtc);

    private static ImportacionItemDto MapImportacion(ImportacionDoc d) =>
        new(d.Id, d.FuenteDatoId, d.UsuarioAdminId, d.TipoEntidad, d.RegistrosProcesados, d.Estado, d.EjecutadoEnUtc);

    public async Task<AdminAuditoriaResponse> GetAuditoriaAsync(int limite, CancellationToken ct)
    {
        var maxItems = Math.Clamp(limite, 5, 100);
        var now = _time.GetUtcNow().UtcDateTime;

        var (usuarios, _) = await _store.ListUsuariosAdminAsync(null, null, null, 1, 500, "fechaCreacion", "desc", ct)
            .ConfigureAwait(false);
        var tokens = await _store.ListRefreshTokensAsync(ct).ConfigureAwait(false);
        var recs = await _store.ListRecomendacionesAsync(null, ct).ConfigureAwait(false);
        var lotes = await _store.ListLotesSensorAsync(null, ct).ConfigureAwait(false);
        var importaciones = await _store.ListImportacionesAsync(null, ct).ConfigureAwait(false);

        var usersById = usuarios.ToDictionary(u => u.Id);

        var sesiones = tokens
            .Where(t => !t.Revocado && t.FechaExpiracion > now)
            .OrderByDescending(t => t.FechaExpiracion)
            .Take(maxItems)
            .Select(t =>
            {
                usersById.TryGetValue(t.UsuarioId, out var u);
                return new AdminSesionItemDto(
                    t.Id,
                    t.UsuarioId,
                    u?.NombreCompleto ?? "Usuario BusTrack",
                    u?.Correo ?? "sin-correo",
                    u?.RolNombre ?? "Usuario",
                    string.IsNullOrWhiteSpace(t.DispositivoInfo) ? "Navegador Web" : t.DispositivoInfo,
                    t.FechaExpiracion.AddDays(-7),
                    t.FechaExpiracion,
                    u?.UltimoAcceso,
                    u?.Activo ?? true);
            })
            .ToList();

        var actividadOrdenada = BuildActividadEventos(now, usuarios, usersById, tokens, recs, lotes, importaciones, maxItems);

        return new AdminAuditoriaResponse(
            sesiones.Count,
            usuarios.Count(u => u.Activo),
            usuarios.Count,
            now,
            sesiones,
            actividadOrdenada);
    }

    private static List<AdminActividadItemDto> BuildActividadEventos(
        DateTime now,
        IReadOnlyList<UsuarioDoc> usuarios,
        Dictionary<Guid, UsuarioDoc> usersById,
        IReadOnlyList<RefreshTokenDoc> tokens,
        IReadOnlyList<SolicitudRecomendacionDoc> recs,
        IReadOnlyList<LoteSensorDoc> lotes,
        IReadOnlyList<ImportacionDoc> importaciones,
        int maxItems)
    {
        var eventos = new List<AdminActividadItemDto>();

        foreach (var u in usuarios.Where(u => u.UltimoAcceso.HasValue).OrderByDescending(u => u.UltimoAcceso).Take(15))
        {
            eventos.Add(new AdminActividadItemDto(
                $"login-{u.Id:N}",
                "Autenticación",
                u.Correo,
                $"Último acceso registrado ({u.RolNombre})",
                u.UltimoAcceso ?? now,
                u.Activo ? "Activo" : "Inhabilitado"));
        }

        foreach (var t in tokens.Take(15))
        {
            usersById.TryGetValue(t.UsuarioId, out var u);
            var activa = !t.Revocado && t.FechaExpiracion > now;
            eventos.Add(new AdminActividadItemDto(
                $"ses-{t.Id:N}",
                "Sesión",
                u?.Correo ?? t.UsuarioId.ToString("D"),
                activa ? $"Sesión activa ({t.DispositivoInfo ?? "Web"})" : "Sesión revocada o expirada",
                t.FechaRevocacion ?? t.FechaExpiracion.AddDays(-7),
                activa ? "Vigente" : "Cerrada"));
        }

        foreach (var r in recs.Take(10))
        {
            usersById.TryGetValue(r.UsuarioId ?? Guid.Empty, out var u);
            eventos.Add(new AdminActividadItemDto(
                $"ia-{r.Id}",
                "GenAI",
                u?.Correo ?? "Portal / Invitado",
                $"Consulta IA: {r.Origen} → {r.Destino} ({r.ModeloUsado})",
                r.CreadoEnUtc,
                "Completada"));
        }

        foreach (var l in lotes.Take(10))
        {
            eventos.Add(new AdminActividadItemDto(
                $"ml-{l.Id}",
                "Telemetría ML",
                l.UsuarioHash,
                $"Lote de sensores ({l.TotalMuestras} muestras)",
                l.CreadoEnUtc,
                l.ClasificacionPrincipal));
        }

        foreach (var imp in importaciones.Take(10))
        {
            eventos.Add(new AdminActividadItemDto(
                $"imp-{imp.Id}",
                "Importación",
                "Administrador",
                $"Importación {imp.TipoEntidad} ({imp.RegistrosProcesados} registros)",
                imp.EjecutadoEnUtc,
                imp.Estado));
        }

        return eventos.OrderByDescending(e => e.FechaUtc).Take(maxItems).ToList();
    }

    public async Task<AdminSaludServiciosResponse> GetSaludServiciosAsync(bool forzar, CancellationToken ct)
    {
        var now = _time.GetUtcNow().UtcDateTime;
        if (!forzar && _cachedSalud is not null && now < _cachedSaludUntilUtc)
        {
            return _cachedSalud with { DesdeCache = true };
        }

        var dbTask = ProbeDatabaseAsync(ct);
        var genAiTask = ProbeExternalServiceAsync("BusTrack GenAI", "Inteligencia Artificial", "GenAiService", "Services:GenAiBaseUrl", ct);
        var mlTask = ProbeExternalServiceAsync("BusTrack ML", "Machine Learning", "MlService", "Services:MlBaseUrl", ct);

        await Task.WhenAll(dbTask, genAiTask, mlTask).ConfigureAwait(false);

        var servicios = new List<AdminServiceProbeDto>
        {
            new("API Core (.NET)", "Backend", "Healthy", 1, "Controlador y pipeline HTTP operativos"),
            await dbTask.ConfigureAwait(false),
            await genAiTask.ConfigureAwait(false),
            await mlTask.ConfigureAwait(false),
        };

        var global = "Unhealthy";
        if (servicios.All(s => s.Estado == "Healthy"))
        {
            global = "Healthy";
        }
        else if (servicios.Any(s => s.Estado == "Healthy"))
        {
            global = "Degraded";
        }

        var fresh = new AdminSaludServiciosResponse(global, false, now, SaludCacheTtlSegundos, servicios);
        _cachedSalud = fresh;
        _cachedSaludUntilUtc = now.AddSeconds(SaludCacheTtlSegundos);
        return fresh;
    }

    public async Task<AdminConfiguracionDto> GetConfiguracionAsync(CancellationToken ct)
    {
        var doc = await _store.GetAdminPanelConfigAsync(ct).ConfigureAwait(false);
        if (doc is null)
        {
            return new AdminConfiguracionDto(true, false, 30, "es-MX", 60, _time.GetUtcNow().UtcDateTime);
        }

        return new AdminConfiguracionDto(
            doc.AnaliticaConsentimiento,
            doc.ModoMantenimiento,
            doc.RetencionAuditoriaDias,
            doc.IdiomaPanel,
            doc.IntervaloSondaSegundos,
            doc.ActualizadoEnUtc);
    }

    public async Task<AdminConfiguracionDto> UpdateConfiguracionAsync(AdminConfiguracionUpdateRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = _time.GetUtcNow().UtcDateTime;
        var intervalo = request.IntervaloSondaSegundos switch
        {
            0 or 30 or 60 or 120 or 300 => request.IntervaloSondaSegundos,
            _ => 60,
        };

        var doc = new AdminPanelConfigDoc
        {
            Id = "default",
            AnaliticaConsentimiento = request.AnaliticaConsentimiento,
            ModoMantenimiento = request.ModoMantenimiento,
            RetencionAuditoriaDias = Math.Clamp(request.RetencionAuditoriaDias, 7, 365),
            IdiomaPanel = string.IsNullOrWhiteSpace(request.IdiomaPanel) ? "es-MX" : request.IdiomaPanel.Trim(),
            IntervaloSondaSegundos = intervalo,
            ActualizadoEnUtc = now,
        };

        await _store.UpsertAdminPanelConfigAsync(doc, ct).ConfigureAwait(false);

        return new AdminConfiguracionDto(
            doc.AnaliticaConsentimiento,
            doc.ModoMantenimiento,
            doc.RetencionAuditoriaDias,
            doc.IdiomaPanel,
            doc.IntervaloSondaSegundos,
            doc.ActualizadoEnUtc);
    }

    private async Task<AdminServiceProbeDto> ProbeDatabaseAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var medios = await _store.ListMediosTransporteAsync(ct).ConfigureAwait(false);
            sw.Stop();
            return new AdminServiceProbeDto(
                "Almacén NoSQL (MongoDB)",
                "Persistencia",
                "Healthy",
                (int)sw.ElapsedMilliseconds,
                $"{medios.Count} medios de transporte disponibles");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            sw.Stop();
            return new AdminServiceProbeDto(
                "Almacén NoSQL (MongoDB)",
                "Persistencia",
                "Unhealthy",
                (int)sw.ElapsedMilliseconds,
                ex.Message);
        }
    }

    private async Task<AdminServiceProbeDto> ProbeExternalServiceAsync(
        string name,
        string category,
        string clientName,
        string configKey,
        CancellationToken ct)
    {
        var baseUrl = ConfigurationSanitizer.CleanSecret(_configuration[configKey]);
        if (!ConfigurationSanitizer.HasUsableValue(baseUrl) || !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri))
        {
            return new AdminServiceProbeDto(name, category, "Degraded", 0, "Respaldo local determinista activo (sin URL externa)");
        }

        var sw = Stopwatch.StartNew();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(4));

            var client = _httpFactory.CreateClient(clientName);
            var healthUri = new Uri(baseUri, "/health");
            using var resp = await client.GetAsync(healthUri, cts.Token).ConfigureAwait(false);
            sw.Stop();

            return resp.IsSuccessStatusCode
                ? new AdminServiceProbeDto(name, category, "Healthy", (int)sw.ElapsedMilliseconds, $"HTTP {(int)resp.StatusCode} OK")
                : new AdminServiceProbeDto(name, category, "Degraded", (int)sw.ElapsedMilliseconds, $"HTTP {(int)resp.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            sw.Stop();
            return new AdminServiceProbeDto(name, category, "Degraded", (int)sw.ElapsedMilliseconds, "Modo respaldo activo");
        }
    }
}
