using System.Globalization;
using CapexScope.Core.Model;

namespace CapexScope.Web.Components;

/// <summary>数字から言える判断（「入れるべき」とは言わず、根拠と注意を並べる）</summary>
public static class Verdict
{
    public sealed record Point(bool Good, string Text);

    public static (string Title, string Tone) Headline(Metrics m) => m.Npv switch
    {
        >= 0 when m.Npv > 0 => ("お金の面では、投資する価値がある見込み", "pos"),
        _ => ("お金の面だけでは、元が取れない見込み", "neg"),
    };

    public static IReadOnlyList<Point> Points(Plan p, Metrics m, double breakEvenCases)
    {
        var list = new List<Point>();
        string F(double v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture);
        list.Add(new(m.Npv >= 0, $"NPV（今の価値に直した、もうけの合計）は {StateComponent.SignedYen(m.Npv)}。割引率 {F(p.DiscountRatePercent, "0.##")}% で割り引いても、{(m.Npv >= 0 ? "投資した額を上回るお金が戻る" : "投資した額に届かない")}。"));
        if (!double.IsNaN(m.Irr))
            list.Add(new(m.Irr >= p.DiscountRatePercent, $"IRR（この投資の利回り）は {F(m.Irr)}%。割引率 {F(p.DiscountRatePercent, "0.##")}% を{(m.Irr >= p.DiscountRatePercent ? "上回っている" : "下回っている")}。"));
        if (!double.IsNaN(m.Payback))
            list.Add(new(m.Payback <= p.UsefulLife, $"回収期間は {F(m.Payback)} 年。耐用年数 {p.UsefulLife} 年{(m.Payback <= p.UsefulLife ? "のうちに回収できる" : "を超える（機器が古くなるまでに回収できない）")}。"));
        else if (p.Financing == FinancingKind.Cash)
            list.Add(new(false, $"使う {p.Years} 年のうちに、投資した額を回収できない。"));
        if (!double.IsNaN(breakEvenCases) && p.CasesPerDay > 0)
        {
            double margin = (p.CasesPerDay - breakEvenCases) / p.CasesPerDay * 100;
            list.Add(new(margin >= 15, $"NPV が 0 になる件数は 1 日 {F(breakEvenCases)} 件（予定は {F(p.CasesPerDay, "0.#")} 件）。件数が {F(Math.Abs(margin), "0")}% {(margin >= 0 ? "減っても元は取れる" : "増えないと元が取れない")}{(margin is >= 0 and < 15 ? "が、余裕は小さい" : "")}。"));
        }
        if (p.FirstYearRampPercent < 80)
            list.Add(new(true, $"1 年目は件数を予定の {F(p.FirstYearRampPercent, "0")}% と、立ち上がりの遅れを見込んでいる。"));
        if (p.Years > p.UsefulLife + 2)
            list.Add(new(false, $"耐用年数（{p.UsefulLife} 年）より長く使う計画。後半は修理や保守の費用が増えやすいことに注意。"));
        return list;
    }
}
