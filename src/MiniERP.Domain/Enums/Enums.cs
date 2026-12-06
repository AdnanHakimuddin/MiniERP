namespace MiniERP.Domain.Enums;

public enum AccountType { Asset = 1, Liability = 2, Equity = 3, Revenue = 4, Expense = 5 }

/// <summary>Draft -> Approved -> Paid. Overdue is derived: an Approved document past its due date.</summary>
public enum DocumentStatus { Draft = 1, Approved = 2, Paid = 3, Overdue = 4 }

public enum JournalSource { Manual = 1, Bill = 2, BillPayment = 3, Invoice = 4, Receipt = 5 }

public enum UserRole { Viewer = 1, Accountant = 2, Admin = 3 }

public enum AgingBucket { Days0To30 = 1, Days31To60 = 2, Days61To90 = 3, Over90 = 4 }
