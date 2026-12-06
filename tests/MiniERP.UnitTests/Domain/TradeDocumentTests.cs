using FluentAssertions;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;

namespace MiniERP.UnitTests.Domain;

public class TradeDocumentTests
{
    private static readonly DateTime Today = new(2026, 6, 30);

    private static Bill NewBill(decimal amount = 1000m, int dueInDays = 15) => new()
    {
        Number = "B-1", Amount = amount, IssueDate = Today.AddDays(-15), DueDate = Today.AddDays(dueInDays)
    };

    private static Invoice NewInvoice(decimal amount = 1000m, int dueInDays = 15) => new()
    {
        Number = "I-1", Amount = amount, IssueDate = Today.AddDays(-15), DueDate = Today.AddDays(dueInDays)
    };

    [Fact]
    public void NewDocument_StartsAsDraft_WithNothingPaid()
    {
        var bill = NewBill();
        bill.Status.Should().Be(DocumentStatus.Draft);
        bill.PaidAmount.Should().Be(0);
        bill.Outstanding.Should().Be(1000m);
    }

    [Fact]
    public void Approve_FromDraft_SetsApproved()
    {
        var bill = NewBill();
        bill.Approve();
        bill.Status.Should().Be(DocumentStatus.Approved);
    }

    [Fact]
    public void Approve_Twice_Throws()
    {
        var bill = NewBill();
        bill.Approve();
        var act = () => bill.Approve();
        act.Should().Throw<DomainException>().WithMessage("*Draft*");
    }

    [Fact]
    public void Approve_ZeroAmount_Throws()
    {
        var bill = NewBill(amount: 0);
        var act = () => bill.Approve();
        act.Should().Throw<DomainException>().WithMessage("*positive amount*");
    }

    [Fact]
    public void ApplyPayment_OnDraft_Throws()
    {
        var bill = NewBill();
        var act = () => bill.ApplyPayment(100m);
        act.Should().Throw<DomainException>().WithMessage("*Approved*");
    }

    [Fact]
    public void ApplyPayment_Partial_KeepsApproved_AndReducesOutstanding()
    {
        var bill = NewBill();
        bill.Approve();
        bill.ApplyPayment(400m);

        bill.Status.Should().Be(DocumentStatus.Approved);
        bill.PaidAmount.Should().Be(400m);
        bill.Outstanding.Should().Be(600m);
    }

    [Fact]
    public void ApplyPayment_InTwoSteps_ThatSumToTotal_MarksPaid()
    {
        var bill = NewBill();
        bill.Approve();
        bill.ApplyPayment(400m);
        bill.ApplyPayment(600m);

        bill.Status.Should().Be(DocumentStatus.Paid);
        bill.Outstanding.Should().Be(0);
    }

    [Fact]
    public void ApplyPayment_MoreThanOutstanding_Throws()
    {
        var bill = NewBill();
        bill.Approve();
        bill.ApplyPayment(900m);
        var act = () => bill.ApplyPayment(100.01m);
        act.Should().Throw<DomainException>().WithMessage("*exceeds the outstanding*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ApplyPayment_NonPositive_Throws(int amount)
    {
        var bill = NewBill();
        bill.Approve();
        var act = () => bill.ApplyPayment(amount);
        act.Should().Throw<DomainException>().WithMessage("*greater than zero*");
    }

    [Fact]
    public void ApplyPayment_OnPaidBill_Throws()
    {
        var bill = NewBill();
        bill.Approve();
        bill.ApplyPayment(1000m);
        var act = () => bill.ApplyPayment(1m);
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void EffectiveStatus_ApprovedAndPastDue_IsOverdue()
    {
        var bill = NewBill(dueInDays: -1);
        bill.Approve();
        bill.GetEffectiveStatus(Today).Should().Be(DocumentStatus.Overdue);
    }

    [Fact]
    public void EffectiveStatus_DueToday_IsNotOverdue()
    {
        var bill = NewBill(dueInDays: 0);
        bill.Approve();
        bill.GetEffectiveStatus(Today).Should().Be(DocumentStatus.Approved);
    }

    [Fact]
    public void EffectiveStatus_PaidBillPastDue_StaysPaid()
    {
        var bill = NewBill(dueInDays: -30);
        bill.Approve();
        bill.ApplyPayment(1000m);
        bill.GetEffectiveStatus(Today).Should().Be(DocumentStatus.Paid);
    }

    [Fact]
    public void EffectiveStatus_DraftPastDue_StaysDraft()
    {
        NewBill(dueInDays: -30).GetEffectiveStatus(Today).Should().Be(DocumentStatus.Draft);
    }

    [Fact]
    public void Invoice_FollowsTheSameLifecycle()
    {
        var invoice = NewInvoice();
        invoice.Approve();
        invoice.ApplyReceipt(250m);
        invoice.Status.Should().Be(DocumentStatus.Approved);
        invoice.ApplyReceipt(750m);
        invoice.Status.Should().Be(DocumentStatus.Paid);
    }

    [Fact]
    public void Invoice_OverReceipt_Throws()
    {
        var invoice = NewInvoice(500m);
        invoice.Approve();
        var act = () => invoice.ApplyReceipt(500.01m);
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Invoice_ReceiptOnDraft_Throws()
    {
        var act = () => NewInvoice().ApplyReceipt(10m);
        act.Should().Throw<DomainException>();
    }
}
