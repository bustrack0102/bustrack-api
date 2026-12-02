using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using ApiSDD.Common;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace ApiSDD.Security;

/// <summary>
/// nv-05 / EP-AU: HS256 access token emitter. Options are read lazily per call so WAF
/// overrides apply; secrets never leave this boundary.
/// </summary>
internal sealed class JwtTokenService : IJwtTokenService
{
    private readonly IOptionsMonitor<JwtOptions> _options;

    private readonly TimeProvider _time;

    public JwtTokenService(IOptionsMonitor<JwtOptions> options, TimeProvider time)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _time = time ?? throw new ArgumentNullException(nameof(time));
    }

    public (string Token, DateTime Expires) CreateAccessToken(int userId, string role)
    {
        return CreateAccessToken(userId.ToString(System.Globalization.CultureInfo.InvariantCulture), role);
    }

    public (string Token, DateTime Expires) CreateAccessToken(string userId, string role)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentException.ThrowIfNullOrEmpty(role);
        var current = _options.CurrentValue;
        var cleanKey = ConfigurationSanitizer.CleanSecret(current.Key);
        if (Encoding.UTF8.GetByteCount(cleanKey) < 32)
        {
            throw new InvalidOperationException("Jwt:Key must decode to at least 32 bytes.");
        }

        var issuer = current.Issuer?.Trim();
        if (string.IsNullOrWhiteSpace(issuer))
        {
            throw new InvalidOperationException("Jwt:Issuer is required.");
        }

        var audience = current.Audience?.Trim();
        if (string.IsNullOrWhiteSpace(audience))
        {
            throw new InvalidOperationException("Jwt:Audience is required.");
        }

        var minutes = JwtOptions.ResolveAccessTokenMinutes(current.AccessTokenMinutes);
        var now = _time.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(minutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cleanKey));
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            NotBefore = now,
            IssuedAt = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", userId),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
                new Claim("role", role),
            ]),
        };

        return (new JwtSecurityTokenHandler().CreateEncodedJwt(descriptor), expires);
    }
}
