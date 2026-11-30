// ---------------------------------------------------------------------------
// MongoDbContext – encapsula el acceso a Azure DocumentDB / MongoDB (BusTrackDB).
// La cadena de conexión se lee desde configuración (MongoDb:ConnectionString o ConnectionStrings:MongoDb).
// Soporta autenticación SCRAM-SHA-256, TLS y cluster Azure DocumentDB vCore.
// Nunca se almacena ni dispone antes de tiempo: un cliente singleton comparte el pool.
// ---------------------------------------------------------------------------
using System.Threading;
using ApiSDD.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

namespace ApiSDD.Data;

/// <summary>
/// Contexto MongoDB singleton utilizado por los servicios y checks de salud de la API.
/// </summary>
public sealed partial class MongoDbContext : IDisposable
{
    private static int _bsonConventionsRegistered;

    private readonly MongoClient? _client;
    private readonly IMongoDatabase? _database;
    private readonly string? _databaseName;

    static MongoDbContext() => EnsureBsonConventionsRegistered();

    [LoggerMessage(
        EventId = 1201,
        Level = LogLevel.Warning,
        Message = "MongoDb:Database '{ConfiguredDatabase}' difiere de la base embebida en la cadena de conexión '{UriDatabase}'; se usa la configuración explícita.")]
    private static partial void LogDatabaseOverride(ILogger logger, string configuredDatabase, string uriDatabase);

    [LoggerMessage(
        EventId = 1202,
        Level = LogLevel.Information,
        Message = "MongoDB configurado sobre la base de datos '{DatabaseName}'.")]
    private static partial void LogDatabaseResolved(ILogger logger, string databaseName);

    /// <summary>
    /// Registra de forma idempotente la representación estándar de UUID (RFC 4122) y tolerancia a campos extra
    /// exigida por MongoDB.Driver 3.x antes de serializar o consultar documentos con propiedades <see cref="Guid"/>.
    /// </summary>
    public static void EnsureBsonConventionsRegistered()
    {
        if (Interlocked.Exchange(ref _bsonConventionsRegistered, 1) != 0)
        {
            return;
        }

        _ = BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        ConventionRegistry.Register(
            "BusTrackNoSqlConventions",
            new ConventionPack { new IgnoreExtraElementsConvention(true) },
            static type => type.Namespace?.StartsWith("ApiSDD.Data", StringComparison.Ordinal) == true);
    }

    public MongoDbContext(IConfiguration configuration, ILogger<MongoDbContext>? logger = null)
    {
        EnsureBsonConventionsRegistered();
        ArgumentNullException.ThrowIfNull(configuration);
        var effectiveLogger = logger ?? NullLogger<MongoDbContext>.Instance;
        var rawConnectionString = configuration["MongoDb:ConnectionString"]
            ?? configuration.GetConnectionString("MongoDb");
        var connectionString = SanitizeConnectionString(rawConnectionString);
        if (!ConfigurationSanitizer.HasUsableValue(connectionString, "EXTERNA"))
        {
            IsConfigured = false;
            return;
        }

        try
        {
            var settings = MongoClientSettings.FromConnectionString(connectionString);
            settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
            settings.ConnectTimeout = TimeSpan.FromSeconds(5);
            settings.SocketTimeout = TimeSpan.FromSeconds(15);

            // La configuración explícita (MongoDb:Database / MongoDb__Database) es la fuente de verdad.
            // La base embebida en la URI solo se usa como respaldo: si la cadena de conexión apunta a una
            // base heredada (p. ej. BusTrackDB) no debe anular la base operativa declarada por el despliegue.
            var configuredDbName = configuration["MongoDb:Database"]?.Trim();
            var uriDbName = MongoUrl.Create(connectionString).DatabaseName;
            var dbName = ResolveDatabaseName(configuredDbName, uriDbName);

            if (!string.IsNullOrWhiteSpace(configuredDbName)
                && !string.IsNullOrWhiteSpace(uriDbName)
                && !string.Equals(configuredDbName, uriDbName, StringComparison.Ordinal))
            {
                LogDatabaseOverride(effectiveLogger, configuredDbName, uriDbName);
            }

            _client = new MongoClient(settings);
            _database = _client.GetDatabase(dbName);
            _databaseName = dbName;
            IsConfigured = true;
            LogDatabaseResolved(effectiveLogger, dbName);
        }
        catch (Exception ex) when (ex is MongoConfigurationException or FormatException or ArgumentException)
        {
            IsConfigured = false;
            ConfigurationError = ex.Message;
        }
    }

    internal static string ResolveDatabaseName(string? configuredDatabase, string? uriDatabase)
    {
        if (!string.IsNullOrWhiteSpace(configuredDatabase))
        {
            return configuredDatabase;
        }

        if (!string.IsNullOrWhiteSpace(uriDatabase))
        {
            return uriDatabase;
        }

        return "BusTrackDB";
    }

    internal static string SanitizeConnectionString(string? raw) =>
        ConfigurationSanitizer.CleanSecret(raw);

    public bool IsConfigured { get; }

    public string? ConfigurationError { get; }

    /// <summary>Base de datos efectiva resuelta tras aplicar la precedencia de configuración.</summary>
    public string? DatabaseName => _databaseName;

    public IMongoClient? Client => _client;

    public void Dispose() => _client?.Dispose();

    public IMongoDatabase Database =>
        _database ?? throw new InvalidOperationException("MongoDb:ConnectionString no está configurado.");

    public IMongoCollection<TDocument> GetCollection<TDocument>(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Database.GetCollection<TDocument>(name);
    }

    public IMongoCollection<EmpresaDocument> Empresas =>
        Database.GetCollection<EmpresaDocument>("empresas");

    public IMongoCollection<MedioTransporteDocument> MediosTransporte =>
        Database.GetCollection<MedioTransporteDocument>("mediosTransporte");

    public IMongoCollection<RutaDocument> Rutas =>
        Database.GetCollection<RutaDocument>("rutas");

    public IMongoCollection<BsonDocument> RawCollection(string name) =>
        Database.GetCollection<BsonDocument>(name);
}

public sealed class EmpresaDocument
{
    [BsonId]
    public string Id { get; set; } = default!;
    public string Nombre { get; set; } = default!;
    public string? Siglas { get; set; }
    public string? Descripcion { get; set; }
    public string MunicipioBase { get; set; } = default!;
    public double CalificacionPromedio { get; set; }
    public int TotalEvaluaciones { get; set; }
    public bool Activo { get; set; }
    public IEnumerable<string> MediosTransporte { get; set; } = Array.Empty<string>();
    public int TotalRutasActivas { get; set; }
    public DateTime? FechaActualizacion { get; set; }
}

public sealed class MedioTransporteDocument
{
    [BsonId]
    public string Id { get; set; } = default!;
    public string EmpresaId { get; set; } = default!;
    public string Nombre { get; set; } = default!;
    public string Categoria { get; set; } = default!;
    public bool Activo { get; set; }
}

public sealed class RutaDocument
{
    [BsonId]
    public string Id { get; set; } = default!;
    public string EmpresaId { get; set; } = default!;
    public string MedioTransporteId { get; set; } = default!;
}
