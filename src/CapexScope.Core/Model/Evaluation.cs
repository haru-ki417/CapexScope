namespace CapexScope.Core.Model;

/// <summary>投資の判断の数字</summary>
/// <param name="Npv">正味現在価値（将来のお金を割引率で今の価値に直して足したもの）</param>
/// <param name="Irr">内部収益率（NPV が 0 になる割引率。%）。求められないときは NaN</param>
/// <param name="Payback">回収期間（年）。期間のうちに回収できなければ NaN</param>
/// <param name="DiscountedPayback">割引回収期間（年）</param>
/// <param name="TotalCashFlow">期間全体で手元に残るお金の合計（割り引かない）</param>
/// <param name="AverageNetIncome">年平均の利益（税引後）</param>
/// <param name="AccountingRoi">投資利益率（年平均の利益 ÷ 取得価額、%）</param>
public sealed record Metrics(double Npv, double Irr, double Payback, double DiscountedPayback, long TotalCashFlow, double AverageNetIncome, double AccountingRoi)
{
    public bool IsWorthIt => Npv >= 0;
}

public static class Evaluation
{
    public static Metrics Evaluate(Plan p) => Evaluate(p, p.Financing);

    public static Metrics Evaluate(Plan p, FinancingKind financing)
    {
        var rows = Projection.Build(p, financing);
        var flows = rows.Select(r => (double)r.CashFlow).ToList();
        double r = p.DiscountRatePercent / 100;
        double npv = Npv(flows, r);
        // 最初にお金を出さない（リース・全額の借入）ときは、IRR と回収期間は意味がないので出さない
        bool invests = flows.Count > 0 && flows[0] < 0;
        double irr = invests ? Irr(flows) : double.NaN;
        var years = rows.Skip(1).ToList();
        double avgNi = years.Count == 0 ? 0 : years.Average(x => (double)x.NetIncome);
        return new Metrics(npv, irr, invests ? Payback(flows, 0) : double.NaN, invests ? Payback(flows, r) : double.NaN, rows.Sum(x => x.CashFlow), avgNi, p.AcquisitionCost == 0 ? double.NaN : avgNi / p.AcquisitionCost * 100);
    }

    /// <summary>正味現在価値。flows[0] は今（割り引かない）、flows[k] は k 年後</summary>
    public static double Npv(IReadOnlyList<double> flows, double rate)
    {
        double sum = 0;
        for (int k = 0; k < flows.Count; k++) sum += flows[k] / Math.Pow(1 + rate, k);
        return sum;
    }

    /// <summary>
    /// 内部収益率（%）。NPV(rate) = 0 となる rate を二分法で探す（−99%〜1000%）。
    /// お金の出入りの符号が 1 回だけ変わる（はじめに出て、あとで入る）ときに 1 つに決まる。
    /// </summary>
    public static double Irr(IReadOnlyList<double> flows)
    {
        if (flows.Count < 2 || !flows.Any(f => f < 0) || !flows.Any(f => f > 0)) return double.NaN;
        double lo = -0.99, hi = 10;
        double fLo = Npv(flows, lo), fHi = Npv(flows, hi);
        if (Math.Sign(fLo) == Math.Sign(fHi)) return double.NaN;
        for (int i = 0; i < 200; i++)
        {
            double mid = (lo + hi) / 2;
            double f = Npv(flows, mid);
            if (Math.Abs(f) < 1e-6 || hi - lo < 1e-10) return mid * 100;
            if (Math.Sign(f) == Math.Sign(fLo)) { lo = mid; fLo = f; } else hi = mid;
        }
        return (lo + hi) / 2 * 100;
    }

    /// <summary>回収期間（年）。累計が 0 を超える年を、その年の中で直線で補間する</summary>
    public static double Payback(IReadOnlyList<double> flows, double rate)
    {
        double cum = 0;
        for (int k = 0; k < flows.Count; k++)
        {
            double d = flows[k] / Math.Pow(1 + rate, k);
            double before = cum;
            cum += d;
            if (k > 0 && before < 0 && cum >= 0) return k - 1 + (-before / d);
            if (k == 0 && cum >= 0) return 0;
        }
        return double.NaN;
    }

    /// <summary>NPV が 0 になる 1 日の件数（ほかは今のまま）。求められないときは NaN</summary>
    public static double BreakEvenCases(Plan p)
    {
        double f(double c) => Evaluate(p with { CasesPerDay = c }).Npv;
        double lo = 0, hi = Math.Max(1, p.CasesPerDay * 4);
        if (f(lo) >= 0) return 0;
        if (f(hi) < 0) { hi = 1000; if (f(hi) < 0) return double.NaN; }
        for (int i = 0; i < 60; i++)
        {
            double mid = (lo + hi) / 2;
            if (f(mid) >= 0) hi = mid; else lo = mid;
        }
        return hi;
    }

    /// <summary>資金の出し方 3 つを比べる（同じ計画で、出し方だけを変える）</summary>
    public static IReadOnlyList<(FinancingKind Kind, Metrics Metrics, long TotalPayments)> CompareFinancing(Plan p) =>
        [.. Enum.GetValues<FinancingKind>().Select(k =>
        {
            var rows = Projection.Build(p, k);
            long payments = k switch
            {
                FinancingKind.Lease => rows.Sum(r => r.LeasePayment),
                FinancingKind.Loan => p.AcquisitionCost + rows.Sum(r => r.Interest),
                _ => p.AcquisitionCost,
            };
            return (k, Evaluate(p, k), payments);
        })];
}

public static class FinancingText
{
    public static string Label(this FinancingKind k) => k switch
    {
        FinancingKind.Cash => "手元の資金で購入",
        FinancingKind.Loan => "借り入れて購入",
        FinancingKind.Lease => "リース",
        _ => k.ToString(),
    };

    public static string Label(this RepaymentKind k) => k == RepaymentKind.EqualPayment ? "元利均等" : "元金均等";

    public static string Label(this DepreciationMethod m) => m == DepreciationMethod.DecliningBalance200 ? "200% 定率法" : "定額法";
}
