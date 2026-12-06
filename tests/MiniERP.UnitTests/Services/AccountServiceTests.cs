using FluentAssertions;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;
using MiniERP.UnitTests.Support;

namespace MiniERP.UnitTests.Services;

public class AccountServiceTests : IDisposable
{
    private readonly TestEnv _env = new();
    public void Dispose() => _env.Dispose();

    [Fact]
    public async Task Create_NormalisesCode_AndReturnsAccount()
    {
        var dto = await _env.Accounts.CreateAsync(new CreateAccountRequest { Code = " 6100 ", Name = " Travel ", Type = AccountType.Expense });

        dto.Code.Should().Be("6100");
        dto.Name.Should().Be("Travel");
        dto.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Create_DuplicateCode_ThrowsConflict()
    {
        await _env.Accounts.CreateAsync(new CreateAccountRequest { Code = "6100", Name = "Travel", Type = AccountType.Expense });
        var act = () => _env.Accounts.CreateAsync(new CreateAccountRequest { Code = "6100", Name = "Other", Type = AccountType.Expense });
        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task List_FiltersByType_AndSearch()
    {
        await _env.SeedChartAsync();

        var expenses = await _env.Accounts.ListAsync(new AccountQuery { Type = AccountType.Expense });
        expenses.Items.Select(a => a.Code).Should().BeEquivalentTo("5000", "5100");

        var search = await _env.Accounts.ListAsync(new AccountQuery { Search = "Receivable" });
        search.Items.Should().ContainSingle().Which.Code.Should().Be("1100");
    }

    [Fact]
    public async Task List_SortsDescending_ByRequestedProperty()
    {
        await _env.SeedChartAsync();
        var page = await _env.Accounts.ListAsync(new AccountQuery { SortBy = "name", Descending = true });
        page.Items.Select(a => a.Name).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task List_UnknownSortProperty_FallsBackToCode()
    {
        await _env.SeedChartAsync();
        var page = await _env.Accounts.ListAsync(new AccountQuery { SortBy = "doesNotExist; DROP TABLE" });
        page.Items.Select(a => a.Code).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task List_Paging_ReturnsRequestedSlice()
    {
        await _env.SeedChartAsync();
        var page = await _env.Accounts.ListAsync(new AccountQuery { Page = 2, PageSize = 3 });

        page.Items.Should().HaveCount(3);
        page.TotalCount.Should().Be(7);
        page.Items.First().Code.Should().Be("3000");
    }

    [Fact]
    public async Task Update_ChangesNameAndActiveFlag_ButNotCodeOrType()
    {
        var a = await _env.SeedChartAsync();
        var dto = await _env.Accounts.UpdateAsync(a["5100"], new UpdateAccountRequest { Name = "Office Rent", IsActive = false });

        dto.Name.Should().Be("Office Rent");
        dto.IsActive.Should().BeFalse();
        dto.Code.Should().Be("5100");
        dto.Type.Should().Be(AccountType.Expense);
    }

    [Fact]
    public async Task Delete_AccountWithoutPostings_Succeeds()
    {
        var created = await _env.Accounts.CreateAsync(new CreateAccountRequest { Code = "9999", Name = "Scratch", Type = AccountType.Asset });
        await _env.Accounts.DeleteAsync(created.Id);
        var act = () => _env.Accounts.GetAsync(created.Id);
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Delete_AccountWithPostings_ThrowsConflict()
    {
        var a = await _env.SeedChartAsync();
        await _env.PostAsync(new DateTime(2026, 6, 1), "Capital", (a["1000"], 10m, 0), (a["3000"], 0, 10m));

        var act = () => _env.Accounts.DeleteAsync(a["1000"]);

        await act.Should().ThrowAsync<ConflictException>().WithMessage("*deactivate*");
    }

    [Fact]
    public async Task Get_Unknown_ThrowsNotFound()
    {
        var act = () => _env.Accounts.GetAsync(Guid.NewGuid());
        await act.Should().ThrowAsync<NotFoundException>();
    }
}
