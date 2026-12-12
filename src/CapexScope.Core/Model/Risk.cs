namespace CapexScope.Core.Model;

/// <summary>感度分析: 前提を 1 つずつ動かして、NPV がどれだけ変わるか</summary>
public static class Sensitivity
{
    public sealed record Lever(string Name, double Low, double High);

    public static IReadOnlyList<Lever> Run(Plan p)
    {
        double baseNpv = Evaluation.Evaluate(p).Npv;
        double N(Plan x) => Evaluation.Evaluate(x).Npv - baseNpv;
        var list = new List<Lever>
        {
            new("1 日の件数 ±20%", N(p with { CasesPerDay = p.CasesPerDay * 0.8 }), N(p with { CasesPerDay = p.CasesPerDay * 1.2 })),
            new("1 件の点数 ±10%", N(p with { PointsPerCase = p.PointsPerCase * 0.9 }), N(p with { PointsPerCase = p.PointsPerCase * 1.1 })),
            new("機器の価格 ±10%", N(p with { Price = (long)(p.Price * 1.1) }), N(p with { Price = (long)(p.Price * 0.9) })),
            new("保守料 ±20%", N(p with { MaintenancePerYear = (long)(p.MaintenancePerYear * 1.2) }), N(p with { MaintenancePerYear = (long)(p.MaintenancePerYear * 0.8) })),
            new("人件費 ±20%", N(p with { StaffCostPerYear = (long)(p.StaffCostPerYear * 1.2) }), N(p with { StaffCostPerYear = (long)(p.StaffCostPerYear * 0.8) })),
            new("1 年目の立ち上がり ±15 ポイント", N(p with { FirstYearRampPercent = Math.Max(0, p.FirstYearRampPercent - 15) }), N(p with { FirstYearRampPercent = Math.Min(100, p.FirstYearRampPercent + 15) })),
            new("割引率 ±1 ポイント", N(p with { DiscountRatePercent = p.DiscountRatePercent + 1 }), N(p with { DiscountRatePercent = Math.Max(0, p.DiscountRatePercent - 1) })),
        };
        if (p.YenPerPoint > 0)
            list.Add(new("診療報酬の改定 ±2%", N(p with { YenPerPoint = p.YenPerPoint * 0.98 }), N(p with { YenPerPoint = p.YenPerPoint * 1.02 })));
        // 名前の「低」はわるいほう、「高」はよいほう。大きく動くものから並べる
        return [.. list.OrderByDescending(l => Math.Abs(l.High - l.Low))];
    }
}

/// <summary>モンテカルロ・シミュレーションの不確かさの幅（どれも、今の値に対する %）</summary>
public sealed record Uncertainty
{
    /// <summary>件数のいちばん悪い場合（%）</summary>
    public double CasesLowPercent { get; init; } = 70;
    /// <summary>件数のいちばん良い場合（%）</summary>
    public double CasesHighPercent { get; init; } = 115;
    /// <summary>点数の幅（±%）</summary>
    public double PointsSpreadPercent { get; init; } = 5;
    /// <summary>保守料・人件費の幅（±%）</summary>
    public double CostSpreadPercent { get; init; } = 15;
    /// <summary>立ち上がりの幅（±ポイント）</summary>
    public double RampSpreadPoints { get; init; } = 15;
    public int Trials { get; init; } = 3000;
    public int Seed { get; init; } = 20260401;
}

/// <summary>モンテカルロの結果</summary>
public sealed record MonteCarloResult(IReadOnlyList<double> Npvs, double ProbabilityPositive, double P5, double P50, double P95, double Mean)
{
    /// <summary>NPV の分布のヒストグラム（区間の左端と数）</summary>
    public IReadOnlyList<(double From, double To, int Count)> Histogram(int bins = 24)
    {
        if (Npvs.Count == 0) return [];
        double min = Npvs[0], max = Npvs[^1];
        if (max - min < 1) max = min + 1;
        double w = (max - min) / bins;
        var counts = new int[bins];
        foreach (var v in Npvs) counts[Math.Min(bins - 1, (int)((v - min) / w))]++;
        return [.. counts.Select((c, i) => (min + w * i, min + w * (i + 1), c))];
    }
}

/// <summary>
/// モンテカルロ・シミュレーション。件数は三角分布（いちばん悪い・今の値・いちばん良い）、点数・費用・立ち上がりは一様分布で、
/// 前提をいっせいに揺らして NPV を何千回も計算し、赤字（NPV がマイナス）になる確率を出す。乱数の種を決めているので、毎回同じ結果になる。
/// </summary>
public static class MonteCarlo
{
    public static MonteCarloResult Run(Plan p, Uncertainty u)
    {
        if (u.Trials is < 100 or > 20000) throw new ArgumentOutOfRangeException(nameof(u), "試行の回数は 100〜20000 にしてください。");
        var rnd = new Random(u.Seed);
        var npvs = new double[u.Trials];
        double lo = Math.Min(u.CasesLowPercent, 100) / 100, hi = Math.Max(u.CasesHighPercent, 100) / 100;
        for (int i = 0; i < u.Trials; i++)
        {
            double cases = Triangular(rnd, lo, 1, hi);
            double points = 1 + (rnd.NextDouble() * 2 - 1) * u.PointsSpreadPercent / 100;
            double cost = 1 + (rnd.NextDouble() * 2 - 1) * u.CostSpreadPercent / 100;
            double ramp = (rnd.NextDouble() * 2 - 1) * u.RampSpreadPoints;
            var trial = p with
            {
                CasesPerDay = p.CasesPerDay * cases,
                PointsPerCase = p.PointsPerCase * points,
                MaintenancePerYear = (long)(p.MaintenancePerYear * cost),
                StaffCostPerYear = (long)(p.StaffCostPerYear * cost),
                FirstYearRampPercent = Math.Clamp(p.FirstYearRampPercent + ramp, 0, 100),
            };
            npvs[i] = Evaluation.Evaluate(trial).Npv;
        }
        Array.Sort(npvs);
        double Q(double q) => npvs[(int)Math.Round(q * (npvs.Length - 1))];
        return new MonteCarloResult(npvs, npvs.Count(v => v >= 0) / (double)npvs.Length, Q(0.05), Q(0.5), Q(0.95), npvs.Average());
    }

    /// <summary>三角分布の乱数（最小 a・最頻 c・最大 b）</summary>
    public static double Triangular(Random rnd, double a, double c, double b)
    {
        if (b - a < 1e-12) return c;
        double u = rnd.NextDouble();
        double fc = (c - a) / (b - a);
        return u < fc ? a + Math.Sqrt(u * (b - a) * (c - a)) : b - Math.Sqrt((1 - u) * (b - a) * (b - c));
    }
}
