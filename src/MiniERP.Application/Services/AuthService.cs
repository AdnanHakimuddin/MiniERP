using AutoMapper;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Exceptions;

namespace MiniERP.Application.Services;

public class AuthService : IAuthService
{
    private readonly IUnitOfWork _uow;
    private readonly ITokenService _tokens;
    private readonly IPasswordHasher _hasher;
    private readonly IDateTimeProvider _clock;
    private readonly IMapper _mapper;

    public AuthService(IUnitOfWork uow, ITokenService tokens, IPasswordHasher hasher, IDateTimeProvider clock, IMapper mapper)
    {
        _uow = uow; _tokens = tokens; _hasher = hasher; _clock = clock; _mapper = mapper;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request)
    {
        var username = request.Username.Trim().ToLowerInvariant();
        var user = await _uow.Users.FirstOrDefaultAsync(u => u.Username == username);
        if (user is null || !user.IsActive || !_hasher.Verify(request.Password, user.PasswordHash))
            throw new AuthenticationFailedException("Invalid username or password.");

        return await IssueAsync(user);
    }

    /// <summary>Exchanges a valid refresh token for a new pair and revokes the old token (rotation).</summary>
    public async Task<AuthResponse> RefreshAsync(string refreshToken)
    {
        var hash = _tokens.HashToken(refreshToken);
        var stored = await _uow.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (stored is null || stored.RevokedAtUtc != null || stored.ExpiresAtUtc <= _clock.UtcNow)
            throw new AuthenticationFailedException("The refresh token is invalid or expired.");

        var user = await _uow.Users.GetByIdAsync(stored.UserId);
        if (user is null || !user.IsActive)
            throw new AuthenticationFailedException("The refresh token is invalid or expired.");

        stored.RevokedAtUtc = _clock.UtcNow;
        var response = await IssueAsync(user, stored);
        return response;
    }

    public async Task RevokeAsync(string refreshToken)
    {
        var hash = _tokens.HashToken(refreshToken);
        var stored = await _uow.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (stored is null) return; // idempotent: unknown tokens are ignored
        if (stored.RevokedAtUtc == null)
        {
            stored.RevokedAtUtc = _clock.UtcNow;
            await _uow.SaveChangesAsync();
        }
    }

    public async Task<UserDto> RegisterAsync(RegisterUserRequest request)
    {
        var username = request.Username.Trim().ToLowerInvariant();
        if (await _uow.Users.AnyAsync(u => u.Username == username))
            throw new ConflictException($"User '{username}' already exists.");

        var user = new AppUser
        {
            Username = username,
            Email = request.Email.Trim(),
            PasswordHash = _hasher.Hash(request.Password),
            Role = request.Role
        };
        await _uow.Users.AddAsync(user);
        await _uow.SaveChangesAsync();
        return _mapper.Map<UserDto>(user);
    }

    private async Task<AuthResponse> IssueAsync(AppUser user, RefreshToken? replaced = null)
    {
        var access = _tokens.CreateAccessToken(user, out var expires);
        var raw = _tokens.GenerateRefreshToken();
        var hash = _tokens.HashToken(raw);

        await _uow.RefreshTokens.AddAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = hash,
            ExpiresAtUtc = _clock.UtcNow.Add(_tokens.RefreshTokenLifetime)
        });
        if (replaced != null) replaced.ReplacedByTokenHash = hash;
        await _uow.SaveChangesAsync();

        return new AuthResponse
        {
            AccessToken = access,
            AccessTokenExpiresAtUtc = expires,
            RefreshToken = raw,
            Username = user.Username,
            Role = user.Role
        };
    }
}
