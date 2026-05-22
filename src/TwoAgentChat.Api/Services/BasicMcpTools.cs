using System.ComponentModel;
using ModelContextProtocol.Server;

namespace TwoAgentChat.Api.Services;

[McpServerToolType]
public sealed class LoanMcpTools
{
    [McpServerTool, Description("Calculates the fixed monthly installment (PMT) for a loan.")]
    public double CalculateLoanInstallment(
        [Description("Principal loan amount.")] double principal,
        [Description("Annual interest rate in percent (e.g. 8.5 for 8.5%).")] double annualRatePercent,
        [Description("Loan term in months.")] int termMonths)
    {
        if (termMonths <= 0) return principal;
        var monthlyRate = annualRatePercent / 100.0 / 12.0;
        if (monthlyRate == 0) return Math.Round(principal / termMonths, 2);
        var pmt = principal * monthlyRate / (1 - Math.Pow(1 + monthlyRate, -termMonths));
        return Math.Round(pmt, 2);
    }

    [McpServerTool, Description("Returns the deadline date that is a given number of business days from today.")]
    public string GetApplicationDeadline(
        [Description("Number of calendar days from today for the deadline.")] int daysFromNow)
    {
        return DateTimeOffset.UtcNow.AddDays(daysFromNow).ToString("yyyy-MM-dd");
    }

    [McpServerTool, Description("Returns the list of documents required for the given loan type.")]
    public string GetRequiredDocuments(
        [Description("Type of loan, e.g. 'mortgage', 'personal', 'car', 'business'.")] string loanType)
    {
        return loanType.Trim().ToLowerInvariant() switch
        {
            "mortgage" or "hipoteczny" => """
                1. Completed loan application form
                2. Government-issued photo ID (passport or national ID card)
                3. Proof of income – last 3 months' pay slips or tax return
                4. Bank account statements – last 6 months
                5. Property valuation report
                6. Property ownership / purchase agreement
                7. Building insurance certificate
                """,
            "car" or "samochodowy" => """
                1. Completed loan application form
                2. Government-issued photo ID
                3. Proof of income – last 3 months' pay slips
                4. Bank account statements – last 3 months
                5. Vehicle registration document or purchase agreement
                6. Comprehensive car insurance certificate
                """,
            "business" or "firmowy" => """
                1. Completed business loan application form
                2. Company registration certificate (KRS / CEIDG)
                3. Last 2 years' financial statements (P&L and balance sheet)
                4. Bank account statements – last 6 months
                5. Business plan or purpose-of-funds declaration
                6. Owner's government-issued photo ID
                """,
            _ => """
                1. Completed loan application form
                2. Government-issued photo ID (passport or national ID card)
                3. Proof of income – last 3 months' pay slips
                4. Bank account statements – last 3 months
                5. Signed consent for credit history check
                """,
        };
    }
}