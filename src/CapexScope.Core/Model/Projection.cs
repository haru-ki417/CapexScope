namespace CapexScope.Core.Model;

/// <summary>1 年分の見込み（Year 0 は導入のとき）</summary>
public sealed record YearRow
{
    public int Year { get; init; }
    public double Cases { get; init; }
    public long Revenue { get; init; }
    public long AvoidedCost { get; init; }
    public long Material { get; init; }
    public long Maintenance { get; init; }
    public long Staff { get; init; }
    public long Utility { get; init; }
    public long OtherFixed { get; init; }
    public long CashCosts => Material + Maintenance + Staff + Utility + OtherFixed;
    /// <summary>償却前の利益（収益 + なくなる費用 − 現金で払う費用）</summary>
    public long Ebitda => Revenue + AvoidedCost - CashCosts;
    public long Depreciation { get; init; }
    public long LeasePayment { get; init; }
    public long Interest { get; init; }
    /// <summary>使い終わったときの売却・除却の損益（売却額 − 帳簿価額 − 撤去費）</summary>
    public long DisposalGainLoss { get; init; }
    public long PretaxProfit => Ebitda - Depreciation - LeasePayment - Interest + DisposalGainLoss;
    public long Tax { get; init; }
    public long NetIncome => PretaxProfit - Tax;
    /// <summary>機器への支出（Year 0 の購入）と、最後の売却・撤去の出入り</summary>
    public long InvestmentFlow { get; init; }
    /// <summary>借入の出入り（Year 0 の借入、返済の元金はマイナス）</summary>
    public long LoanFlow { get; init; }
    /// <summary>その年に手元に残るお金（選んだ資金の出し方で）</summary>
    public long CashFlow { get; init; }
    public long Cumulative { get; init; }
    public long LoanBalance { get; init; }
}

/// <summary>計画を、年ごとの見込みにする</summary>
public static class Projection
{
    public static IReadOnlyList<YearRow> Build(Plan p) => Build(p, p.Financing);

    public static IReadOnlyList<YearRow> Build(Plan p, FinancingKind financing)
    {
        double t = p.TaxRatePercent / 100;
        bool own = financing != FinancingKind.Lease;
        long acq = p.AcquisitionCost;
        var dep = own ? DepreciationSchedule(p) : [];
        var loan = financing == FinancingKind.Loan ? Loan.Schedule((long)Math.Round(acq * p.LoanPercent / 100), p.LoanRatePercent, p.LoanYears, p.Repayment) : [];
        long loanAmount = loan.Count > 0 ? loan[0].OpeningBalance : 0;

        var rows = new List<YearRow>();
        long cumulative = own ? -acq + loanAmount : 0;
        rows.Add(new YearRow
        {
            Year = 0,
            InvestmentFlow = own ? -acq : 0,
            LoanFlow = loanAmount,
            CashFlow = cumulative,
            Cumulative = cumulative,
            LoanBalance = loanAmount,
        });

        long accumulated = 0;
        double baseCases = p.CasesPerDay * p.OperatingDays;
        for (int y = 1; y <= p.Years; y++)
        {
            double cases = y == 1 ? baseCases * p.FirstYearRampPercent / 100 : baseCases * Math.Pow(1 + p.CaseGrowthPercent / 100, y - 2);
            double infl = Math.Pow(1 + p.CostInflationPercent / 100, y - 1);
            long revenue = (long)Math.Round(cases * p.PointsPerCase * p.YenPerPoint * p.CollectionPercent / 100);
            long depY = own && y <= dep.Count ? dep[y - 1] : 0;
            accumulated += depY;
            long lease = financing == FinancingKind.Lease
                ? (long)Math.Round(acq * p.LeaseMonthlyRatePercent / 100 * 12 / (y > p.LeaseYears ? 10.0 : 1.0)) // 再リースは年 1 か月分
                : 0;
            var loanRow = y <= loan.Count ? loan[y - 1] : null;
            long interest = loanRow?.Interest ?? 0;
            long principal = loanRow?.Principal ?? 0;

            // 最後の年: 売却・撤去。持っている機器なら、残りの帳簿価額を落とす
            long disposal = 0, investment = 0;
            if (y == p.Years)
            {
                long bookValue = own ? acq - accumulated : 0;
                long salvage = own ? p.SalvageValue : 0;
                disposal = salvage - bookValue - p.RemovalCost;
                investment = salvage - p.RemovalCost;
            }

            var row = new YearRow
            {
                Year = y,
                Cases = cases,
                Revenue = revenue,
                AvoidedCost = (long)Math.Round(p.AvoidedCostPerYear * infl),
                Material = (long)Math.Round(cases * p.MaterialPerCase * infl),
                Maintenance = y > p.WarrantyYears ? (long)Math.Round(p.MaintenancePerYear * infl) : 0,
                Staff = (long)Math.Round(p.StaffCostPerYear * infl),
                Utility = (long)Math.Round(p.UtilityPerYear * infl),
                OtherFixed = (long)Math.Round(p.OtherFixedPerYear * infl),
                Depreciation = depY,
                LeasePayment = lease,
                Interest = interest,
                DisposalGainLoss = disposal,
                InvestmentFlow = investment,
                LoanFlow = -principal,
                LoanBalance = loanRow?.ClosingBalance ?? 0,
            };
            // 税は、ほかの事業の利益と相殺できる（赤字の年は税が減る）として計算する
            long tax = (long)Math.Round(row.PretaxProfit * t);
            // 手元に残るお金 = 償却前の利益 − 税 − リース料 − 利息 + 売却・撤去 − 元金の返済
            long cash = row.Ebitda - tax - lease - interest + investment - principal;
            cumulative += cash;
            rows.Add(row with { Tax = tax, CashFlow = cash, Cumulative = cumulative });
        }
        // 借入が使う年数より長いとき、最後の年に残りを返す
        if (financing == FinancingKind.Loan && p.LoanYears > p.Years)
        {
            var last = rows[^1];
            long rest = last.LoanBalance;
            rows[^1] = last with { LoanFlow = last.LoanFlow - rest, CashFlow = last.CashFlow - rest, Cumulative = last.Cumulative - rest, LoanBalance = 0 };
        }
        return rows;
    }

    /// <summary>年ごとの減価償却費（税法の方法。最後に 1 円を残す）</summary>
    public static IReadOnlyList<long> DepreciationSchedule(Plan p)
    {
        var cls = AssetClasses.Get(p.AssetClassId);
        var method = cls.Intangible ? DepreciationMethod.StraightLine : p.Method;
        return [.. Depreciation.Schedule(p.AcquisitionCost, 0, p.UsefulLife, method).Select(r => r.Amount)];
    }
}

/// <summary>借入の返済の予定表</summary>
public sealed record LoanRow(int Year, long OpeningBalance, long Interest, long Principal, long ClosingBalance)
{
    public long Payment => Interest + Principal;
}

public static class Loan
{
    public static IReadOnlyList<LoanRow> Schedule(long amount, double ratePercent, int years, RepaymentKind kind)
    {
        var rows = new List<LoanRow>();
        if (amount <= 0 || years <= 0) return rows;
        double r = ratePercent / 100;
        double payment = r == 0 ? (double)amount / years : amount * r / (1 - Math.Pow(1 + r, -years));
        long balance = amount;
        for (int y = 1; y <= years; y++)
        {
            long interest = (long)Math.Round(balance * r);
            long principal = kind == RepaymentKind.EqualPayment ? (long)Math.Round(payment) - interest : (long)Math.Round((double)amount / years);
            if (y == years) principal = balance;
            principal = Math.Clamp(principal, 0, balance);
            rows.Add(new LoanRow(y, balance, interest, principal, balance - principal));
            balance -= principal;
        }
        return rows;
    }
}
