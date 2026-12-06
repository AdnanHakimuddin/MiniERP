using FluentAssertions;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;

namespace MiniERP.UnitTests.Domain;

public class AccountTests
{
    [Theory]
    [InlineData(AccountType.Asset, true)]
    [InlineData(AccountType.Expense, true)]
    [InlineData(AccountType.Liability, false)]
    [InlineData(AccountType.Equity, false)]
    [InlineData(AccountType.Revenue, false)]
    public void IsDebitNormal_FollowsAccountType(AccountType type, bool expected) =>
        new Account { Type = type }.IsDebitNormal.Should().Be(expected);

    [Fact]
    public void NaturalAmount_DebitNormalAccount_IncreasesWithDebits() =>
        new Account { Type = AccountType.Asset }.NaturalAmount(100m, 30m).Should().Be(70m);

    [Fact]
    public void NaturalAmount_CreditNormalAccount_IncreasesWithCredits() =>
        new Account { Type = AccountType.Revenue }.NaturalAmount(30m, 100m).Should().Be(70m);
}
