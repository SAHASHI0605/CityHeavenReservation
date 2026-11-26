using CityHeavenReservation.Models;
using CityHeavenReservation.Pages;
using CityHeavenReservation.Services;
using Microsoft.Extensions.Configuration;

int passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine($"PASS: {name}");
    passed++;
}

var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
async Task<string?> OtherMonitor(CancellationToken token)
{
    started.SetResult();
    try { await Task.Delay(Timeout.Infinite, token); }
    finally
    {
        stopped.SetResult();
        await release.Task;
    }
    return null;
}
Task<string?> race = MonitoringRaceService.FindFirstAsync<string>(
    [OtherMonitor, async _ => { await started.Task; return "avance-i"; }], default);
await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
Check(!race.IsCompleted, "別店舗の監視終了前に予約へ進まない");
release.SetResult();
Check(await race == "avance-i", "先に空きを検出した店舗を選ぶ");

Check(await MonitoringRaceService.FindFirstAsync<string>(
    [_ => Task.FromResult<string?>("first"), _ => Task.FromResult<string?>("second")], default)
    == "first", "同時検出でも返す予約対象は1店舗のみ");
Check(await MonitoringRaceService.FindFirstAsync<string>(
    [_ => Task.FromResult<string?>(null), _ => Task.FromResult<string?>(null)], default)
    is null, "全店舗空きなしで終了する");

using (CancellationTokenSource cancel = new())
{
    cancel.Cancel();
    try
    {
        await MonitoringRaceService.FindFirstAsync<string>(
            [async t => { await Task.Delay(Timeout.Infinite, t); return null; }], cancel.Token);
        throw new Exception("キャンセルされませんでした。");
    }
    catch (OperationCanceledException) { Check(true, "停止要求を伝播する"); }
}

bool drained = false;
try
{
    await MonitoringRaceService.FindFirstAsync<string>(
        [_ => throw new InvalidOperationException("test"), async t =>
        {
            try { await Task.Delay(Timeout.Infinite, t); }
            finally { drained = true; }
            return null;
        }], default);
    throw new Exception("異常を検出しませんでした。");
}
catch (InvalidOperationException) { Check(drained, "異常時も他監視の終了を待つ"); }

Check(ReservationSettings.NormalizeLabel("一宮ＩＣ付近 1,000円")
    == ReservationSettings.NormalizeLabel("一宮 IC付近　1,000円"), "派遣先の全半角・空白を正規化する");
Check(ConfirmPage.GetDispatchLocationName("一宮ＩＣ付近 1,000円") == "一宮ＩＣ付近",
    "確認画面との照合用に交通費を除く");

var config = new ConfigurationBuilder().AddJsonFile(
    Path.GetFullPath("CityHeavenReservation/appsettings.stores.json")).Build();
List<StoreSettings> stores = config.GetSection("Stores").Get<List<StoreSettings>>()!;
Check(stores.Count == 2 && stores[0].Reservation is null, "既存店舗は元の予約設定を継承する");
ReservationSettings addition = stores[1].Reservation!;
Check(addition.Targets[0].TargetDate == new DateOnly(2026, 12, 4)
    && addition.Targets[0].StartTime == new TimeOnly(12, 0)
    && addition.Targets[0].EndTime == new TimeOnly(13, 0)
    && addition.Targets[0].IncludeEndTime
    && addition.CourseMinutes == 130 && addition.ExpectedCoursePrice == 30000
    && addition.ExpectedTransportationFee == 1000, "追加店舗の指定条件を読み込む");
MonitoringService.ValidateSettings(addition, new MonitoringSettings { PollingIntervalSeconds = 30 });
try
{
    MonitoringService.ValidateSettings(addition, new MonitoringSettings { PollingIntervalSeconds = 0 });
    throw new Exception("不正な確認間隔を許可しました。");
}
catch (InvalidOperationException) { Check(true, "不正な確認間隔を拒否する"); }
Check(stores.All(s => s.CompletionText == string.Empty), "未確認の完了文言を推測で設定しない");
await CalendarPageChecks.RunAsync(Check);
await ContactPageChecks.RunAsync(Check);
Console.WriteLine($"{passed} checks passed. 外部通信・実際の予約送信なし。");
