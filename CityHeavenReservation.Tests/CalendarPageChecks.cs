using CityHeavenReservation.Models;
using CityHeavenReservation.Pages;
using CityHeavenReservation.Services;
using Microsoft.Playwright;

internal static class CalendarPageChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        check(CalendarPage.TryParseWeekRange("2026/11/26-12/02", out DateOnly start, out DateOnly end)
            && start == new DateOnly(2026, 11, 26) && end == new DateOnly(2026, 12, 2),
            "月をまたぐ週を解析する");
        check(CalendarPage.TryParseWeekRange("2026/12/31-01/06", out start, out end)
            && end == new DateOnly(2027, 1, 6), "年をまたぐ週を解析する");
        check(!CalendarPage.TryParseWeekRange("2026/12/03-12/20", out _, out _)
            && !CalendarPage.TryParseWeekRange("2026/02/30-03/08", out _, out _),
            "不正な週・日付を選択しない");

        using IPlaywright playwright = await Playwright.CreateAsync();
        await using IBrowser browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Headless = true,
            Args = ["--disable-background-networking"]
        });
        await using IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ServiceWorkers = ServiceWorkerPolicy.Block
        });
        int externalRequests = 0;
        // すべてのページ要求をローカルHTMLで応答し、実サイトへは一切接続しません。
        await context.RouteAsync("**/*", async route =>
        {
            Uri uri = new(route.Request.Url);
            if (uri.Host != "www.cityheaven.net" || !uri.AbsolutePath.StartsWith("/fixture/"))
            {
                externalRequests++;
                await route.AbortAsync();
                return;
            }
            string html = uri.AbsolutePath.Contains("/A6ShopReservation/")
                ? "<iframe id='pcreserveiframe' src='/fixture/S6ShareToReservationLogin/'></iframe>"
                : CalendarHtml;
            await route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html", Body = html });
        });
        IPage page = await context.NewPageAsync();
        await page.GotoAsync("https://www.cityheaven.net/fixture/A6ShopReservation/");
        CaptureService capture = new(new CaptureSettings
        {
            SaveScreenshot = false,
            SaveHtml = false,
            OutputDirectory = Path.Combine(AppContext.BaseDirectory, "CalendarTestArtifacts")
        });
        CalendarPage calendar = new(page, capture);
        await calendar.WaitForDisplayAsync();
        check(page.Url.EndsWith("/S6ShareToReservationLogin/") && await calendar.IsDisplayedAsync(),
            "店舗iframeからカレンダー本体へ移動し認識する");

        DateOnly target = new(2026, 12, 4);
        ReservationSlot? slot = await calendar.FindEarliestAvailableSlotAsync(
            target, new TimeOnly(12, 0), new TimeOnly(13, 0), true);
        check(slot?.Date == target && slot.Time == new TimeOnly(12, 0)
            && await page.Locator("select.selectCalendar").InputValueAsync() == "2",
            "週の非同期更新を待って12月4日の最初の枠を取得する");
        check(await page.EvaluateAsync<int>("window.selectedSlots") == 0,
            "監視のみでは予約枠をクリックしない");

        // 予約直前に入口から開き直す既存制御を再現します。
        await page.ReloadAsync();
        await calendar.ClickAvailableSlotAsync(slot!);
        check(await page.EvaluateAsync<string>("window.clickedDate") == "2026-12-04"
            && await page.EvaluateAsync<string>("window.clickedTime") == "12:00-"
            && await page.EvaluateAsync<int>("window.selectedSlots") == 1,
            "入口へ戻った後も対象週へ移動して正しい日付・時刻だけをクリックする");

        slot = await calendar.FindEarliestAvailableSlotAsync(
            target, new TimeOnly(13, 0), new TimeOnly(13, 0), true);
        check(slot?.Time == new TimeOnly(13, 0), "終了時刻を含む設定で13時枠を取得する");
        check(await calendar.FindEarliestAvailableSlotAsync(
            target, new TimeOnly(13, 0), new TimeOnly(13, 0), false) is null,
            "終了時刻を含まない設定では13時枠を除外する");

        await calendar.FindEarliestAvailableSlotAsync(new DateOnly(2026, 11, 27),
            new TimeOnly(12, 0), new TimeOnly(13, 0), true);
        check(await page.Locator("select.selectCalendar").InputValueAsync() == "1",
            "複数対象日の検索で前の週にも戻れる");
        check(!await calendar.EnsureDateVisibleAsync(new DateOnly(2026, 12, 24)),
            "未公開の対象日は別日の枠を使わず空きなしとする");
        using (CancellationTokenSource cancellation = new())
        {
            cancellation.Cancel();
            try
            {
                await calendar.EnsureDateVisibleAsync(target, cancellation.Token);
                check(false, "停止後に週を変更しない");
            }
            catch (OperationCanceledException) { check(true, "停止後に週を変更しない"); }
        }
        check(externalRequests == 0, "ブラウザテストはローカル応答だけで完了する");
    }

    private const string CalendarHtml = """
        <!doctype html><meta charset="utf-8">
        <select class="selectCalendar" onchange="setTimeout(render, 250)">
        <option value="1">2026/11/26-12/02</option>
        <option value="2">2026/12/03-12/09</option>
        </select>
        <table class="cth"><thead></thead><tbody></tbody></table>
        <script>
        window.selectedSlots = 0;
        function render() {
            const second = document.querySelector('select').value === '2';
            const start = new Date(second ? '2026-12-03T00:00:00Z' : '2026-11-26T00:00:00Z');
            const dates = Array.from({length:7}, (_, i) => {
                const d = new Date(start); d.setUTCDate(d.getUTCDate()+i); return d;
            });
            document.querySelector('thead').innerHTML = '<tr><th>日時</th>' + dates.map(d =>
                '<th class="day">'+d.getUTCDate()+'(木)</th>').join('') + '</tr>';
            document.querySelector('tbody').innerHTML = ['12:00-', '12:30-', '13:00-'].map(time =>
                '<tr><th data-sys_time="'+time+'">'+time+'</th>' + dates.map(d => {
                    const date = d.toISOString().slice(0,10);
                    return '<td><span data-mark="○" onclick="window.selectedSlots++; window.clickedDate=\''+
                        date+'\'; window.clickedTime=\''+time+'\'">○</span>'+
                        '<input type="hidden" class="hid_date" value="'+date+'"></td>';
                }).join('') + '</tr>').join('');
        }
        render();
        </script>
        """;
}
