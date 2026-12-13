namespace AIResetRadar.Core;

public static class RefreshSchedule
{
    public static DateTimeOffset AfterSaveFailure(DateTimeOffset scheduled, DateTimeOffset now)
    {
        var retry = now.AddMinutes(1);
        return scheduled < retry ? scheduled : retry;
    }

    public static DateTimeOffset AfterSuccess(QuotaSnapshot snapshot, ProviderAccount account, DateTimeOffset now)
    {
        var next = now.AddMinutes(account.EffectivePollingMinutes);
        var boundaries = snapshot.Windows.Select(w => w.ResetsAt)
            .Concat(snapshot.ApiCreditGrants?.Where(g => g.Remaining > 0).Select(g => g.ExpiresAt) ?? [])
            .Concat(snapshot.Reserve?.Credits?.Where(c => c.Status == "available").Select(c => c.ExpiresAt) ?? []);
        foreach (var boundary in boundaries)
            if (boundary > now && boundary < next) next = boundary.Value;
        // A provider can keep returning an elapsed boundary; ordinary polling bounds those retries.
        return next;
    }
}
