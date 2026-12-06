using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Application.Dtos;
using MiniERP.Application.Services;

namespace MiniERP.Api.Controllers;

/// <summary>Login, refresh-token rotation and user registration.</summary>
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/auth")]
public class AuthController : ApiControllerBase
{
    private readonly IAuthService _auth;
    public AuthController(IAuthService auth) => _auth = auth;

    /// <summary>Exchanges a username and password for an access token and a refresh token.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest request) =>
        Ok(await _auth.LoginAsync(request));

    /// <summary>Exchanges a refresh token for a new token pair. The old refresh token is revoked.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Refresh([FromBody] RefreshRequest request) =>
        Ok(await _auth.RefreshAsync(request.RefreshToken));

    /// <summary>Revokes a refresh token (logout).</summary>
    [HttpPost("revoke")]
    [AllowAnonymous]
    public async Task<IActionResult> Revoke([FromBody] RefreshRequest request)
    {
        await _auth.RevokeAsync(request.RefreshToken);
        return NoContent();
    }

    /// <summary>Creates a user. Admin only.</summary>
    [HttpPost("register")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<UserDto>> Register([FromBody] RegisterUserRequest request)
    {
        var user = await _auth.RegisterAsync(request);
        return Created($"{Request.Path}/{user.Id}", user);
    }
}
