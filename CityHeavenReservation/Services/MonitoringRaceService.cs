namespace CityHeavenReservation.Services;

/// <summary>最初の検出結果を選択し、全監視の終了を待ってから結果を返します。</summary>
public static class MonitoringRaceService
{
    public static async Task<T?> FindFirstAsync<T>(
        IEnumerable<Func<CancellationToken, Task<T?>>> monitors,
        CancellationToken token) where T : class
    {
        using CancellationTokenSource round = CancellationTokenSource.CreateLinkedTokenSource(token);
        // 同期例外もTaskへ取り込み、開始済み監視を必ず後始末します。
        var tasks = monitors.Select(async monitor => await monitor(round.Token)).ToList();
        var pending = tasks.ToList();
        try
        {
            while (pending.Count > 0)
            {
                var completed = await Task.WhenAny(pending);
                pending.Remove(completed);
                T? result = await completed;
                if (result is not null) return result;
            }
            token.ThrowIfCancellationRequested();
            return null;
        }
        finally
        {
            round.Cancel();
            try { await Task.WhenAll(tasks); }
            catch (OperationCanceledException) when (round.IsCancellationRequested) { }
        }
    }
}
