using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ApiSDD.Data.NoSql;
using ApiSDD.Dtos;
using ApiSDD.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using UnitTest.Common;

namespace IntegrationTest;

/// <summary>
/// Pruebas de integración del flujo de autenticación sin verificación obligatoria de correo.
/// Verifica registro inmediato con tokens, login de usuarios nuevos/antiguos (verificados o no),
/// rechazo de credenciales inválidas o cuentas deshabilitadas, refresh, logout, acceso protegido
/// y retiro de los endpoints obsoletos de verificación.
/// </summary>
public sealed class EmailVerificationIntegrationTests : IClassFixture<ApiFactory>
{
    private readonly WebApplicationFactory<Program> _factory;

    public EmailVerificationIntegrationTests(ApiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Persistence:Provider", "MongoDB");
            b.UseSetting("MongoDb:ConnectionString", "REEMPLAZAR_TEST_INMEMORY");
        });
    }

    [Fact]
    public async Task RegistroHabilitaCuentaYEmiteTokensSinVerificacion()
    {
        using var client = _factory.CreateClient();
        var email = $"nuevo.pasajero.{Guid.NewGuid():N}@uttt.edu.mx";

        var regResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/registro", UriKind.Relative), new
        {
            nombreCompleto = "Usuario Directo",
            correo = email,
            password = "PasswordSegura123!",
            confirmacionPassword = "PasswordSegura123!",
            aceptaAvisoPrivacidad = true,
        }).ConfigureAwait(true);

        regResp.StatusCode.Should().Be(HttpStatusCode.Created);
        using var regDoc = JsonDocument.Parse(await regResp.Content.ReadAsStringAsync().ConfigureAwait(true));

        regDoc.RootElement.TryGetProperty("requiereVerificacion", out _).Should().BeFalse();
        var accessToken = regDoc.RootElement.GetProperty("accessToken").GetString();
        var refreshToken = regDoc.RootElement.GetProperty("refreshToken").GetString();
        accessToken.Should().NotBeNullOrWhiteSpace();
        refreshToken.Should().NotBeNullOrWhiteSpace();
        regDoc.RootElement.GetProperty("expiraEnSegundos").GetInt32().Should().BeGreaterThan(0);

        // Acceso inmediato a endpoint protegido con el token emitido en registro
        using var meReq = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/usuarios/me", UriKind.Relative));
        meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var meResp = await client.SendAsync(meReq).ConfigureAwait(true);
        meResp.StatusCode.Should().Be(HttpStatusCode.OK);

        // Inicio de sesión inmediato con la cuenta recién registrada
        var loginResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new
        {
            correo = email,
            password = "PasswordSegura123!",
        }).ConfigureAwait(true);

        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var loginDoc = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync().ConfigureAwait(true));
        var loginAccess = loginDoc.RootElement.GetProperty("accessToken").GetString();
        var loginRefresh = loginDoc.RootElement.GetProperty("refreshToken").GetString();
        loginAccess.Should().NotBeNullOrWhiteSpace();
        loginRefresh.Should().NotBeNullOrWhiteSpace();

        // Renovación de tokens (refresh)
        var refreshResp = await client.PostAsJsonAsync(
            new Uri("/api/v1/auth/refresh", UriKind.Relative),
            new RefreshTokenRequestDto(loginRefresh ?? throw new InvalidOperationException("Missing refreshToken"))).ConfigureAwait(true);
        refreshResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var refreshDoc = JsonDocument.Parse(await refreshResp.Content.ReadAsStringAsync().ConfigureAwait(true));
        var rotatedAccess = refreshDoc.RootElement.GetProperty("accessToken").GetString();
        var rotatedRefresh = refreshDoc.RootElement.GetProperty("refreshToken").GetString();
        rotatedAccess.Should().NotBeNullOrWhiteSpace();
        rotatedRefresh.Should().NotBeNullOrWhiteSpace();

        // Cierre de sesión (logout)
        using var logoutReq = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/auth/logout", UriKind.Relative));
        logoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", rotatedAccess);
        logoutReq.Content = JsonContent.Create(new LogoutRequestDto(rotatedRefresh, false));
        var logoutResp = await client.SendAsync(logoutReq).ConfigureAwait(true);
        logoutResp.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task UsuariosAntiguosSinVerificarYVerificadosPuedenIniciarSesion()
    {
        using var client = _factory.CreateClient();
        var store = _factory.Services.GetRequiredService<IBusTrackNoSqlStore>();
        var hasher = _factory.Services.GetRequiredService<IPasswordHasher>();

        var unverifiedEmail = $"antiguo.sinverificar.{Guid.NewGuid():N}@uttt.edu.mx";
        var verifiedEmail = $"antiguo.verificado.{Guid.NewGuid():N}@uttt.edu.mx";
        const string password = "PasswordSegura123!";

        await store.CreateUsuarioAsync(new UsuarioDoc
        {
            Id = Guid.NewGuid(),
            NombreCompleto = "Usuario Antiguo Sin Verificar",
            Correo = unverifiedEmail,
            PasswordHash = hasher.Hash(password),
            RolNombre = "Usuario",
            Activo = true,
            CorreoVerificado = false,
            FechaCreacion = DateTime.UtcNow,
        }, CancellationToken.None).ConfigureAwait(true);

        await store.CreateUsuarioAsync(new UsuarioDoc
        {
            Id = Guid.NewGuid(),
            NombreCompleto = "Usuario Antiguo Verificado",
            Correo = verifiedEmail,
            PasswordHash = hasher.Hash(password),
            RolNombre = "Usuario",
            Activo = true,
            CorreoVerificado = true,
            FechaVerificacionCorreo = DateTime.UtcNow,
            FechaCreacion = DateTime.UtcNow,
        }, CancellationToken.None).ConfigureAwait(true);

        var unverifiedResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new
        {
            correo = unverifiedEmail,
            password,
        }).ConfigureAwait(true);
        unverifiedResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var verifiedResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new
        {
            correo = verifiedEmail,
            password,
        }).ConfigureAwait(true);
        verifiedResp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task LoginRechazaPasswordIncorrectaYCuentaDeshabilitada()
    {
        using var client = _factory.CreateClient();
        var store = _factory.Services.GetRequiredService<IBusTrackNoSqlStore>();
        var hasher = _factory.Services.GetRequiredService<IPasswordHasher>();

        var activeEmail = $"activo.{Guid.NewGuid():N}@uttt.edu.mx";
        var disabledEmail = $"deshabilitado.{Guid.NewGuid():N}@uttt.edu.mx";
        const string password = "PasswordSegura123!";

        await store.CreateUsuarioAsync(new UsuarioDoc
        {
            Id = Guid.NewGuid(),
            NombreCompleto = "Usuario Activo",
            Correo = activeEmail,
            PasswordHash = hasher.Hash(password),
            RolNombre = "Usuario",
            Activo = true,
            CorreoVerificado = false,
            FechaCreacion = DateTime.UtcNow,
        }, CancellationToken.None).ConfigureAwait(true);

        await store.CreateUsuarioAsync(new UsuarioDoc
        {
            Id = Guid.NewGuid(),
            NombreCompleto = "Usuario Deshabilitado",
            Correo = disabledEmail,
            PasswordHash = hasher.Hash(password),
            RolNombre = "Usuario",
            Activo = false,
            CorreoVerificado = true,
            FechaCreacion = DateTime.UtcNow,
        }, CancellationToken.None).ConfigureAwait(true);

        // Contraseña incorrecta
        var badPassResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new
        {
            correo = activeEmail,
            password = "PasswordIncorrecta999!",
        }).ConfigureAwait(true);
        badPassResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Cuenta deshabilitada
        var disabledResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new
        {
            correo = disabledEmail,
            password,
        }).ConfigureAwait(true);
        disabledResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task EndpointsObsoletosDeVerificacionRetornan404()
    {
        using var client = _factory.CreateClient();

        var verifyGetResp = await client.GetAsync(
            new Uri("/api/v1/auth/verificar-correo?token=token_invalido", UriKind.Relative))
            .ConfigureAwait(true);
        verifyGetResp.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var resendPostResp = await client.PostAsJsonAsync(
            new Uri("/api/v1/auth/reenviar-verificacion", UriKind.Relative),
            new { correo = "usuario@uttt.edu.mx" }).ConfigureAwait(true);
        resendPostResp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RegistroRechazaDuplicadosCon409YCamposInvalidosCon400()
    {
        using var client = _factory.CreateClient();
        var email = $"duplicado.{Guid.NewGuid():N}@uttt.edu.mx";

        var firstResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/registro", UriKind.Relative), new
        {
            nombreCompleto = "Usuario Uno",
            correo = email,
            password = "PasswordSegura123!",
            confirmacionPassword = "PasswordSegura123!",
            aceptaAvisoPrivacidad = true,
        }).ConfigureAwait(true);
        firstResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var dupResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/registro", UriKind.Relative), new
        {
            nombreCompleto = "Usuario Dos",
            correo = email.ToUpperInvariant(),
            password = "PasswordSegura123!",
            confirmacionPassword = "PasswordSegura123!",
            aceptaAvisoPrivacidad = true,
        }).ConfigureAwait(true);
        dupResp.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var invalidResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/registro", UriKind.Relative), new
        {
            nombreCompleto = "Usuario Invalido",
            correo = "correo-invalido",
            password = "PasswordSegura123!",
            confirmacionPassword = "OtraPassword123!",
            aceptaAvisoPrivacidad = true,
        }).ConfigureAwait(true);
        invalidResp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LoginToleraUsuarioExistenteSinRolNombreExplicito()
    {
        using var client = _factory.CreateClient();
        var store = _factory.Services.GetRequiredService<IBusTrackNoSqlStore>();
        var hasher = _factory.Services.GetRequiredService<IPasswordHasher>();
        var email = $"sinrol.{Guid.NewGuid():N}@uttt.edu.mx";
        const string password = "PasswordSegura123!";

        await store.CreateUsuarioAsync(new UsuarioDoc
        {
            Id = Guid.NewGuid(),
            NombreCompleto = "Usuario Sin Rol",
            Correo = email,
            PasswordHash = hasher.Hash(password),
            RolNombre = string.Empty,
            Activo = true,
            CorreoVerificado = false,
            FechaCreacion = DateTime.UtcNow,
        }, CancellationToken.None).ConfigureAwait(true);

        var loginResp = await client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new
        {
            correo = email,
            password,
        }).ConfigureAwait(true);

        loginResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var loginDoc = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync().ConfigureAwait(true));
        loginDoc.RootElement.GetProperty("accessToken").GetString().Should().NotBeNullOrWhiteSpace();
        loginDoc.RootElement.GetProperty("usuario").GetProperty("rol").GetString().Should().Be("Usuario");
    }
}
