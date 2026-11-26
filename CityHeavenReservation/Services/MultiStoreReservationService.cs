using CityHeavenReservation.Exceptions;
using CityHeavenReservation.Models;
using CityHeavenReservation.Pages;
using Microsoft.Playwright;

namespace CityHeavenReservation.Services;

/// <summary>監視を並行実行し、監視をすべて止めてから1店舗だけ予約します。</summary>
public sealed class MultiStoreReservationService
{
    public async Task RunAsync(
        IPage firstPage,
        IReadOnlyList<StoreSettings> stores,
        ReservationSettings fallbackReservation,
        MonitoringSettings fallbackMonitoring,
        CaptureSettings captureSettings,
        LineNotificationService? notification,
        CancellationToken cancellationToken)
    {
        // タブ初期化前に全店舗の設定を検証します。
        foreach (StoreSettings store in stores)
        {
            ReservationSettings settings = store.Reservation ?? fallbackReservation;
            ValidateStore(store, settings, store.Monitoring ?? fallbackMonitoring);
            Console.WriteLine($"[{store.Name}] 最終送信: {settings.SubmitReservation}");
            if (settings.SubmitReservation && string.IsNullOrWhiteSpace(store.CompletionText))
            {
                Console.WriteLine($"[{store.Name}] 完了文言未設定。送信後は成立不明として全処理を停止します。");
            }
        }

        List<StoreSession> sessions = [];
        try
        {
            for (int index = 0; index < stores.Count; index++)
            {
                StoreSettings store = stores[index];
                IPage page = index == 0 ? firstPage : await firstPage.Context.NewPageAsync();
                CaptureService capture = new(new CaptureSettings
                {
                    SaveScreenshot = captureSettings.SaveScreenshot,
                    SaveHtml = captureSettings.SaveHtml,
                    FullPageScreenshot = captureSettings.FullPageScreenshot,
                    OutputDirectory = Path.Combine(captureSettings.OutputDirectory, $"store_{index + 1}")
                });
                sessions.Add(new StoreSession(store, page, capture,
                    store.Reservation ?? fallbackReservation,
                    store.Monitoring ?? fallbackMonitoring));
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // 予約失敗からの再開時も、共有セッションの状態を入口から作り直します。
                foreach (StoreSession session in sessions)
                {
                    await OpenCalendarAsync(session, cancellationToken);
                }

                (StoreSession Session, ReservationSlot Slot)? winner =
                    await FindFirstAsync(sessions, cancellationToken);
                if (winner is null)
                {
                    Console.WriteLine("全店舗の監視が終了しました。予約可能枠はありません。");
                    return;
                }

                // FindFirstAsyncが全監視タスクを終了させてから予約へ進みます。
                if (await ReserveAsync(winner.Value.Session, winner.Value.Slot,
                        notification, cancellationToken))
                {
                    return;
                }
                await Task.Delay(TimeSpan.FromSeconds(winner.Value.Session.Monitoring.PollingIntervalSeconds),
                    cancellationToken);
            }
        }
        finally
        {
            // ブラウザの破棄は呼出元が担当します。結果確認のためタブを残します。
            Console.WriteLine("全店舗の自動処理を終了しました。");
        }
    }

    private static void ValidateStore(StoreSettings store, ReservationSettings settings, MonitoringSettings monitoring)
    {
        string url = store.EntryUrl.Replace("{GirlId}", Uri.EscapeDataString(settings.GirlId));
        if (string.IsNullOrWhiteSpace(store.Name)
            || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "www.cityheaven.net", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("店舗名とCityHeavenのHTTPS予約入口URLを設定してください。");
        }
        if (string.IsNullOrWhiteSpace(settings.GirlId) || settings.CourseMinutes <= 0
            || string.IsNullOrWhiteSpace(settings.PriceListName)
            || (string.IsNullOrWhiteSpace(settings.DispatchLocationValue)
                && string.IsNullOrWhiteSpace(settings.DispatchLocationLabel)))
        {
            throw new InvalidOperationException($"[{store.Name}] 予約対象・コース・派遣先を設定してください。");
        }
        MonitoringService.ValidateSettings(settings, monitoring);
    }

    private static async Task OpenCalendarAsync(StoreSession session, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Console.WriteLine($"[{session.Store.Name}] 予約入口を開きます。");
        string url = session.Store.EntryUrl.Replace("{GirlId}",
            Uri.EscapeDataString(session.Reservation.GirlId));
        IResponse? response = await session.Page.GotoAsync(url,
            new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 60_000 });
        if (response is not null && response.Status >= 400)
        {
            throw new InvalidOperationException($"[{session.Store.Name}] 予約入口HTTPエラー: {response.Status}");
        }
        await session.Calendar.WaitUntilReadyAsync();
    }

    private static async Task<(StoreSession Session, ReservationSlot Slot)?> FindFirstAsync(
        List<StoreSession> sessions, CancellationToken token)
    {
        MonitorResult? result = await MonitoringRaceService.FindFirstAsync<MonitorResult>(
            sessions.Select<StoreSession, Func<CancellationToken, Task<MonitorResult?>>>(session => async roundToken =>
            {
                Console.WriteLine($"[{session.Store.Name}] 監視開始");
                try
                {
                    ReservationSlot? slot = await new MonitoringService(session.Page, session.Calendar,
                        session.Reservation, session.Monitoring).WaitForAvailableSlotAsync(roundToken);
                    return slot is null ? null : new MonitorResult(session, slot);
                }
                catch (OperationCanceledException) when (roundToken.IsCancellationRequested) { throw; }
                catch
                {
                    await session.Capture.TryCaptureErrorAsync(session.Page, "monitoring_failed");
                    throw;
                }
            }), token);
        return result is null ? null : (result.Session, result.Slot);
    }

    private sealed record MonitorResult(StoreSession Session, ReservationSlot Slot);

    private static async Task<bool> ReserveAsync(StoreSession session, ReservationSlot slot,
        LineNotificationService? notification, CancellationToken token)
    {
        bool submissionStarted = false;
        try
        {
            token.ThrowIfCancellationRequested();
            Console.WriteLine($"[{session.Store.Name}] 他店舗の監視を停止し、予約処理を開始します。");
            // 全監視停止後に予約入口へ戻し、選択店舗の予約セッションを確立します。
            await OpenCalendarAsync(session, token);
            await session.Page.BringToFrontAsync();
            await session.Calendar.ClickAvailableSlotAsync(slot, token);
            await session.Calendar.ThrowIfAbnormalPageAsync();
            await new TimeChangeProposalPage(session.Page, session.Capture).KeepOriginalTimeIfDisplayedAsync();
            CoursePage coursePage = new(session.Page, session.Capture);
            await coursePage.WaitUntilReadyAsync();
            CourseInfo course = await coursePage.FindCourseAsync(session.Reservation);
            token.ThrowIfCancellationRequested();
            await coursePage.SelectCourseAsync(course);
            OptionPage option = new(session.Page, session.Capture);
            await option.WaitUntilReadyAsync();
            token.ThrowIfCancellationRequested();
            await option.ClickNextWithoutOptionsAsync();
            ContactPage contact = new(session.Page, session.Capture);
            await contact.WaitUntilReadyAsync(capture: false);
            await contact.OutputInputStatusAsync();
            await contact.ValidateRequiredInputsAsync();
            string selectedLabel = await contact.SelectDispatchLocationAsync(
                session.Reservation.DispatchLocationValue, session.Reservation.DispatchLocationLabel);
            await contact.CaptureAsync();
            token.ThrowIfCancellationRequested();
            await contact.ClickNextAsync();
            ConfirmPage confirm = new(session.Page, session.Capture);
            await confirm.WaitUntilReadyAsync();
            ReservationConfirmInfo info = await confirm.GetReservationConfirmInfoAsync();
            await confirm.ValidateReservationAsync(info, session.Reservation, slot);
            if (!string.Equals(ReservationSettings.NormalizeLabel(info.DispatchLocationName),
                    ReservationSettings.NormalizeLabel(ConfirmPage.GetDispatchLocationName(selectedLabel)),
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException("確認画面の派遣先が選択内容と一致しません。");
            }
            token.ThrowIfCancellationRequested();
            if (!session.Reservation.SubmitReservation)
            {
                Console.WriteLine(
                    $"[{session.Store.Name}] 確認画面で停止しました。");

                if (notification is not null)
                {
                    await notification.TrySendAsync(
                        t => notification.NotifyConfirmPageReachedAsync(
                            info, t),
                        token);
                }

                return true;
            }

            // この後の例外は送信結果不明として扱い、他店舗では予約しません。
            submissionStarted = true;
            await confirm.ClickSubmitReservationAsync();
            bool confirmed = await confirm.WaitForCompletionAsync(session.Store.CompletionText, token);
            string result = confirmed ? "予約成立を確認しました。" : "最終ボタン押下済み。予約成立は確認できません。画面を確認してください。";
            Console.WriteLine($"[{session.Store.Name}] {result}");
            await session.Capture.TryCaptureErrorAsync(session.Page,
                confirmed ? "reservation_completed" : "submission_unknown");
            if (notification is not null)
            {
                if (confirmed)
                {
                    // 予約成立確認済み
                    await notification.TrySendAsync(
                        t => notification.NotifyReservationCompletedAsync(
                            session.Store.Name,
                            info,
                            t),
                        token);
                }
                else
                {
                    // 予約送信済み・成立未確認
                    await notification.TrySendAsync(
                        t => notification.NotifyReservationSubmittedAsync(
                            info,
                            t),
                        token);
                }
            }
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (PageAbnormalStateException)
        {
            await session.Capture.TryCaptureErrorAsync(session.Page, "abnormal_page");
            throw;
        }
        catch (Exception ex)
        {
            await session.Capture.TryCaptureErrorAsync(session.Page, "reservation_failed");
            if (submissionStarted)
            {
                await NotifyAsync(notification, $"[{session.Store.Name}] 送信結果不明のため全処理を停止します。画面を確認してください。", CancellationToken.None);
                throw new InvalidOperationException($"[{session.Store.Name}] 送信結果不明。他店舗の予約は行いません。", ex);
            }
            Console.WriteLine($"[{session.Store.Name}] 最終送信前の失敗。監視を再開します: {ex.Message}");
            return false;
        }
    }

    private static async Task NotifyAsync(LineNotificationService? notification, string message,
        CancellationToken token)
    {
        Console.WriteLine(message);
        if (notification is not null)
        {
            await notification.TrySendAsync(t => notification.SendTextAsync(message, t), token);
        }
    }

    private sealed record StoreSession(StoreSettings Store, IPage Page, CaptureService Capture,
        ReservationSettings Reservation, MonitoringSettings Monitoring)
    {
        public CalendarPage Calendar { get; } = new(Page, Capture);
    }
}
