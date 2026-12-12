using System.Text.Json.Nodes;
using CapexScope.Core.Model;

namespace CapexScope.Tests;

public class ModelTests
{
    /// <summary>手で計算できる、税も値上がりもない計画</summary>
    private static Plan Simple() => new()
    {
        Price = 1_000_000,
        Installation = 0,
        UsefulLife = 5,
        Method = DepreciationMethod.StraightLine,
        Years = 5,
        SalvageValue = 0,
        RemovalCost = 0,
        CasesPerDay = 1,
        OperatingDays = 100,
        PointsPerCase = 100,       // 1 件 1,000 円、1 年 100 件 → 100,000 円… は少ないので
        YenPerPoint = 30,          // 1 件 3,000 円、1 年 300,000 円
        FirstYearRampPercent = 100,
        CaseGrowthPercent = 0,
        CollectionPercent = 100,
        MaintenancePerYear = 0,
        MaterialPerCase = 0,
        StaffCostPerYear = 0,
        UtilityPerYear = 0,
        CostInflationPercent = 0,
        Financing = FinancingKind.Cash,
        TaxRatePercent = 0,
        DiscountRatePercent = 10,
    };

    [Fact]
    public void NPVは割り引いて足した値()
    {
        double[] flows = [-1000, 500, 500, 500];
        Assert.Equal(-1000 + 500 / 1.1 + 500 / 1.21 + 500 / 1.331, Evaluation.Npv(flows, 0.1), 6);
        Assert.Equal(500, Evaluation.Npv(flows, 0), 9);
    }

    [Fact]
    public void IRRではNPVがちょうど0になる()
    {
        double[] flows = [-1000, 300, 400, 500];
        double irr = Evaluation.Irr(flows);
        Assert.Equal(0, Evaluation.Npv(flows, irr / 100), 4);
        Assert.Equal(8.896, irr, 2); // よく知られた例（約 8.9%）
        Assert.True(double.IsNaN(Evaluation.Irr([100, 200])));
    }

    [Fact]
    public void 回収期間は累計が0を超える年を補間する()
    {
        double[] flows = [-1000, 400, 400, 400];
        Assert.Equal(2.5, Evaluation.Payback(flows, 0), 9);
        Assert.True(double.IsNaN(Evaluation.Payback([-1000, 100, 100], 0)));
    }

    [Fact]
    public void 簡単な計画_毎年30万円で100万円の機器_5年()
    {
        var p = Simple();
        var rows = Projection.Build(p);
        Assert.Equal(6, rows.Count);
        Assert.Equal(-1_000_000, rows[0].CashFlow);
        Assert.All(rows.Skip(1), r => Assert.Equal(300_000, r.Revenue));
        // 税がないので、毎年 30 万円が手元に残る
        Assert.All(rows.Skip(1), r => Assert.Equal(300_000, r.CashFlow));
        var m = Evaluation.Evaluate(p);
        double expected = -1_000_000 + Enumerable.Range(1, 5).Sum(k => 300_000 / Math.Pow(1.1, k));
        Assert.Equal(expected, m.Npv, 3);
        Assert.Equal(1_000_000 / 300_000.0, m.Payback, 9);
        Assert.Equal(15.24, m.Irr, 1);
    }

    [Fact]
    public void 税があると_減価償却の分だけ税が減る()
    {
        var p = Simple() with { TaxRatePercent = 30 };
        var rows = Projection.Build(p);
        // 減価償却（税法の定額法 5 年: 償却率 0.200）= 200,000 円。利益 = 300,000 − 200,000 = 100,000、税 30,000
        Assert.Equal(200_000, rows[1].Depreciation);
        Assert.Equal(30_000, rows[1].Tax);
        Assert.Equal(270_000, rows[1].CashFlow);
        // 最後の年は 1 円の帳簿価額を除却する
        Assert.Equal(-1, rows[5].DisposalGainLoss);
    }

    [Fact]
    public void 使う年数が耐用年数より短いと_残りの帳簿価額を最後の年に落とす()
    {
        var p = Simple() with { Years = 3, TaxRatePercent = 30 };
        var rows = Projection.Build(p);
        Assert.Equal(-(1_000_000 - 600_000), rows[3].DisposalGainLoss);
        Assert.True(rows[3].Tax < rows[2].Tax);
    }

    [Fact]
    public void 立ち上がり_伸び_保証期間_値上がり()
    {
        var p = Simple() with { FirstYearRampPercent = 50, CaseGrowthPercent = 10, MaintenancePerYear = 100_000, WarrantyYears = 2, CostInflationPercent = 10 };
        var rows = Projection.Build(p);
        Assert.Equal(150_000, rows[1].Revenue);
        Assert.Equal(300_000, rows[2].Revenue);
        Assert.Equal(330_000, rows[3].Revenue);
        Assert.Equal(0, rows[1].Maintenance);
        Assert.Equal(0, rows[2].Maintenance);
        Assert.Equal(121_000, rows[3].Maintenance); // 3 年目は 1.1^2
    }

    [Theory]
    [InlineData(RepaymentKind.EqualPayment)]
    [InlineData(RepaymentKind.EqualPrincipal)]
    public void 借入はすべて返し_利息は残高にかかる(RepaymentKind kind)
    {
        var s = Loan.Schedule(10_000_000, 2, 5, kind);
        Assert.Equal(5, s.Count);
        Assert.Equal(10_000_000, s.Sum(r => r.Principal));
        Assert.Equal(0, s[^1].ClosingBalance);
        Assert.Equal(200_000, s[0].Interest);
        if (kind == RepaymentKind.EqualPayment)
            Assert.True(s.Take(4).Select(r => r.Payment).Distinct().Count() <= 2); // 端数の丸めで 1 円ずれることはある
        else
            Assert.All(s, r => Assert.Equal(2_000_000, r.Principal));
    }

    [Fact]
    public void 借入の計画では_利息の分だけ手元のお金が減り_元金の返済も出ていく()
    {
        var p = Simple() with { Financing = FinancingKind.Loan, LoanPercent = 100, LoanRatePercent = 0, LoanYears = 5 };
        var rows = Projection.Build(p);
        Assert.Equal(0, rows[0].CashFlow);
        Assert.All(rows.Skip(1), r => Assert.Equal(100_000, r.CashFlow)); // 30 万 − 元金 20 万
        // 金利 0・税 0 なら、割り引かない合計は現金で買うのと同じ
        Assert.Equal(Projection.Build(Simple()).Sum(r => r.CashFlow), rows.Sum(r => r.CashFlow));
        Assert.True(double.IsNaN(Evaluation.Evaluate(p).Irr)); // 最初の支出がないので IRR は出さない
    }

    [Fact]
    public void リースは機器を持たないので償却がなく_リース料が費用になる()
    {
        var p = Simple() with { Financing = FinancingKind.Lease, LeaseMonthlyRatePercent = 2, LeaseYears = 5 };
        var rows = Projection.Build(p);
        Assert.Equal(0, rows[0].CashFlow);
        Assert.All(rows.Skip(1), r => Assert.Equal(0, r.Depreciation));
        Assert.All(rows.Skip(1), r => Assert.Equal(240_000, r.LeasePayment));
        // 再リースは年 1 か月分
        var longer = Projection.Build(p with { Years = 7 });
        Assert.Equal(24_000, longer[6].LeasePayment);
    }

    [Fact]
    public void 資金の出し方の比較は3つ()
    {
        var c = Evaluation.CompareFinancing(SamplePlans.Create()[2]);
        Assert.Equal(3, c.Count);
        Assert.Equal(c.First(x => x.Kind == FinancingKind.Cash).TotalPayments, SamplePlans.Create()[2].AcquisitionCost);
        Assert.True(c.First(x => x.Kind == FinancingKind.Lease).TotalPayments > c.First(x => x.Kind == FinancingKind.Cash).TotalPayments);
    }

    [Fact]
    public void 損益分岐の件数ではNPVがほぼ0()
    {
        var p = SamplePlans.Create()[0];
        double be = Evaluation.BreakEvenCases(p);
        Assert.InRange(be, 1, p.CasesPerDay * 2);
        Assert.InRange(Evaluation.Evaluate(p with { CasesPerDay = be }).Npv, -1_000, 50_000);
    }

    [Fact]
    public void 感度分析は影響の大きい順で_件数を増やすとNPVが上がる()
    {
        var s = Sensitivity.Run(SamplePlans.Create()[0]);
        for (int i = 1; i < s.Count; i++) Assert.True(Math.Abs(s[i - 1].High - s[i - 1].Low) >= Math.Abs(s[i].High - s[i].Low));
        var cases = s.First(x => x.Name.StartsWith("1 日の件数", StringComparison.Ordinal));
        Assert.True(cases.High > 0 && cases.Low < 0);
    }

    [Fact]
    public void モンテカルロは毎回同じ結果で_分位は順に並ぶ()
    {
        var p = SamplePlans.Create()[0];
        var a = MonteCarlo.Run(p, new Uncertainty { Trials = 500 });
        var b = MonteCarlo.Run(p, new Uncertainty { Trials = 500 });
        Assert.Equal(a.P50, b.P50);
        Assert.True(a.P5 <= a.P50 && a.P50 <= a.P95);
        Assert.InRange(a.ProbabilityPositive, 0, 1);
        Assert.Equal(500, a.Histogram().Sum(h => h.Count));
    }

    [Fact]
    public void 三角分布の平均は_3つの値の平均()
    {
        var rnd = new Random(1);
        double mean = Enumerable.Range(0, 200_000).Average(_ => MonteCarlo.Triangular(rnd, 0.7, 1, 1.15));
        Assert.Equal((0.7 + 1 + 1.15) / 3, mean, 2);
    }

    [Fact]
    public void LedgerScopeへの仕訳_取得_借入_月割の減価償却()
    {
        var p = SamplePlans.Create()[0];
        var json = JournalExport.Create(p, new JournalExport.Options(new DateOnly(2026, 10, 1), new DateOnly(2027, 3, 31)));
        var node = JsonNode.Parse(json)!;
        Assert.Equal("scope.journal", (string?)node["format"]);
        var entries = node["entries"]!.AsArray();
        Assert.Equal(3, entries.Count);
        Assert.Equal(p.AcquisitionCost, (long)entries[0]!["lines"]![0]!["amount"]!);
        Assert.True((bool)entries[2]!["adjusting"]!);
        // 10 月〜3 月の 6 か月分: 103,000,000 × 0.333 × 6/12
        Assert.Equal((long)Math.Floor(103_000_000 * 0.333m * 6 / 12), (long)entries[2]!["lines"]![0]!["amount"]!);
        Assert.Throws<InvalidOperationException>(() => JournalExport.Create(p with { Financing = FinancingKind.Lease }, new JournalExport.Options(new DateOnly(2026, 10, 1), new DateOnly(2027, 3, 31))));
    }

    [Fact]
    public void 計画の保存と読み込み()
    {
        var plans = SamplePlans.Create();
        var back = PlanFile.Load(PlanFile.Save(plans));
        Assert.Equal(plans.Count, back.Count);
        Assert.Equal(plans[1], back[1]);
        Assert.Throws<InvalidDataException>(() => PlanFile.Load("{\"format\":\"x\"}"));
    }

    [Fact]
    public void おかしな値は理由を返す()
    {
        Assert.Empty(SamplePlans.Create()[0].Problems());
        Assert.NotEmpty((Simple() with { Price = 0 }).Problems());
        Assert.NotEmpty((Simple() with { UsefulLife = 12, Method = DepreciationMethod.DecliningBalance200 }).Problems());
        Assert.NotEmpty((Simple() with { TaxRatePercent = 90 }).Problems());
    }

    [Fact]
    public void 見本の3つの計画は_それぞれ違う結論になる()
    {
        var plans = SamplePlans.Create();
        // CT: 黒字だが、件数が減ると赤字になりうる
        var ct = MonteCarlo.Run(plans[0], new Uncertainty { Trials = 1000 });
        Assert.InRange(ct.ProbabilityPositive, 0.5, 0.95);
        // MRI: ほとんど NPV 0 の、ぎりぎりの更新
        Assert.InRange(Evaluation.Evaluate(plans[1] with { Financing = FinancingKind.Cash }).Npv, -10_000_000, 10_000_000);
        // 内視鏡: リースより購入のほうが有利
        var cmp = Evaluation.CompareFinancing(plans[2]);
        Assert.True(cmp.First(x => x.Kind == FinancingKind.Cash).Metrics.Npv > cmp.First(x => x.Kind == FinancingKind.Lease).Metrics.Npv);
    }
}
