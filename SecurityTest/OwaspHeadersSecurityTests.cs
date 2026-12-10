using ApiSDD.Middleware;
using Microsoft.AspNetCore.Http;

namespace SecurityTest;

public sealed class OwaspHeadersSecurityTests
{
    [Fact]
    public async Task SecurityHeadersMiddlewareAppliesFullOwaspHardeningHeaders()
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/rutas";

        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask);
        await middleware.InvokeAsync(context);

        var headers = context.Response.Headers;
        Assert.Equal("nosniff", headers["X-Content-Type-Options"].ToString());
        Assert.Equal("DENY", headers["X-Frame-Options"].ToString());
        Assert.Equal("strict-origin-when-cross-origin", headers["Referrer-Policy"].ToString());
        Assert.Equal("0", headers["X-XSS-Protection"].ToString());
        Assert.Equal("same-origin", headers["Cross-Origin-Resource-Policy"].ToString());
        Assert.Equal("same-origin", headers["Cross-Origin-Opener-Policy"].ToString());
        Assert.Equal("none", headers["X-Permitted-Cross-Domain-Policies"].ToString());
        Assert.Equal("camera=(), microphone=(), geolocation=()", headers["Permissions-Policy"].ToString());
        Assert.StartsWith("default-src 'self'; script-src 'nonce-", headers.ContentSecurityPolicy.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/api/v1/auth/login")]
    [InlineData("/api/v1/usuarios/perfil")]
    [InlineData("/api/v1/admin/auditoria")]
    public async Task SensitiveEndpointsEnforceNoStoreCacheControl(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;

        var middleware = new SecurityHeadersMiddleware(_ => Task.CompletedTask);
        await middleware.InvokeAsync(context);

        Assert.Equal("no-store, no-cache, must-revalidate", context.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-cache", context.Response.Headers.Pragma.ToString());
    }
}
