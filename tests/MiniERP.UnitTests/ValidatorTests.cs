using FluentAssertions;
using FluentValidation.TestHelper;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Application.Validators;
using MiniERP.Domain.Enums;

namespace MiniERP.UnitTests;

public class ValidatorTests
{
    private static readonly DateTime Today = new(2026, 6, 30);

    [Fact]
    public void CreateAccount_Valid_Passes() =>
        new CreateAccountRequestValidator().TestValidate(new CreateAccountRequest { Code = "1000", Name = "Cash", Type = AccountType.Asset })
            .ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData("")]
    [InlineData("A1")]
    [InlineData("has space")]
    [InlineData("WAY-TOO-LONG-CODE")]
    public void CreateAccount_BadCode_Fails(string code) =>
        new CreateAccountRequestValidator().TestValidate(new CreateAccountRequest { Code = code, Name = "X", Type = AccountType.Asset })
            .ShouldHaveValidationErrorFor(x => x.Code);

    [Fact]
    public void CreateAccount_UnknownType_Fails() =>
        new CreateAccountRequestValidator().TestValidate(new CreateAccountRequest { Code = "1000", Name = "X", Type = (AccountType)99 })
            .ShouldHaveValidationErrorFor(x => x.Type);

    private static CreateJournalEntryRequest Entry(params JournalLineRequest[] lines) =>
        new() { Date = Today, Description = "Test", Lines = lines.ToList() };

    private static JournalLineRequest Line(decimal debit, decimal credit) =>
        new() { AccountId = Guid.NewGuid(), Debit = debit, Credit = credit };

    [Fact]
    public void JournalEntry_WithTwoValidLines_Passes() =>
        new CreateJournalEntryRequestValidator().TestValidate(Entry(Line(10, 0), Line(0, 10))).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void JournalEntry_WithOneLine_Fails() =>
        new CreateJournalEntryRequestValidator().TestValidate(Entry(Line(10, 0))).ShouldHaveValidationErrorFor(x => x.Lines);

    [Fact]
    public void JournalEntry_WithoutDescription_Fails()
    {
        var request = Entry(Line(10, 0), Line(0, 10));
        request.Description = "";
        new CreateJournalEntryRequestValidator().TestValidate(request).ShouldHaveValidationErrorFor(x => x.Description);
    }

    [Fact]
    public void JournalEntry_LineWithBothSides_Fails() =>
        new CreateJournalEntryRequestValidator().TestValidate(Entry(Line(10, 10), Line(0, 10)))
            .ShouldHaveAnyValidationError();

    [Fact]
    public void JournalEntry_LineWithNegativeAmount_Fails() =>
        new CreateJournalEntryRequestValidator().TestValidate(Entry(Line(-10, 0), Line(0, 10)))
            .ShouldHaveAnyValidationError();

    [Fact]
    public void JournalEntry_UnbalancedButWellFormed_PassesValidation_BecauseTheDomainOwnsThatRule() =>
        new CreateJournalEntryRequestValidator().TestValidate(Entry(Line(10, 0), Line(0, 9)))
            .ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void CreateBill_DueDateBeforeIssueDate_Fails() =>
        new CreateBillRequestValidator().TestValidate(new CreateBillRequest
        {
            VendorId = Guid.NewGuid(), Number = "B-1", Amount = 10m, IssueDate = Today, DueDate = Today.AddDays(-1)
        }).ShouldHaveValidationErrorFor(x => x.DueDate);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void CreateBill_NonPositiveAmount_Fails(int amount) =>
        new CreateBillRequestValidator().TestValidate(new CreateBillRequest
        {
            VendorId = Guid.NewGuid(), Number = "B-1", Amount = amount, IssueDate = Today, DueDate = Today
        }).ShouldHaveValidationErrorFor(x => x.Amount);

    [Fact]
    public void CreateBill_ThreeDecimalPlaces_Fails() =>
        new CreateBillRequestValidator().TestValidate(new CreateBillRequest
        {
            VendorId = Guid.NewGuid(), Number = "B-1", Amount = 10.123m, IssueDate = Today, DueDate = Today
        }).ShouldHaveValidationErrorFor(x => x.Amount);

    [Fact]
    public void CreateInvoice_Valid_Passes() =>
        new CreateInvoiceRequestValidator().TestValidate(new CreateInvoiceRequest
        {
            CustomerId = Guid.NewGuid(), Number = "I-1", Amount = 99.99m, IssueDate = Today, DueDate = Today.AddDays(30)
        }).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Settlement_NegativeAmount_Fails() =>
        new CreateSettlementRequestValidator().TestValidate(new CreateSettlementRequest { Date = Today, Amount = -5m })
            .ShouldHaveValidationErrorFor(x => x.Amount);

    [Fact]
    public void Register_ShortPassword_Fails() =>
        new RegisterUserRequestValidator().TestValidate(new RegisterUserRequest { Username = "newuser", Email = "n@example.com", Password = "short" })
            .ShouldHaveValidationErrorFor(x => x.Password);

    [Fact]
    public void Party_InvalidEmail_Fails() =>
        new CreatePartyRequestValidator().TestValidate(new CreatePartyRequest { Name = "Acme", Email = "not-an-email" })
            .ShouldHaveValidationErrorFor(x => x.Email);

    [Fact]
    public void PageQuery_ClampsPageAndPageSize()
    {
        var q = new PageQuery { Page = -3, PageSize = 5000 };
        q.Page.Should().Be(1);
        q.PageSize.Should().Be(100);
        new PageQuery { PageSize = 0 }.PageSize.Should().Be(1);
    }

    [Fact]
    public void PagedResult_ComputesTotalPages()
    {
        var page = new PagedResult<int> { Items = new[] { 1, 2 }, Page = 1, PageSize = 2, TotalCount = 5 };
        page.TotalPages.Should().Be(3);
        page.Map(x => x * 2).Items.Should().Equal(2, 4);
    }
}
