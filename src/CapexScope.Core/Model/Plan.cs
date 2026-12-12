namespace CapexScope.Core.Model;

/// <summary>資産の種類と法定耐用年数（減価償却資産の耐用年数等に関する省令 別表第一「器具及び備品」8 医療機器 など）</summary>
/// <param name="Id">識別子</param>
/// <param name="Name">種類の名前</param>
/// <param name="UsefulLife">法定耐用年数</param>
/// <param name="Examples">当てはまる機器の例</param>
/// <param name="Intangible">無形固定資産（ソフトウェア。定額法だけ）</param>
public sealed record AssetClass(string Id, string Name, int UsefulLife, string Examples, bool Intangible = false);

public static class AssetClasses
{
    public static readonly IReadOnlyList<AssetClass> All =
    [
        new("xray", "レントゲンその他の電子装置を使用する機器（その他）", 6, "CT・MRI・超音波診断装置・血管撮影装置"),
        new("xray-mobile", "レントゲンその他の電子装置を使用する機器（移動式・救急医療用・自動血液分析器）", 4, "移動式 X 線撮影装置・自動血液分析装置"),
        new("scope", "光学検査機器（ファイバースコープ）", 6, "内視鏡（ファイバースコープ）"),
        new("optical", "光学検査機器（その他）", 8, "内視鏡のビデオシステム・手術用顕微鏡"),
        new("surgery", "手術機器", 5, "電気メス・手術台・手術用ロボット"),
        new("dialysis", "血液透析又は血しょう交換用機器", 7, "透析装置"),
        new("sterilize", "消毒殺菌用機器", 4, "滅菌器"),
        new("dental", "歯科診療用ユニット", 7, "歯科ユニット"),
        new("other-metal", "その他の医療機器（主として金属製）", 10, "ベッド・器械台"),
        new("other", "その他の医療機器（その他）", 5, "モニター・ポンプなど"),
        new("software", "ソフトウェア（無形固定資産）", 5, "電子カルテ・医事会計システム", Intangible: true),
    ];

    public static AssetClass Get(string id) => All.FirstOrDefault(a => a.Id == id) ?? All[0];
}

/// <summary>お金の出し方</summary>
public enum FinancingKind
{
    /// <summary>手元の資金で買う</summary>
    Cash,
    /// <summary>借り入れて買う</summary>
    Loan,
    /// <summary>リースで借りる（買わない）</summary>
    Lease,
}

/// <summary>借入金の返し方</summary>
public enum RepaymentKind
{
    /// <summary>元利均等（毎年の返済額が同じ）</summary>
    EqualPayment,
    /// <summary>元金均等（毎年の元金が同じ。利息は減っていく）</summary>
    EqualPrincipal,
}

/// <summary>
/// 医療機器の投資計画。金額は円（税抜き）、年は導入してからの 1 年ごと。
/// </summary>
public sealed record Plan
{
    public string Name { get; init; } = "新しい投資計画";
    public string Facility { get; init; } = "";
    public string Note { get; init; } = "";

    // ---- 機器
    public string EquipmentName { get; init; } = "CT";
    public string AssetClassId { get; init; } = "xray";
    /// <summary>機器の価格（本体）</summary>
    public long Price { get; init; } = 100_000_000;
    /// <summary>据付・付帯工事（取得価額に含める）</summary>
    public long Installation { get; init; } = 10_000_000;
    public int UsefulLife { get; init; } = 6;
    public DepreciationMethod Method { get; init; } = DepreciationMethod.DecliningBalance200;
    /// <summary>何年使う計画か（評価の期間。耐用年数と同じでなくてよい）</summary>
    public int Years { get; init; } = 7;
    /// <summary>使い終わったときの売却額</summary>
    public long SalvageValue { get; init; }
    /// <summary>撤去の費用</summary>
    public long RemovalCost { get; init; } = 2_000_000;

    // ---- 収益
    /// <summary>1 日の件数（検査・治療の数）</summary>
    public double CasesPerDay { get; init; } = 20;
    /// <summary>1 年の稼働日数</summary>
    public int OperatingDays { get; init; } = 245;
    /// <summary>1 件あたりの診療報酬（点）</summary>
    public double PointsPerCase { get; init; } = 1_500;
    /// <summary>1 点の円（保険診療は 10 円）</summary>
    public double YenPerPoint { get; init; } = 10;
    /// <summary>1 年目の立ち上がり（件数の何 % か）</summary>
    public double FirstYearRampPercent { get; init; } = 75;
    /// <summary>2 年目からの件数の伸び（年 %）</summary>
    public double CaseGrowthPercent { get; init; } = 2;
    /// <summary>実際に入金される割合（審査の減額・未収を除く）</summary>
    public double CollectionPercent { get; init; } = 99;
    /// <summary>この機器でなくなる費用（外の病院への紹介・外部委託の検査費など。年額）</summary>
    public long AvoidedCostPerYear { get; init; }

    // ---- 費用
    /// <summary>保守料（年額。保証期間のあと）</summary>
    public long MaintenancePerYear { get; init; } = 8_000_000;
    /// <summary>保証期間（保守料がかからない年数）</summary>
    public int WarrantyYears { get; init; } = 1;
    /// <summary>1 件あたりの材料費（造影剤・消耗品など）</summary>
    public long MaterialPerCase { get; init; } = 1_500;
    /// <summary>増やす人の人件費（年額）</summary>
    public long StaffCostPerYear { get; init; } = 6_000_000;
    /// <summary>電気代など（年額）</summary>
    public long UtilityPerYear { get; init; } = 1_200_000;
    /// <summary>そのほかの固定費（年額）</summary>
    public long OtherFixedPerYear { get; init; }
    /// <summary>費用の値上がり（年 %）</summary>
    public double CostInflationPercent { get; init; } = 2;

    // ---- 資金と税
    public FinancingKind Financing { get; init; } = FinancingKind.Cash;
    /// <summary>借入の割合（%）。残りは手元の資金</summary>
    public double LoanPercent { get; init; } = 80;
    public double LoanRatePercent { get; init; } = 1.5;
    public int LoanYears { get; init; } = 6;
    public RepaymentKind Repayment { get; init; } = RepaymentKind.EqualPayment;
    /// <summary>リース料率（月額 ÷ 物件の価格、%）</summary>
    public double LeaseMonthlyRatePercent { get; init; } = 1.75;
    public int LeaseYears { get; init; } = 6;
    /// <summary>法人税等の税率（%）。自治体の病院など税がかからないなら 0</summary>
    public double TaxRatePercent { get; init; } = 30;

    // ---- 評価
    /// <summary>割引率（%）。お金を別の使い道に使ったら得られたはずの利回り</summary>
    public double DiscountRatePercent { get; init; } = 4;

    /// <summary>取得価額（本体 + 据付）</summary>
    public long AcquisitionCost => Price + Installation;

    /// <summary>今の値に、おかしなところがあれば理由を返す</summary>
    public IReadOnlyList<string> Problems()
    {
        var p = new List<string>();
        if (Price <= 0) p.Add("機器の価格を入れてください。");
        if (Price > 10_000_000_000) p.Add("機器の価格が大きすぎます（100 億円まで）。");
        if (Installation < 0 || SalvageValue < 0 || RemovalCost < 0 || MaintenancePerYear < 0 || MaterialPerCase < 0 || StaffCostPerYear < 0 || UtilityPerYear < 0 || OtherFixedPerYear < 0 || AvoidedCostPerYear < 0)
            p.Add("金額にマイナスがあります。");
        if (UsefulLife is < 2 or > 50) p.Add("耐用年数は 2〜50 年にしてください。");
        if (Method == DepreciationMethod.DecliningBalance200 && !Depreciation.SupportsDeclining(UsefulLife)) p.Add("定率法は耐用年数 2〜10 年に対応しています。");
        if (Years is < 1 or > 20) p.Add("使う年数は 1〜20 年にしてください。");
        if (CasesPerDay < 0 || CasesPerDay > 1000) p.Add("1 日の件数は 0〜1000 にしてください。");
        if (OperatingDays is < 1 or > 366) p.Add("稼働日数は 1〜366 日にしてください。");
        if (PointsPerCase < 0) p.Add("点数がマイナスです。");
        if (FirstYearRampPercent is < 0 or > 100) p.Add("1 年目の立ち上がりは 0〜100% にしてください。");
        if (CollectionPercent is < 0 or > 100) p.Add("入金される割合は 0〜100% にしてください。");
        if (LoanPercent is < 0 or > 100) p.Add("借入の割合は 0〜100% にしてください。");
        if (LoanRatePercent is < 0 or > 20 || LoanYears is < 1 or > 30) p.Add("借入の金利（0〜20%）と年数（1〜30 年）を確かめてください。");
        if (LeaseMonthlyRatePercent is < 0 or > 10 || LeaseYears is < 1 or > 15) p.Add("リース料率（月 0〜10%）と期間（1〜15 年）を確かめてください。");
        if (TaxRatePercent is < 0 or > 60) p.Add("税率は 0〜60% にしてください。");
        if (DiscountRatePercent is < 0 or > 30) p.Add("割引率は 0〜30% にしてください。");
        return p;
    }
}
