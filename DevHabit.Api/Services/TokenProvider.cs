using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

using DevHabit.Api.DTOs.Auth;
using DevHabit.Api.Settings;

using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace DevHabit.Api.Services;

public sealed class TokenProvider(IOptions<JwtAuthOptions> options)
{
    private readonly JwtAuthOptions _jwtAuthOptions = options.Value;

    public AccessTokenDto Create(TokenRequestDto tokenRequestDto)
    {
        return new AccessTokenDto(GenerateJwtToken(tokenRequestDto), GenerateRefreshToken());
    }

    private string GenerateJwtToken(TokenRequestDto tokenRequestDto)
    {
        // Generate key
        SymmetricSecurityKey securityKey = new(Encoding.UTF8.GetBytes(_jwtAuthOptions.Key));

        // Signing credentials
        SigningCredentials signingCredentials = new(securityKey, SecurityAlgorithms.HmacSha256);

        // Claims
        List<Claim> claims =
        [
            new Claim(JwtRegisteredClaimNames.Sub, tokenRequestDto.UserId),
            new Claim(JwtRegisteredClaimNames.Email, tokenRequestDto.Email),
            ..tokenRequestDto.Roles.Select(role=> new Claim(ClaimTypes.Role, role))
        ];

        // Token rules
        SecurityTokenDescriptor tokenDescriptor = new()
        {
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(_jwtAuthOptions.ExpirationInMinutes),
            SigningCredentials = signingCredentials,
            Audience = _jwtAuthOptions.Audience,
            Issuer = _jwtAuthOptions.Issuer
        };

        // Generate JWT using all above
        JsonWebTokenHandler handler = new();
        string accessToken = handler.CreateToken(tokenDescriptor);

        return accessToken;
    }

    private static string GenerateRefreshToken()
    {
        byte[] randomBytes = RandomNumberGenerator.GetBytes(32);
        string result = Convert.ToBase64String(randomBytes);
        return result;
    }
}