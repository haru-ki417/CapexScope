using System.Globalization;
using Microsoft.AspNetCore.Components;
using CapexScope.Core.Model;
using CapexScope.Web.State;

namespace CapexScope.Web.Components;

/// <summary>状態が変わったら描き直す部品の元</summary>
public abstract class StateComponent : ComponentBase, IDisposable
{
    [Inject] protected AppState S { get; set; } = default!;
    [Inject] protected BrowserIo Io { get; set; } = default!;

    protected Plan P => S.Plan;

    protected override void OnInitialized() => S.Changed += OnChanged;

    private void OnChanged() => InvokeAsync(StateHasChanged);

    /// <summary>金額を「1.2 億円」「3,456 万円」</summary>
    public static string Yen(double v)
    {
        if (double.IsNaN(v)) return "—";
        double a = Math.Abs(v);
        string s = a >= 1e8 ? (a / 1e8).ToString("0.00", CultureInfo.InvariantCulture) + " 億円"
            : a >= 1e4 ? (a / 1e4).ToString("#,0", CultureInfo.InvariantCulture) + " 万円"
            : a.ToString("#,0", CultureInfo.InvariantCulture) + " 円";
        return (v < 0 ? "△" : "") + s;
    }

    public static string SignedYen(double v) => double.IsNaN(v) ? "—" : (v >= 0 ? "+" : "") + Yen(v);

    public static string Pct(double v) => double.IsNaN(v) ? "—" : v.ToString("0.0", CultureInfo.InvariantCulture) + "%";

    public static string YearsText(double v) => double.IsNaN(v) ? "期間内に回収できない" : v.ToString("0.0", CultureInfo.InvariantCulture) + " 年";

    public void Dispose()
    {
        S.Changed -= OnChanged;
        GC.SuppressFinalize(this);
    }
}
