using AIResetRadar.Core;
namespace AIResetRadar.App.Presentation;

public sealed record QuotaRow(ProviderAccount Account, QuotaSnapshot Snapshot, QuotaWindow Window, decimal Low = 30, decimal Critical = 10, decimal Info = 50)
{
    public string AccountLabel => $"{Account.Nickname} · {PlanLabels.Display(Account.Provider, Snapshot.PlanType)}";
    public string WindowTitle => UiTitle.CapitalizeWords(Window.Name);
    public bool IsWarning => Window.Capacity(Low, Critical) is CapacityState.Low or CapacityState.Critical or CapacityState.Exhausted;
    bool DisplayPercent => Window.Unit == UsageUnit.Percent || Account.Provider is "GitHub Copilot" or "Devin";
    bool GitHubWithoutPercentage => Account.Provider == "GitHub Copilot" && Window.UsedPercent is null;
    public string UsedText => Window.Unit == UsageUnit.Usd ? Window.Used is { } dollars ? $"${dollars:N2} Used" : "Usage Unavailable" : GitHubWithoutPercentage ? GitHubUsedText : DisplayPercent ? Window.UsedPercent is { } percent ? $"{percent:0}% used" : "Usage unavailable" :
        Window.Used is { } used ? $"{used:N0} used" : "Usage unavailable";
    string GitHubUsedText => Window.Used is { } count
        ? $"{count:N0} {(Window.Unit == UsageUnit.Requests ? "Requests" : "Credits")} Used" : "Usage Unavailable";
    public string LeftText => Window.Unit == UsageUnit.Usd ? Window.Remaining is { } dollars ? dollars < 0 ? $"${-dollars:N2} Over" : $"${dollars:N2} Left" : "Balance Unavailable" : GitHubWithoutPercentage ? GitHubLimitText : DisplayPercent ? Window.RemainingPercent is { } percent ? $"{percent:0}% left" : "Left unavailable" :
        Window.Remaining is { } left ? left < 0 ? $"{-left:N0} over" : $"{left:N0} left" : "Limit unavailable";
    string GitHubLimitText => Window.Limit is { } limit ? $"{limit:N0} Limit" : "Limit Unavailable";
    public string CardNote => Snapshot.Health == SourceHealth.Healthy && Snapshot.UsageAllowed != false ? "" : SourceNote;
    public string SourceNote => Snapshot.Health == SourceHealth.Demo ? "Demo data" : Snapshot.Health != SourceHealth.Healthy ? $"{Snapshot.Health}: {Snapshot.Message}" : Snapshot.UsageAllowed == false ? "Provider reports usage is paused" :
        Snapshot.Message ?? (Window.AllowanceSource == AllowanceProvenance.Manual ? "User-entered allowance · Billing data may lag" : "");
}

public sealed record HorizonEvent(string AccountId, string Title, string Detail, DateTimeOffset At, bool IsExpiry, string? WindowId = null, string? Provider = null, string? PlanBadge = null)
{
    public bool IsEarnedResetExpiry => IsExpiry && WindowId != "openai-api/credits";
    public string DisplayTitle => UiTitle.CapitalizeWords(Title);
}

static class UiTitle
{
    public static string CapitalizeWords(string value) =>
        System.Text.RegularExpressions.Regex.Replace(value, @"\b[a-z]", match => match.Value.ToUpperInvariant());
}

public sealed class DashboardState
{
    public List<ProviderAccount> Accounts { get; } = [];
    public Dictionary<string, QuotaSnapshot> Snapshots { get; } = [];
    public bool IsDemo { get; private set; }
    public RadarSettings Settings { get; set; } = new();
    public string RenderSignature(DateTimeOffset now) => System.Text.Json.JsonSerializer.Serialize(new
    {
        Accounts,
        // Fetch timestamps update the header/details, not the dashboard visual tree.
        Snapshots = Snapshots.ToDictionary(p => p.Key, p => p.Value with { ObservedAt = default, ProviderDataAt = null }),
        Settings, IsDemo,
        LocalDate = TimeZoneInfo.ConvertTime(now, TimeZones.Resolve(Settings.TimeZoneId)).Date,
        LocalOffset = TimeZoneInfo.ConvertTime(now, TimeZones.Resolve(Settings.TimeZoneId)).Offset,
        Summary = ResetSummary.Evaluate(Accounts, Snapshots, now),
        Events = Events(now).ToArray()
    });
    public IEnumerable<ProviderAccount> OrderedAccounts
    {
        get
        {
            var order = AccountOrdering.Normalize(Settings.AccountOrder, Accounts.Select(a => a.Id));
            var ranks = order.Select((id, rank) => (id, rank)).ToDictionary(x => x.id, x => x.rank);
            decimal? Remaining(ProviderAccount a) => a.Enabled && Snapshots.TryGetValue(a.Id, out var snapshot)
                ? snapshot.Windows.Select(w => w.RemainingPercent).Min() : null;
            DateTimeOffset Next(ProviderAccount a) => a.Enabled && Snapshots.TryGetValue(a.Id, out var snapshot)
                ? snapshot.Windows.Select(w => w.ResetsAt).Min() ?? DateTimeOffset.MaxValue : DateTimeOffset.MaxValue;
            return Settings.AccountSort switch {
                AccountSortMode.CustomOrder => Accounts.OrderBy(a => ranks[a.Id]),
                AccountSortMode.MostRemaining => Accounts.OrderBy(a => Remaining(a) is null).ThenByDescending(Remaining),
                AccountSortMode.LeastRemaining => Accounts.OrderBy(a => Remaining(a) is null).ThenBy(Remaining),
                _ => Accounts.OrderBy(Next)
            };
        }
    }
    public IEnumerable<QuotaRow> Rows => OrderedAccounts.Where(a => a.Enabled && Snapshots.ContainsKey(a.Id))
        .SelectMany(a => Snapshots[a.Id].Windows.Select(w => {
            var rule = Settings.RuleFor(a.Id, w.Id);
            return new QuotaRow(a, Snapshots[a.Id], w, rule.LowThreshold!.Value, rule.CriticalThreshold!.Value, rule.InfoThreshold!.Value);
        }));

    public IEnumerable<HorizonEvent> Events(DateTimeOffset now) => Rows
        .Where(r => r.Window.ResetsAt > now).Select(r => new HorizonEvent(r.Account.Id,
            $"{r.Account.Provider} / {r.AccountLabel}", r.WindowTitle, r.Window.ResetsAt!.Value, false, r.Window.Id, r.Account.Provider, TimelineBadge(r.Account)))
        .Concat(Accounts.Where(a => a.Enabled && Snapshots.ContainsKey(a.Id)).SelectMany(a =>
            Snapshots[a.Id].Reserve?.AvailableCount == 0 ? [] : Snapshots[a.Id].Reserve?.Credits?.Where(c => c.Status == "available" && c.ExpiresAt > now)
                .Select(c => new HorizonEvent(a.Id, "Earned Reset Expires", $"{a.Provider} / {a.Nickname} · {PlanLabels.Display(a.Provider, Snapshots[a.Id].PlanType)}", c.ExpiresAt!.Value, true, Provider: a.Provider, PlanBadge: TimelineBadge(a))) ?? []))
        .Concat(Accounts.Where(a => a.Enabled && Snapshots.ContainsKey(a.Id)).SelectMany(a =>
            (Snapshots[a.Id].ApiCreditGrants ?? []).Where(g => g.Remaining > 0 && g.ExpiresAt > now)
                .Select(g => new HorizonEvent(a.Id, "API Credits Expire", $"{a.Nickname} · ${g.Remaining:N2} USD", g.ExpiresAt!.Value, true, "openai-api/credits", a.Provider, TimelineBadge(a)))))
        .OrderBy(e => e.At);

    string? TimelineBadge(ProviderAccount account) => Accounts.Count(a => a.Enabled && a.Provider == account.Provider) > 1
        ? PlanLabels.Display(account.Provider, Snapshots.GetValueOrDefault(account.Id)?.PlanType) : null;

    public void LoadDemo(DateTimeOffset now, bool historyDemo = false)
    {
        IsDemo = true; Accounts.Clear(); Snapshots.Clear();
        var personal = new ProviderAccount("demo-personal", "OpenAI", "Personal", "demo@example.invalid", "demo");
        var work = new ProviderAccount("demo-work", "OpenAI", "Work", "work@example.invalid", "demo-work");
        var github = new ProviderAccount("demo-github", "GitHub Copilot", "Work", "demo-github", "personal", Allowance: 10000);
        var claude = new ProviderAccount("demo-claude", "Claude", "Personal", "claude@example.invalid", "demo-claude");
        Accounts.AddRange([personal, github, work]);
        if (historyDemo) Accounts.Add(claude);
        Snapshots[personal.Id] = new(personal.Id, personal.Subject, personal.Scope, now,
            [new("codex/primary", "Codex · 5-hour", UsageUnit.Percent, 38, 100, now.AddHours(2).AddMinutes(14), 300),
             new("codex/secondary", "Codex · Weekly", UsageUnit.Percent, 74, 100, now.AddDays(2), 10080)],
            new(2, [new("demo-r1", "available", now.AddDays(4)), new("demo-r2", "available", now.AddDays(9))]), SourceHealth.Demo, PlanType: historyDemo ? "plus" : null);
        Snapshots[work.Id] = new(work.Id, work.Subject, work.Scope, now,
            [new("codex/primary", "Codex · 5-hour", UsageUnit.Percent, 19, 100, now.AddHours(3).AddMinutes(44), 300),
             new("codex/secondary", "Codex · Weekly", UsageUnit.Percent, 58, 100, now.AddDays(5), 10080)], null, SourceHealth.Demo, PlanType: "pro");
        Snapshots[claude.Id] = new(claude.Id, claude.Subject, claude.Scope, now,
            [new("session", "Current Session", UsageUnit.Percent, 12, 100, now.AddHours(3), 300),
             new("weekly", "Weekly Limit", UsageUnit.Percent, 94, 100, now.AddDays(4), 10080)], null, SourceHealth.Demo, PlanType: "pro");
        Snapshots[github.Id] = new(github.Id, github.Subject, github.Scope, now,
            [new("copilot/monthly", "AI credits · Monthly (10,000)", UsageUnit.Credits, 8200, 10000,
                new DateTimeOffset(now.UtcDateTime.Year, now.UtcDateTime.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1))], null, SourceHealth.Demo, PlanType: "individual_max");
        if (!historyDemo) { Snapshots.Remove(claude.Id); Snapshots[work.Id] = Snapshots[work.Id] with { Windows = Snapshots[work.Id].Windows.Take(1).ToArray() }; }
    }

    public void ClearDemo() { IsDemo = false; Accounts.Clear(); Snapshots.Clear(); }
    public bool TryEditDemoAccount(ProviderAccount edit)
    {
        if (!IsDemo) return false;
        var index = Accounts.FindIndex(a => a.Id == edit.Id); if (index >= 0) Accounts[index] = Accounts[index] with { Nickname = edit.Nickname, Enabled = edit.Enabled, PollingMinutes = edit.EffectivePollingMinutes };
        return true;
    }
    public void ApplyDemoScenario(string scenario)
    {
        if (!IsDemo) return;
        if (scenario == "api-credits")
        {
            var account = new ProviderAccount("demo-api", "OpenAI API", "Personal", "demo-user", "demo-org", Unit: UsageUnit.Usd);
            Accounts.Insert(0, account);
            Snapshots[account.Id] = new(account.Id, account.Subject, account.Scope, DateTimeOffset.UtcNow,
                [new("openai-api/credits", "API Credits · USD", UsageUnit.Usd, 12.35m, 75m, null, AllowanceSource: AllowanceProvenance.Provider)],
                null, SourceHealth.Demo, PlanType: "api", ApiCreditGrants: [new("demo-api-grant", 62.65m, DateTimeOffset.UtcNow.AddDays(8))]);
            return;
        }
        foreach (var id in Snapshots.Keys.ToArray())
        {
            var snapshot = Snapshots[id];
            Snapshots[id] = scenario switch
            {
                "github-pooled" when Accounts.Any(a => a.Id == id && a.Provider == "GitHub Copilot") => snapshot with
                {
                    PlanType = "business", Windows = snapshot.Windows.Select(w => w with { Name = "AI credits · Monthly", Used = 1250, Limit = null, AllowanceSource = AllowanceProvenance.Unknown }).ToArray(),
                    Message = "No personal limit is set. Usage draws from your organization's shared budget."
                },
                "history-long" when snapshot.Reserve is not null => snapshot with { Reserve = new(3,
                    [.. snapshot.Reserve.Credits ?? [], new("demo-long-horizon", "available", DateTimeOffset.Now.AddDays(35))]) },
                "reserve-only" => snapshot with { Windows = [], Message = "Demo: source reported reset credits without quota windows." },
                "offline" => snapshot with { Health = SourceHealth.Offline, Message = "Demo: network unavailable; last successful values retained." },
                "auth" => snapshot with { Health = SourceHealth.AuthenticationRequired, Message = "Demo: reconnect this account to resume monitoring." },
                "permission" => snapshot with { Health = SourceHealth.PermissionRequired, Message = "Demo: billing read access is unavailable." },
                "unknown" => snapshot with { Windows = snapshot.Windows.Select(w => w with { Used = null, Limit = null }).ToArray() },
                "exhausted" => snapshot with { Windows = snapshot.Windows.Select(w => w with { Used = w.Unit == UsageUnit.Percent ? 100 : w.Limit }).ToArray() },
                "due" => snapshot with { Windows = snapshot.Windows.Select(w => w with { ResetsAt = DateTimeOffset.UtcNow.AddMinutes(-1) }).ToArray() },
                "partial" when snapshot.Reserve is not null => snapshot with { Reserve = new(3, [new("sample-credit", "available", DateTimeOffset.UtcNow.AddMinutes(45))]) },
                _ => snapshot
            };
        }
    }
}

public sealed record HorizonDay(DateOnly Date, bool IsToday, HorizonEvent[] Events);

public static class HorizonTimeline
{
    public static HorizonEvent[] VisibleEvents(IEnumerable<HorizonEvent> source, HistoryPreferences choices) =>
        source.Where(e => choices.Includes(e.AccountId)).OrderBy(e => e.At).ToArray();

    public static HorizonDay[] Build(IEnumerable<HorizonEvent> source, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var events = source.Where(e => e.At >= now).OrderBy(e => e.At)
            .GroupBy(e => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(e.At, zone).DateTime))
            .ToDictionary(g => g.Key, g => g.ToArray());
        var last = events.Count == 0 ? today : events.Keys.Max();
        return Enumerable.Range(0, last.DayNumber - today.DayNumber + 1)
            .Select(i => new HorizonDay(today.AddDays(i), i == 0, events.GetValueOrDefault(today.AddDays(i)) ?? []))
            .ToArray();
    }
}
