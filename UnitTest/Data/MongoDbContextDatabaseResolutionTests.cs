using ApiSDD.Data;
using ApiSDD.Data.NoSql;
using FluentAssertions;
using MongoDB.Bson;

namespace UnitTest.Data;

/// <summary>
/// Regresiones del incidente de catÃ¡logos vacÃ­os/500 contra Cosmos DB for MongoDB vCore:
/// la base configurada explÃ­citamente debe imponerse a la base embebida en la cadena de conexiÃ³n,
/// y los documentos heredados incompatibles no deben romper las lecturas de catÃ¡logo.
/// </summary>
public sealed class MongoDbContextDatabaseResolutionTests
{
    [Fact]
    public void ResolveDatabaseNamePrefiereConfiguracionExplicitaSobreUri()
    {
        MongoDbContext.ResolveDatabaseName("BusTrackDB_Import", "BusTrackDB")
            .Should().Be("BusTrackDB_Import");
    }

    [Fact]
    public void ResolveDatabaseNameUsaUriCuandoNoHayConfiguracionExplicita()
    {
        MongoDbContext.ResolveDatabaseName(null, "BusTrackDB_Import")
            .Should().Be("BusTrackDB_Import");
    }

    [Fact]
    public void ResolveDatabaseNameUsaValorPorDefectoCuandoNoHayNingunaBase()
    {
        MongoDbContext.ResolveDatabaseName("   ", null)
            .Should().Be("BusTrackDB");
    }

    [Fact]
    public void DeserializeCompatibleOmiteDocumentosHeredadosConIdObjectId()
    {
        MongoDbContext.EnsureBsonConventionsRegistered();

        var legacy = new BsonDocument
        {
            { "_id", ObjectId.GenerateNewId() },
            { "nombre", "Parada heredada" }
        };
        var current = new BsonDocument
        {
            { "_id", "PAR-TULA-01" },
            { "nombre", "Parada actual" },
            { "activa", true }
        };

        var items = MongoBusTrackStore.DeserializeCompatible<ParadaDoc>(
            new[] { legacy, current },
            "paradas");

        items.Should().ContainSingle();
        items[0].Id.Should().Be("PAR-TULA-01");
    }

    [Fact]
    public void DeserializeUsuarioCompatibleToleraObjectIdYRolFaltante()
    {
        MongoDbContext.EnsureBsonConventionsRegistered();

        var legacyUser = new BsonDocument
        {
            { "_id", ObjectId.GenerateNewId() },
            { "nombreCompleto", "Usuario Legacy" },
            { "correo", "legacy@uttt.edu.mx" },
            { "passwordHash", "$argon2id$v=19$m=65536,t=3,p=4$salt$hash" },
            { "activo", true },
            { "correoVerificado", false }
        };

        var user = MongoBusTrackStore.DeserializeUsuarioCompatible(legacyUser);

        user.Should().NotBeNull();
        user.Id.Should().NotBe(Guid.Empty);
        user.Correo.Should().Be("legacy@uttt.edu.mx");
        user.RolNombre.Should().Be("Usuario");
        user.Activo.Should().BeTrue();
        user.CorreoVerificado.Should().BeFalse();
    }

    [Fact]
    public void DeserializeSingleCompatibleRetornaNullAnteDocumentoCorrupto()
    {
        MongoDbContext.EnsureBsonConventionsRegistered();

        var corruptToken = new BsonDocument
        {
            { "_id", ObjectId.GenerateNewId() },
            { "tokenHash", "abc" }
        };

        var token = MongoBusTrackStore.DeserializeSingleCompatible<RefreshTokenDoc>(corruptToken, "refresh_tokens");
        token.Should().BeNull();
    }
}

