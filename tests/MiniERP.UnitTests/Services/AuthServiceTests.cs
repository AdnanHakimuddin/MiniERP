using FluentAssertions;
using Moq;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Dtos;
using MiniERP.Application.Services;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;
using MiniERP.UnitTests.Support;

namespace MiniERP.UnitTests.Services;

public class AuthServiceTests : IDisposable
{
    private readonly TestEnv _env = new();
    private readonly Mock<ITokenService> _tokens = new();
    private readonly Mock<IPasswordHasher> _hasher = new();
    private readonly AuthService _auth;
    private int _refreshCounter;

    public AuthServiceTests()
    {
        var expires = _env.Today.AddMinutes(15);
        _tokens.Setup(t => t.CreateAccessToken(It.IsAny<AppUser>(), out expires)).Returns("access-token");
        _tokens.Setup(t => t.GenerateRefreshToken()).Returns(() => $"refresh-{++_refreshCounter}");
        _tokens.Setup(t => t.HashToken(It.IsAny<string>())).Returns<string>(s => "hash:" + s);
        _tokens.SetupGet(t => t.RefreshTokenLifetime).Returns(TimeSpan.FromDays(7));

        _hasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns<string, string>((pwd, _) => pwd == "correct-password");
        _hasher.Setup(h => h.Hash(It.IsAny<string>())).Returns<string>(p => "hashed:" + p);

        _env.Db.Users.Add(new AppUser { Username = "carol", Email = "carol@example.com", PasswordHash = "stored", Role = UserRole.Accountant });
        _env.Db.Users.Add(new AppUser { Username = "dormant", Email = "d@example.com", PasswordHash = "stored", Role = UserRole.Viewer, IsActive = false });
        _env.Db.SaveChanges();

        _auth = new AuthService(_env.Uow, _tokens.Object, _hasher.Object, _env.Clock.Object, _env.Mapper);
    }

    public void Dispose() => _env.Dispose();

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsTokensAndRole()
    {
        var result = await _auth.LoginAsync(new LoginRequest { Username = "Carol", Password = "correct-password" });

        result.AccessToken.Should().Be("access-token");
        result.RefreshToken.Should().Be("refresh-1");
        result.Role.Should().Be(UserRole.Accountant);
        result.Username.Should().Be("carol");
    }

    [Fact]
    public async Task Login_StoresOnlyTheHashOfTheRefreshToken()
    {
        await _auth.LoginAsync(new LoginRequest { Username = "carol", Password = "correct-password" });

        var stored = _env.Db.RefreshTokens.Single();
        stored.TokenHash.Should().Be("hash:refresh-1");
        stored.ExpiresAtUtc.Should().Be(_env.Today.AddHours(12).AddDays(7));
    }

    [Fact]
    public async Task Login_WithWrongPassword_Fails()
    {
        var act = () => _auth.LoginAsync(new LoginRequest { Username = "carol", Password = "nope" });
        await act.Should().ThrowAsync<AuthenticationFailedException>();
    }

    [Fact]
    public async Task Login_WithUnknownUser_FailsWithTheSameMessage()
    {
        var wrongPassword = await Record.ExceptionAsync(() => _auth.LoginAsync(new LoginRequest { Username = "carol", Password = "nope" }));
        var unknownUser = await Record.ExceptionAsync(() => _auth.LoginAsync(new LoginRequest { Username = "ghost", Password = "x" }));

        unknownUser.Should().BeOfType<AuthenticationFailedException>();
        unknownUser!.Message.Should().Be(wrongPassword!.Message); // no user enumeration
    }

    [Fact]
    public async Task Login_WithInactiveUser_Fails()
    {
        var act = () => _auth.LoginAsync(new LoginRequest { Username = "dormant", Password = "correct-password" });
        await act.Should().ThrowAsync<AuthenticationFailedException>();
    }

    [Fact]
    public async Task Refresh_RotatesTheToken_AndRevokesTheOldOne()
    {
        var login = await _auth.LoginAsync(new LoginRequest { Username = "carol", Password = "correct-password" });

        var refreshed = await _auth.RefreshAsync(login.RefreshToken);

        refreshed.RefreshToken.Should().NotBe(login.RefreshToken);
        var tokens = _env.Db.RefreshTokens.OrderBy(t => t.CreatedAtUtc).ThenBy(t => t.TokenHash).ToList();
        tokens.Should().HaveCount(2);
        var old = tokens.Single(t => t.TokenHash == "hash:refresh-1");
        old.RevokedAtUtc.Should().NotBeNull();
        old.ReplacedByTokenHash.Should().Be("hash:refresh-2");
        tokens.Single(t => t.TokenHash == "hash:refresh-2").RevokedAtUtc.Should().BeNull();
    }

    [Fact]
    public async Task Refresh_WithAnAlreadyUsedToken_Fails()
    {
        var login = await _auth.LoginAsync(new LoginRequest { Username = "carol", Password = "correct-password" });
        await _auth.RefreshAsync(login.RefreshToken);

        var act = () => _auth.RefreshAsync(login.RefreshToken);

        await act.Should().ThrowAsync<AuthenticationFailedException>();
    }

    [Fact]
    public async Task Refresh_WithAnExpiredToken_Fails()
    {
        var login = await _auth.LoginAsync(new LoginRequest { Username = "carol", Password = "correct-password" });
        _env.Clock.SetupGet(c => c.UtcNow).Returns(_env.Today.AddDays(8));

        var act = () => _auth.RefreshAsync(login.RefreshToken);

        await act.Should().ThrowAsync<AuthenticationFailedException>();
    }

    [Fact]
    public async Task Refresh_WithAnUnknownToken_Fails()
    {
        var act = () => _auth.RefreshAsync("made-up");
        await act.Should().ThrowAsync<AuthenticationFailedException>();
    }

    [Fact]
    public async Task Revoke_MakesTheRefreshTokenUnusable_AndIsIdempotent()
    {
        var login = await _auth.LoginAsync(new LoginRequest { Username = "carol", Password = "correct-password" });

        await _auth.RevokeAsync(login.RefreshToken);
        await _auth.RevokeAsync(login.RefreshToken);
        await _auth.RevokeAsync("never-issued");

        var act = () => _auth.RefreshAsync(login.RefreshToken);
        await act.Should().ThrowAsync<AuthenticationFailedException>();
    }

    [Fact]
    public async Task Register_HashesThePassword_AndLowercasesTheUsername()
    {
        var user = await _auth.RegisterAsync(new RegisterUserRequest { Username = "NewUser", Email = "n@example.com", Password = "a-long-password", Role = UserRole.Viewer });

        user.Username.Should().Be("newuser");
        _env.Db.Users.Single(u => u.Username == "newuser").PasswordHash.Should().Be("hashed:a-long-password");
        _hasher.Verify(h => h.Hash("a-long-password"), Times.Once);
    }

    [Fact]
    public async Task Register_DuplicateUsername_ThrowsConflict()
    {
        var act = () => _auth.RegisterAsync(new RegisterUserRequest { Username = "CAROL", Email = "x@example.com", Password = "a-long-password" });
        await act.Should().ThrowAsync<ConflictException>();
    }
}
