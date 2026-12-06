using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Enums;

namespace MiniERP.IntegrationTests;

[Collection("api")]
public class ApiTests
{
    private readonly ApiFactory _factory;
    public ApiTests(ApiFactory factory) => _factory = factory;

    private static string UniqueCode() => "T" + Guid.NewGuid().ToString("N")[..7].ToUpperInvariant();

    private static async Task<T> Read<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(ApiFactory.Json))!;

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    private async Task<AccountDto> CreateAccountAsync(HttpClient client, AccountType type)
    {
        var response = await client.PostAsJsonAsync("/api/v1/accounts", new { code = UniqueCode(), name = "IT account", type });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return await Read<AccountDto>(response);
    }

    // ---------- Health, auth ----------

    [Fact]
    public async Task Health_IsAnonymous_AndOk()
    {
        var response = await (await _factory.ClientAsync()).GetAsync("/health");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Accounts_WithoutToken_Returns401()
    {
        var response = await (await _factory.ClientAsync()).GetAsync("/api/v1/accounts");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsAccessAndRefreshTokens()
    {
        var client = await _factory.ClientAsync();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { username = "accountant", password = MiniERP.Infrastructure.Seed.DataSeeder.AccountantPassword });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = await Read<AuthResponse>(response);
        auth.AccessToken.Should().NotBeNullOrEmpty();
        auth.RefreshToken.Should().NotBeNullOrEmpty();
        auth.Role.Should().Be(UserRole.Accountant);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401ProblemDetails()
    {
        var client = await _factory.ClientAsync();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { username = "admin", password = "wrong-password" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await ReadJson(response)).GetProperty("status").GetInt32().Should().Be(401);
    }

    [Fact]
    public async Task Refresh_RotatesTokens_AndTheOldTokenCannotBeReused()
    {
        var client = await _factory.ClientAsync();
        var login = await Read<AuthResponse>(await client.PostAsJsonAsync("/api/v1/auth/login",
            new { username = "viewer", password = MiniERP.Infrastructure.Seed.DataSeeder.ViewerPassword }));

        var refreshed = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken });
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await Read<AuthResponse>(refreshed)).RefreshToken.Should().NotBe(login.RefreshToken);

        var reuse = await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken });
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------- Roles ----------

    [Fact]
    public async Task Viewer_CanRead_ButCannotCreateAccounts()
    {
        var viewer = await _factory.ClientAsync("viewer");

        (await viewer.GetAsync("/api/v1/accounts")).StatusCode.Should().Be(HttpStatusCode.OK);
        var create = await viewer.PostAsJsonAsync("/api/v1/accounts", new { code = UniqueCode(), name = "Nope", type = "Asset" });
        create.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Accountant_CannotDeleteAccounts_ButAdminCan()
    {
        var accountant = await _factory.ClientAsync("accountant");
        var account = await CreateAccountAsync(accountant, AccountType.Asset);

        (await accountant.DeleteAsync($"/api/v1/accounts/{account.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var admin = await _factory.ClientAsync("admin");
        (await admin.DeleteAsync($"/api/v1/accounts/{account.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task AuditLogs_AreAdminOnly()
    {
        (await (await _factory.ClientAsync("accountant")).GetAsync("/api/v1/audit-logs")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await (await _factory.ClientAsync("admin")).GetAsync("/api/v1/audit-logs")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---------- Chart of accounts ----------

    [Fact]
    public async Task CreateAccount_ThenDuplicate_Returns201Then409()
    {
        var client = await _factory.ClientAsync("accountant");
        var code = UniqueCode();
        var body = new { code, name = "Dup test", type = "Expense" };

        (await client.PostAsJsonAsync("/api/v1/accounts", body)).StatusCode.Should().Be(HttpStatusCode.Created);
        var duplicate = await client.PostAsJsonAsync("/api/v1/accounts", body);

        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        duplicate.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task CreateAccount_WithInvalidBody_Returns400WithFieldErrors()
    {
        var client = await _factory.ClientAsync("accountant");
        var response = await client.PostAsJsonAsync("/api/v1/accounts", new { code = "x", name = "", type = "Asset" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await ReadJson(response);
        problem.GetProperty("errors").EnumerateObject().Select(p => p.Name).Should().Contain("Code").And.Contain("Name");
    }

    [Fact]
    public async Task GetUnknownAccount_Returns404ProblemDetails()
    {
        var client = await _factory.ClientAsync("viewer");
        var response = await client.GetAsync($"/api/v1/accounts/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadJson(response)).GetProperty("title").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task ListAccounts_SupportsPagingSortingAndFiltering()
    {
        var client = await _factory.ClientAsync("viewer");

        var page2 = await Read<PagedResult<AccountDto>>(await client.GetAsync("/api/v1/accounts?page=2&pageSize=5&sortBy=code"));
        page2.Page.Should().Be(2);
        page2.Items.Should().HaveCount(5);
        page2.TotalCount.Should().BeGreaterThanOrEqualTo(12);

        var desc = await Read<PagedResult<AccountDto>>(await client.GetAsync("/api/v1/accounts?pageSize=50&sortBy=name&descending=true"));
        desc.Items.Select(a => a.Name).Should().BeInDescendingOrder();

        var revenue = await Read<PagedResult<AccountDto>>(await client.GetAsync("/api/v1/accounts?type=Revenue&pageSize=50"));
        revenue.Items.Should().NotBeEmpty().And.OnlyContain(a => a.Type == AccountType.Revenue);
    }

    // ---------- General ledger ----------

    [Fact]
    public async Task UnbalancedJournalEntry_Returns422_AndIsNotSaved()
    {
        var client = await _factory.ClientAsync("accountant");
        var cash = await CreateAccountAsync(client, AccountType.Asset);
        var equity = await CreateAccountAsync(client, AccountType.Equity);
        var description = "Unbalanced " + Guid.NewGuid().ToString("N");

        var response = await client.PostAsJsonAsync("/api/v1/journal-entries", new
        {
            date = "2026-06-01",
            description,
            lines = new[]
            {
                new { accountId = cash.Id, debit = 100m, credit = 0m },
                new { accountId = equity.Id, debit = 0m, credit = 99m }
            }
        });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await ReadJson(response);
        problem.GetProperty("totalDebit").GetDecimal().Should().Be(100m);
        problem.GetProperty("totalCredit").GetDecimal().Should().Be(99m);

        var list = await Read<PagedResult<JournalEntryDto>>(await client.GetAsync($"/api/v1/journal-entries?search={description}"));
        list.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task BalancedJournalEntry_Returns201_AndShowsInTheAccountLedger()
    {
        var client = await _factory.ClientAsync("accountant");
        var cash = await CreateAccountAsync(client, AccountType.Asset);
        var equity = await CreateAccountAsync(client, AccountType.Equity);

        var response = await client.PostAsJsonAsync("/api/v1/journal-entries", new
        {
            date = "2026-06-01",
            description = "Capital injection",
            lines = new[]
            {
                new { accountId = cash.Id, debit = 2500m, credit = 0m },
                new { accountId = equity.Id, debit = 0m, credit = 2500m }
            }
        });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var ledger = await Read<AccountLedgerDto>(await client.GetAsync($"/api/v1/ledger/accounts/{cash.Id}"));
        ledger.ClosingBalance.Should().Be(2500m);
        ledger.Lines.Should().ContainSingle();
    }

    [Fact]
    public async Task TrialBalance_V1AndV2_ReturnDifferentShapes_AndStayBalanced()
    {
        var client = await _factory.ClientAsync("viewer");

        var v1 = await ReadJson(await client.GetAsync("/api/v1/ledger/trial-balance"));
        v1.TryGetProperty("lines", out _).Should().BeTrue();
        v1.TryGetProperty("groups", out _).Should().BeFalse();
        v1.GetProperty("isBalanced").GetBoolean().Should().BeTrue();

        var v2 = await ReadJson(await client.GetAsync("/api/v2/ledger/trial-balance"));
        v2.TryGetProperty("groups", out _).Should().BeTrue();
        v2.TryGetProperty("lines", out _).Should().BeFalse();
        v2.GetProperty("isBalanced").GetBoolean().Should().BeTrue();
        v2.GetProperty("difference").GetDecimal().Should().Be(0m);
    }

    [Fact]
    public async Task UnversionedUrls_FallBackToVersion1()
    {
        var client = await _factory.ClientAsync("viewer");
        var response = await client.GetAsync("/api/v1/accounts");
        response.Headers.Contains("api-supported-versions").Should().BeTrue();
    }

    // ---------- Payables / receivables ----------

    [Fact]
    public async Task BillLifecycle_Create_Approve_Pay_PostsToTheLedger()
    {
        var client = await _factory.ClientAsync("accountant");
        var vendor = await Read<PartyDto>(await client.PostAsJsonAsync("/api/v1/vendors", new { name = "IT Vendor " + Guid.NewGuid().ToString("N")[..6] }));
        var bill = await Read<BillDto>(await client.PostAsJsonAsync("/api/v1/bills", new
        {
            vendorId = vendor.Id, number = "IT-" + UniqueCode(), amount = 800m, issueDate = "2026-05-01", dueDate = "2026-05-31"
        }));
        bill.Status.Should().Be(DocumentStatus.Draft);

        var approved = await Read<BillDto>(await client.PostAsync($"/api/v1/bills/{bill.Id}/approve", null));
        approved.JournalEntryId.Should().NotBeNull();
        var entry = await Read<JournalEntryDto>(await client.GetAsync($"/api/v1/journal-entries/{approved.JournalEntryId}"));
        entry.TotalDebit.Should().Be(entry.TotalCredit).And.Be(800m);

        var pay = await client.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/payments", new { date = "2026-06-01", amount = 800m, reference = "IT-PAY" });
        pay.StatusCode.Should().Be(HttpStatusCode.Created);
        (await Read<BillDto>(await client.GetAsync($"/api/v1/bills/{bill.Id}"))).Status.Should().Be(DocumentStatus.Paid);
    }

    [Fact]
    public async Task Overpaying_ABill_Returns422()
    {
        var client = await _factory.ClientAsync("accountant");
        var vendor = await Read<PartyDto>(await client.PostAsJsonAsync("/api/v1/vendors", new { name = "Over Vendor " + Guid.NewGuid().ToString("N")[..6] }));
        var bill = await Read<BillDto>(await client.PostAsJsonAsync("/api/v1/bills", new
        {
            vendorId = vendor.Id, number = "OV-" + UniqueCode(), amount = 100m, issueDate = "2026-05-01", dueDate = "2026-05-31"
        }));
        await client.PostAsync($"/api/v1/bills/{bill.Id}/approve", null);

        var response = await client.PostAsJsonAsync($"/api/v1/bills/{bill.Id}/payments", new { date = "2026-06-01", amount = 150m });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task InvoiceLifecycle_Create_Approve_Receive()
    {
        var client = await _factory.ClientAsync("accountant");
        var customer = await Read<PartyDto>(await client.PostAsJsonAsync("/api/v1/customers", new { name = "IT Customer " + Guid.NewGuid().ToString("N")[..6] }));
        var invoice = await Read<InvoiceDto>(await client.PostAsJsonAsync("/api/v1/invoices", new
        {
            customerId = customer.Id, number = "INV-" + UniqueCode(), amount = 1200m, issueDate = "2026-05-01", dueDate = "2026-05-31"
        }));

        var approved = await Read<InvoiceDto>(await client.PostAsync($"/api/v1/invoices/{invoice.Id}/approve", null));
        approved.Status.Should().Be(DocumentStatus.Overdue); // approved and past its (2026-05-31) due date

        var receipt = await client.PostAsJsonAsync($"/api/v1/invoices/{invoice.Id}/receipts", new { date = "2026-06-02", amount = 200m });
        receipt.StatusCode.Should().Be(HttpStatusCode.Created);
        (await Read<InvoiceDto>(await client.GetAsync($"/api/v1/invoices/{invoice.Id}"))).Outstanding.Should().Be(1000m);
    }

    [Fact]
    public async Task PayablesAging_ForSeededVendors_MatchesTheDemoData()
    {
        var client = await _factory.ClientAsync("viewer");
        var report = await Read<AgingReportDto>(await client.GetAsync("/api/v1/payables/aging"));

        var bluepeak = report.Rows.Single(r => r.PartyName == "Bluepeak Logistics");
        bluepeak.Days31To60.Should().Be(2400.50m);   // BLP-2001: 3400.50 less a 1000.00 payment, ~50 days past due
        bluepeak.Days0To30.Should().Be(960.25m);     // BLP-2002: not yet due
        report.Rows.Single(r => r.PartyName == "Alder Stationery Ltd").Days0To30.Should().Be(1150m);
        report.Rows.Single(r => r.PartyName == "Cedar Cloud Hosting").Days31To60.Should().Be(480m);
    }

    [Fact]
    public async Task ReceivablesAging_ForSeededCustomers_MatchesTheDemoData()
    {
        var client = await _factory.ClientAsync("viewer");
        var report = await Read<AgingReportDto>(await client.GetAsync("/api/v1/receivables/aging"));

        report.Rows.Single(r => r.PartyName == "Fairway Studios").Over90.Should().Be(4100m);
        var eastfield = report.Rows.Single(r => r.PartyName == "Eastfield Clinics");
        eastfield.Days61To90.Should().Be(2250m);
        eastfield.Days0To30.Should().Be(1950.50m);
        report.Rows.Single(r => r.PartyName == "Dunmore Retail Group").Days0To30.Should().Be(2800m);
    }

    // ---------- Audit ----------

    [Fact]
    public async Task Changes_AreAuditedWithTheSignedInUser()
    {
        var accountant = await _factory.ClientAsync("accountant");
        var account = await CreateAccountAsync(accountant, AccountType.Expense);

        var admin = await _factory.ClientAsync("admin");
        var logs = await Read<PagedResult<AuditLogDto>>(await admin.GetAsync($"/api/v1/audit-logs?entityName=Account&entityId={account.Id}"));

        var entry = logs.Items.Should().ContainSingle().Subject;
        entry.UserName.Should().Be("accountant");
        entry.Action.Should().Be("Added");
    }

    // ---------- Swagger ----------

    [Theory]
    [InlineData("v1")]
    [InlineData("v2")]
    public async Task SwaggerDocuments_ExistForEachApiVersion(string version)
    {
        var response = await (await _factory.ClientAsync()).GetAsync($"/swagger/{version}/swagger.json");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("MiniERP API");
    }
}
