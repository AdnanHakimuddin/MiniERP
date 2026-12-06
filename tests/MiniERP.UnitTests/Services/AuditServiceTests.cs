using FluentAssertions;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.UnitTests.Support;

namespace MiniERP.UnitTests.Services;

public class AuditServiceTests : IDisposable
{
    private readonly TestEnv _env = new(user: "alice");
    public void Dispose() => _env.Dispose();

    private Task<MiniERP.Application.Common.PagedResult<AuditLogDto>> LogFor(string entity, Guid id) =>
        _env.Audit.ListAsync(new AuditQuery { EntityName = entity, EntityId = id.ToString() });

    [Fact]
    public async Task CreatingAnAccount_RecordsWhoWhatAndWhen()
    {
        var account = await _env.Accounts.CreateAsync(new CreateAccountRequest { Code = "7000", Name = "Misc", Type = AccountType.Expense });

        var log = (await LogFor("Account", account.Id)).Items.Should().ContainSingle().Subject;
        log.UserName.Should().Be("alice");
        log.Action.Should().Be("Added");
        log.TimestampUtc.Should().Be(_env.Today.AddHours(12));
        log.Changes.Should().Contain("7000").And.Contain("Misc");
    }

    [Fact]
    public async Task UpdatingAnAccount_RecordsOldAndNewValues_OnlyForChangedFields()
    {
        var account = await _env.Accounts.CreateAsync(new CreateAccountRequest { Code = "7000", Name = "Misc", Type = AccountType.Expense });
        await _env.Accounts.UpdateAsync(account.Id, new UpdateAccountRequest { Name = "Miscellaneous", IsActive = true });

        var modified = (await LogFor("Account", account.Id)).Items.Single(l => l.Action == "Modified");
        modified.Changes.Should().Contain("\"Name\"").And.Contain("Misc").And.Contain("Miscellaneous").And.Contain("\"old\"").And.Contain("\"new\"");
        modified.Changes.Should().NotContain("\"Code\"");
    }

    [Fact]
    public async Task DeletingAnAccount_IsAudited()
    {
        var account = await _env.Accounts.CreateAsync(new CreateAccountRequest { Code = "7001", Name = "Temp", Type = AccountType.Asset });
        await _env.Accounts.DeleteAsync(account.Id);

        (await LogFor("Account", account.Id)).Items.Select(l => l.Action).Should().BeEquivalentTo("Added", "Deleted");
    }

    [Fact]
    public async Task ApprovingABill_AuditsTheStatusTransition()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var bill = await _env.ApprovedBillAsync(vendor.Id, "B-1", 100m, 30);

        var modified = (await LogFor("Bill", bill.Id)).Items.Single(l => l.Action == "Modified");
        modified.Changes.Should().Contain("Draft").And.Contain("Approved");
    }

    [Fact]
    public async Task PasswordHashes_AreRedactedInTheAuditTrail()
    {
        var user = new AppUser { Username = "bob", Email = "bob@example.com", PasswordHash = "v1.secret-hash-value", Role = UserRole.Viewer };
        _env.Db.Users.Add(user);
        await _env.Db.SaveChangesAsync();

        var log = (await LogFor("AppUser", user.Id)).Items.Single();
        log.Changes.Should().Contain("[redacted]").And.NotContain("secret-hash-value");
    }

    [Fact]
    public async Task RefreshTokens_AreNotAudited()
    {
        var user = new AppUser { Username = "bob", Email = "bob@example.com", PasswordHash = "x", Role = UserRole.Viewer };
        _env.Db.Users.Add(user);
        _env.Db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = "abc", ExpiresAtUtc = _env.Today.AddDays(1) });
        await _env.Db.SaveChangesAsync();

        (await _env.Audit.ListAsync(new AuditQuery { EntityName = "RefreshToken" })).TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Changes_MadeWithoutAUser_AreAttributedToSystem()
    {
        _env.CurrentUser.SetupGet(u => u.UserName).Returns("system");
        var vendor = await _env.AddVendorAsync("Anon Vendor");

        (await LogFor("Vendor", vendor.Id)).Items.Single().UserName.Should().Be("system");
    }

    [Fact]
    public async Task List_FiltersByUser_AndReturnsNewestFirst()
    {
        await _env.Accounts.CreateAsync(new CreateAccountRequest { Code = "7000", Name = "One", Type = AccountType.Expense });
        _env.Clock.SetupGet(c => c.UtcNow).Returns(_env.Today.AddHours(15));
        await _env.Accounts.CreateAsync(new CreateAccountRequest { Code = "7001", Name = "Two", Type = AccountType.Expense });

        var page = await _env.Audit.ListAsync(new AuditQuery { UserName = "alice", EntityName = "Account" });

        page.Items.Should().HaveCount(2);
        page.Items.Select(l => l.TimestampUtc).Should().BeInDescendingOrder();
        (await _env.Audit.ListAsync(new AuditQuery { UserName = "someone-else" })).TotalCount.Should().Be(0);
    }
}
