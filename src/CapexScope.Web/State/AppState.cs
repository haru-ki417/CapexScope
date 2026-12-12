using CapexScope.Core.Model;

namespace CapexScope.Web.State;

public enum Page
{
    Inputs,
    Results,
    Table,
    Financing,
    Risk,
    Depreciation,
    Compare,
    Export,
}

/// <summary>投資計画の一覧と、選んでいる計画。変えるたびにブラウザーへ保存する。</summary>
public sealed class AppState(BrowserIo io)
{
    private const string StorageKey = "capexscope-plans-v1";

    private List<Plan> _plans = [.. SamplePlans.Create()];

    public IReadOnlyList<Plan> Plans => _plans;
    public int Index { get; private set; }
    public Plan Plan => _plans[Index];
    public Page Page { get; private set; } = Page.Results;
    public Uncertainty Uncertainty { get; set; } = new();

    public string? Toast { get; private set; }
    public bool ToastIsError { get; private set; }

    public event Action? Changed;

    public void Notify() => Changed?.Invoke();

    public void Go(Page p)
    {
        Page = p;
        Notify();
    }

    public void Select(int i)
    {
        Index = Math.Clamp(i, 0, _plans.Count - 1);
        Notify();
    }

    /// <summary>今の計画を変える（入力のたびに呼ぶ）</summary>
    public async Task UpdateAsync(Func<Plan, Plan> change)
    {
        _plans[Index] = change(Plan);
        Notify();
        await PersistAsync();
    }

    public async Task AddAsync(Plan p)
    {
        _plans.Add(p);
        Index = _plans.Count - 1;
        Page = Page.Inputs;
        Notify();
        await PersistAsync();
    }

    public async Task DuplicateAsync() => await AddAsync(Plan with { Name = Plan.Name + "（コピー）" });

    public async Task RemoveAsync()
    {
        if (_plans.Count <= 1) return;
        _plans.RemoveAt(Index);
        Index = Math.Min(Index, _plans.Count - 1);
        Notify();
        await PersistAsync();
    }

    public async Task ReplaceAllAsync(IReadOnlyList<Plan> plans)
    {
        if (plans.Count == 0) return;
        _plans = [.. plans];
        Index = 0;
        Notify();
        await PersistAsync();
    }

    public async Task ResetAsync()
    {
        _plans = [.. SamplePlans.Create()];
        Index = 0;
        await io.RemoveAsync(StorageKey);
        Notify();
    }

    public void ShowToast(string message, bool error = false)
    {
        Toast = message;
        ToastIsError = error;
        Notify();
        var mine = message;
        _ = Task.Delay(error ? 7000 : 4500).ContinueWith(_ => { if (Toast == mine) { Toast = null; Notify(); } }, TaskScheduler.Default);
    }

    public void CloseToast()
    {
        Toast = null;
        Notify();
    }

    public async Task RestoreAsync()
    {
        try
        {
            var json = await io.LoadAsync(StorageKey);
            if (json is not null) _plans = [.. PlanFile.Load(json)];
        }
        catch (Exception ex) when (ex is InvalidDataException or Microsoft.JSInterop.JSException)
        {
            ShowToast("ブラウザーに保存していた計画を読めなかったので、見本を開きました。", true);
        }
        if (_plans.Count == 0) _plans = [.. SamplePlans.Create()];
        Notify();
    }

    private async Task PersistAsync()
    {
        try { await io.SaveAsync(StorageKey, PlanFile.Save(_plans)); }
        catch (Microsoft.JSInterop.JSException) { /* 保存できなくても計算は続ける */ }
    }
}
