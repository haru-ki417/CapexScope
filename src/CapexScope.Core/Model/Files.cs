using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CapexScope.Core.Model;

/// <summary>
/// LedgerScope に渡す仕訳（scope.journal）を作る。科目は LedgerScope の科目の名前で書く。
/// ・取得（資産 / 未払金）・借入（普通預金 / 長期借入金）・最初の決算の減価償却（決算整理）
/// </summary>
public static class JournalExport
{
    public sealed record Options(DateOnly AcquisitionDate, DateOnly FiscalYearEnd, string AssetAccount = "医療用器械備品");

    public static string Create(Plan p, Options o)
    {
        if (p.Financing == FinancingKind.Lease) throw new InvalidOperationException("リースは資産を買わないので、取得の仕訳はありません（リース料は毎月の費用として記入します）。");
        if (o.FiscalYearEnd < o.AcquisitionDate) throw new InvalidOperationException("決算日が導入日より前です。");
        string accumulated = o.AssetAccount + "減価償却累計額";
        long acq = p.AcquisitionCost;
        var entries = new List<JournalEntryDto>
        {
            new()
            {
                Date = o.AcquisitionDate,
                Description = $"{p.EquipmentName}の取得（本体 {p.Price:#,0} 円・据付 {p.Installation:#,0} 円）",
                Lines = [new() { Account = o.AssetAccount, Side = "debit", Amount = acq }, new() { Account = "未払金", Side = "credit", Amount = acq }],
            },
        };
        if (p.Financing == FinancingKind.Loan)
        {
            long loan = (long)Math.Round(acq * p.LoanPercent / 100);
            if (loan > 0)
                entries.Add(new()
                {
                    Date = o.AcquisitionDate,
                    Description = $"{p.EquipmentName}の購入資金の借り入れ（{p.LoanYears} 年・年 {p.LoanRatePercent.ToString("0.##", CultureInfo.InvariantCulture)}%）",
                    Lines = [new() { Account = "普通預金", Side = "debit", Amount = loan }, new() { Account = "長期借入金", Side = "credit", Amount = loan }],
                });
        }
        // 最初の決算: 導入した月から決算日までの月数で月割（1 か月未満の端数は 1 か月）
        int months = (o.FiscalYearEnd.Year - o.AcquisitionDate.Year) * 12 + o.FiscalYearEnd.Month - o.AcquisitionDate.Month + 1;
        months = Math.Clamp(months, 1, 12);
        var cls = AssetClasses.Get(p.AssetClassId);
        long dep = cls.Intangible || p.Method == DepreciationMethod.StraightLine
            ? Depreciation.StraightLineTax(acq, 0, p.UsefulLife, months)
            : Depreciation.DecliningBalance(acq, 0, p.UsefulLife, months, months);
        if (dep > 0)
            entries.Add(new()
            {
                Date = o.FiscalYearEnd,
                Description = $"{p.EquipmentName}の減価償却（{p.Method.Label()} {p.UsefulLife} 年・{months} か月分）",
                Adjusting = true,
                Lines = [new() { Account = "減価償却費", Side = "debit", Amount = dep }, new() { Account = accumulated, Side = "credit", Amount = dep }],
            });
        return JsonSerializer.Serialize(new JournalDto { Format = "scope.journal", Version = 1, Source = "CapexScope", Entries = entries }, CapexJson.Default.JournalDto);
    }
}

/// <summary>投資計画のファイル（JSON）</summary>
public static class PlanFile
{
    public const string Format = "capexscope.plans";

    public static string Save(IEnumerable<Plan> plans) => JsonSerializer.Serialize(new PlansDto { Format = Format, Version = 1, Plans = [.. plans] }, CapexJson.Default.PlansDto);

    public static IReadOnlyList<Plan> Load(string json)
    {
        PlansDto? dto;
        try { dto = JsonSerializer.Deserialize(json, CapexJson.Default.PlansDto); }
        catch (JsonException ex) { throw new InvalidDataException("投資計画のファイルとして読めませんでした。", ex); }
        if (dto is null || dto.Format != Format || dto.Plans is null) throw new InvalidDataException("CapexScope の投資計画のファイルではありません。");
        if (dto.Plans.Count > 100) throw new InvalidDataException("計画が多すぎます（100 件まで）。");
        return dto.Plans;
    }
}

/// <summary>年ごとの見込みを CSV にする（Excel で開ける）</summary>
public static class ProjectionCsv
{
    public static byte[] Create(Plan p)
    {
        var rows = Projection.Build(p);
        var sb = new StringBuilder();
        sb.AppendLine("年,件数,収益,なくなる費用,材料費,保守料,人件費,電気代など,その他の固定費,償却前の利益,減価償却費,リース料,支払利息,売却・除却の損益,税引前の利益,税,税引後の利益,機器の出入り,借入の出入り,手元に残るお金,累計");
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", new object[] { r.Year, Math.Round(r.Cases), r.Revenue, r.AvoidedCost, r.Material, r.Maintenance, r.Staff, r.Utility, r.OtherFixed, r.Ebitda, r.Depreciation, r.LeasePayment, r.Interest, r.DisposalGainLoss, r.PretaxProfit, r.Tax, r.NetIncome, r.InvestmentFlow, r.LoanFlow, r.CashFlow, r.Cumulative }
                .Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))));
        return [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(sb.ToString())];
    }
}

public sealed class JournalDto
{
    public string? Format { get; set; }
    public int Version { get; set; }
    public string? Source { get; set; }
    public List<JournalEntryDto>? Entries { get; set; }
}

public sealed class JournalEntryDto
{
    public DateOnly Date { get; set; }
    public string? Description { get; set; }
    public bool Adjusting { get; set; }
    public List<JournalLineDto>? Lines { get; set; }
}

public sealed class JournalLineDto
{
    public string? Account { get; set; }
    public string? Side { get; set; }
    public long Amount { get; set; }
}

public sealed class PlansDto
{
    public string? Format { get; set; }
    public int Version { get; set; }
    public List<Plan>? Plans { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(JournalDto))]
[JsonSerializable(typeof(PlansDto))]
internal sealed partial class CapexJson : JsonSerializerContext;
