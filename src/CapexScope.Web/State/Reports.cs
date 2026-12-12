using System.Globalization;
using System.Net;
using System.Text;
using CapexScope.Core.Model;
using CapexScope.Web.Components;

namespace CapexScope.Web.State;

/// <summary>投資判断のレポート（HTML 1 つ。印刷して PDF にできる）</summary>
public static class Reports
{
    private static string H(string s) => WebUtility.HtmlEncode(s);
    private static string N(long v) => (v < 0 ? "△" : "") + Math.Abs(v).ToString("#,0", CultureInfo.InvariantCulture);

    public static string Plan(Plan p, Uncertainty u)
    {
        var m = Evaluation.Evaluate(p);
        var rows = Projection.Build(p);
        double be = Evaluation.BreakEvenCases(p);
        var mc = MonteCarlo.Run(p, u);
        var (title, _) = Verdict.Headline(m);
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"ja\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append(CultureInfo.InvariantCulture, $"<title>{H(p.Name)} 投資判断</title>");
        sb.Append("""
<style>
@page { size: A4 landscape; margin: 13mm; }
body { font: 10pt/1.6 "BIZ UDPGothic","Hiragino Sans","Yu Gothic",sans-serif; color: #1d2126; margin: 0 auto; max-width: 1080px; padding: 22px; }
h1 { font-size: 16pt; margin: 0 0 2px; } h2 { font-size: 12pt; margin: 18px 0 6px; border-bottom: 2px solid #c4620e; padding-bottom: 3px; }
.meta { color: #646a72; font-size: 9pt; } table { width: 100%; border-collapse: collapse; } td, th { padding: 3px 6px; border-bottom: 1px solid #e3e0d7; text-align: left; }
th { font-size: 8.5pt; color: #646a72; } .num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; } .neg { color: #c2362f; } .pos { color: #18794e; }
.kpis { display: grid; grid-template-columns: repeat(5, 1fr); gap: 8px; } .kpi { border: 1px solid #e3e0d7; border-radius: 8px; padding: 6px 10px; } .kpi b { display: block; font-size: 14pt; }
.verdict { font-size: 13pt; font-weight: 700; margin: 10px 0 4px; } ul { margin: 4px 0; padding-left: 18px; }
.foot { margin-top: 20px; font-size: 8pt; color: #646a72; border-top: 1px solid #e3e0d7; padding-top: 6px; }
h2, table, .kpis { break-inside: avoid; }
</style></head><body>
""");
        sb.Append(CultureInfo.InvariantCulture, $"<h1>{H(p.Name)}</h1><div class=\"meta\">{H(p.Facility)}　／　{H(p.EquipmentName)}・取得価額 {N(p.AcquisitionCost)} 円・{H(p.Financing.Label())}・{p.Years} 年・割引率 {p.DiscountRatePercent:0.##}%・税率 {p.TaxRatePercent:0.#}%</div>");
        if (!string.IsNullOrWhiteSpace(p.Note)) sb.Append(CultureInfo.InvariantCulture, $"<p>{H(p.Note)}</p>");
        sb.Append(CultureInfo.InvariantCulture, $"<div class=\"verdict {(m.Npv >= 0 ? "pos" : "neg")}\">{H(title)}</div><ul>");
        foreach (var pt in Verdict.Points(p, m, be)) sb.Append(CultureInfo.InvariantCulture, $"<li>{H(pt.Text)}</li>");
        sb.Append("</ul><div class=\"kpis\">");
        sb.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\">NPV<b class=\"{(m.Npv >= 0 ? "pos" : "neg")}\">{H(StateComponent.SignedYen(m.Npv))}</b></div>");
        sb.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\">IRR<b>{H(StateComponent.Pct(m.Irr))}</b></div>");
        sb.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\">回収期間<b>{(double.IsNaN(m.Payback) ? "—" : m.Payback.ToString("0.0", CultureInfo.InvariantCulture) + " 年")}</b></div>");
        sb.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\">損益分岐の件数<b>{(double.IsNaN(be) ? "—" : be.ToString("0.0", CultureInfo.InvariantCulture) + " 件/日")}</b>予定 {p.CasesPerDay:0.#} 件/日</div>");
        sb.Append(CultureInfo.InvariantCulture, $"<div class=\"kpi\">元が取れる確率<b>{mc.ProbabilityPositive * 100:0}%</b>モンテカルロ {u.Trials} 回</div></div>");

        sb.Append("<h2>年ごとの見込み（円）</h2><table><tr><th></th>");
        foreach (var r in rows) sb.Append(CultureInfo.InvariantCulture, $"<th class=\"num\">{(r.Year == 0 ? "導入" : $"{r.Year}年目")}</th>");
        sb.Append("</tr>");
        void Row(string label, Func<YearRow, long> f)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<tr><td>{H(label)}</td>");
            foreach (var r in rows) { long v = f(r); sb.Append(CultureInfo.InvariantCulture, $"<td class=\"num{(v < 0 ? " neg" : "")}\">{(v == 0 ? "" : N(v))}</td>"); }
            sb.Append("</tr>");
        }
        Row("収益", r => r.Revenue + r.AvoidedCost);
        Row("現金で払う費用", r => -r.CashCosts);
        Row("償却前の利益", r => r.Ebitda);
        Row("減価償却費", r => -r.Depreciation);
        Row("リース料・利息", r => -(r.LeasePayment + r.Interest));
        Row("税", r => -r.Tax);
        Row("税引後の利益", r => r.NetIncome);
        Row("手元に残るお金", r => r.CashFlow);
        Row("累計", r => r.Cumulative);
        sb.Append("</table>");

        sb.Append("<h2>感度分析（NPV の変化）</h2><table><tr><th>前提</th><th class=\"num\">悪いほう</th><th class=\"num\">良いほう</th></tr>");
        foreach (var s in Sensitivity.Run(p)) sb.Append(CultureInfo.InvariantCulture, $"<tr><td>{H(s.Name)}</td><td class=\"num\">{H(StateComponent.SignedYen(s.Low))}</td><td class=\"num\">{H(StateComponent.SignedYen(s.High))}</td></tr>");
        sb.Append("</table>");
        sb.Append(CultureInfo.InvariantCulture, $"<div class=\"foot\">作成: CapexScope ／ {DateTime.Now:yyyy年M月d日 HH:mm} ／ 価格・点数・件数は入力した前提によるもので、実際の診療報酬・税額とは異なることがあります。</div></body></html>");
        return sb.ToString();
    }
}
