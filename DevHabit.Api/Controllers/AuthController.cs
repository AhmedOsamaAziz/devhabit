using DevHabit.Api.Database;
using DevHabit.Api.DTOs.Auth;
using DevHabit.Api.DTOs.Users;
using DevHabit.Api.Entities;
using DevHabit.Api.Services;
using DevHabit.Api.Settings;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace DevHabit.Api.Controllers;

[ApiController]
[Route("auth")]
[AllowAnonymous] // to be publicly available
public class AuthController(
    UserManager<IdentityUser> userManager,
    ApplicationIdentityDbContext identityDbContext,
    ApplicationDbContext applicationDbContext,
    TokenProvider tokenProvider,
    IOptions<JwtAuthOptions> options) : ControllerBase
{
    private readonly JwtAuthOptions _jwtAuthOptions = options.Value;

    [HttpPost("register")]
    public async Task<ActionResult<AccessTokenDto>> Register(RegisterUserDto registerUserDto)
    {
        #region Transaction

        await using IDbContextTransaction transaction = await identityDbContext.Database.BeginTransactionAsync();
        applicationDbContext.Database.SetDbConnection(identityDbContext.Database.GetDbConnection());
        await applicationDbContext.Database.UseTransactionAsync(transaction.GetDbTransaction());

        #region Create identity user

        IdentityUser identityUser = new()
        {
            Email = registerUserDto.Email,
            UserName = registerUserDto.Email
        };

        // User
        IdentityResult createUserResult = await userManager.CreateAsync(identityUser, registerUserDto.Password);
        if (!createUserResult.Succeeded)
        {
            Dictionary<string, object?> extensions = new()
            {
                { "errors", createUserResult.Errors.ToDictionary(e => e.Code, e => e.Description) }
            };
            return Problem(
                "Unable to register user",
                statusCode: StatusCodes.Status400BadRequest,
                extensions: extensions);
        }

        // Role
        const string role = Roles.Member;
        
        IdentityResult addToRoleResult = await userManager.AddToRoleAsync(identityUser, role);
        if (!addToRoleResult.Succeeded)
        {
            Dictionary<string, object?> extensions = new()
            {
                { "errors", addToRoleResult.Errors.ToDictionary(e => e.Code, e => e.Description) }
            };
            return Problem(
                "Unable to register user",
                statusCode: StatusCodes.Status400BadRequest,
                extensions: extensions);
        }
        
        #endregion

        #region Create app user

        User user = registerUserDto.ToEntity();
        user.IdentityId = identityUser.Id;
        applicationDbContext.Users.Add(user);
        await applicationDbContext.SaveChangesAsync();

        #endregion

        #region Token & Refresh Token

        TokenRequestDto tokenRequestDto = new(identityUser.Id, identityUser.Email, [role]);
        AccessTokenDto accessTokenDto = tokenProvider.Create(tokenRequestDto);

        RefreshToken refreshToken = new()
        {
            Id = Guid.CreateVersion7(),
            UserId = identityUser.Id,
            Token = accessTokenDto.RefreshToken,
            ExpiresAtUtc = DateTime.UtcNow.AddDays(_jwtAuthOptions.RefreshTokenExpirationDays)
        };

        identityDbContext.RefreshTokens.Add(refreshToken);
        await identityDbContext.SaveChangesAsync();

        #endregion

        await transaction.CommitAsync();

        #endregion

        return Ok(accessTokenDto);
    }

    [HttpPost("login")]
    public async Task<ActionResult<AccessTokenDto>> Login(LoginUserDto loginUserDto)
    {
        // User
        IdentityUser? identityUser = await userManager.FindByEmailAsync(loginUserDto.Email);

        if (identityUser is null ||
            !await userManager.CheckPasswordAsync(identityUser, loginUserDto.Password))
        {
            return Unauthorized();
        }

        // Roles
        IList<string> roles = await userManager.GetRolesAsync(identityUser);
        
        // Token
        TokenRequestDto tokenRequestDto = new(identityUser.Id, identityUser.Email!, roles);
        AccessTokenDto accessTokenDto = tokenProvider.Create(tokenRequestDto);

        RefreshToken refreshToken = new()
        {
            Id = Guid.CreateVersion7(),
            UserId = identityUser.Id,
            Token = accessTokenDto.RefreshToken,
            ExpiresAtUtc = DateTime.UtcNow.AddDays(_jwtAuthOptions.RefreshTokenExpirationDays)
        };

        identityDbContext.RefreshTokens.Add(refreshToken);
        await identityDbContext.SaveChangesAsync();

        return Ok(accessTokenDto);
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<AccessTokenDto>> Refresh(RefreshTokenDto refreshTokenDto)
    {
        RefreshToken? refreshToken = await identityDbContext.RefreshTokens
            .Include(rt => rt.User)
            .FirstOrDefaultAsync(rt => rt.Token == refreshTokenDto.RefreshToken);

        // Validate refresh token
        if (refreshToken is null)
        {
            return Unauthorized();
        }

        // Validate expiry date
        if (refreshToken.ExpiresAtUtc < DateTime.UtcNow)
        {
            return Unauthorized();
        }

        // Get Roles
        IList<string> roles = await userManager.GetRolesAsync(refreshToken.User);
        
        // Generate new access token
        TokenRequestDto tokenRequestDto = new(refreshToken.User.Id, refreshToken.User.Email!, roles);
        AccessTokenDto accessTokenDto = tokenProvider.Create(tokenRequestDto);

        // re-configure the refresh token
        refreshToken.Token = accessTokenDto.RefreshToken;
        refreshToken.ExpiresAtUtc = DateTime.UtcNow.AddDays(_jwtAuthOptions.RefreshTokenExpirationDays);

        // Save the refresh token updates (token, expiry)
        await identityDbContext.SaveChangesAsync();

        return Ok(accessTokenDto);
    }
}