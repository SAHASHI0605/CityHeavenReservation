using CityHeavenReservation.Models;
using CityHeavenReservation.Pages;
using CityHeavenReservation.Services;
using Microsoft.Playwright;

internal static class ContactPageChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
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
        string fixture = string.Empty;
        int submissions = 0;
        int confirmationsAtSubmission = 0;
        int externalRequests = 0;
        await context.RouteAsync("**/*", async route =>
        {
            Uri uri = new(route.Request.Url);
            if (uri.Host != "fixture.invalid")
            {
                externalRequests++;
                await route.AbortAsync();
                return;
            }
            if (uri.AbsolutePath.StartsWith("/confirm/"))
            {
                submissions++;
                confirmationsAtSubmission = uri.Query.Contains("checked=true") ? 1 : 0;
                await route.FulfillAsync(new RouteFulfillOptions
                {
                    ContentType = "text/html",
                    Body = "<h1>確認</h1><button id='reservation_confirm' onclick='window.finalClicked=true'>最終送信</button>"
                });
                return;
            }
            await route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html", Body = fixture });
        });
        IPage page = await context.NewPageAsync();
        CaptureService capture = new(new CaptureSettings
        {
            SaveScreenshot = false,
            SaveHtml = false,
            OutputDirectory = Path.Combine(AppContext.BaseDirectory, "ContactTestArtifacts")
        });
        ContactPage contact = new(page, capture);

        async Task LoadAsync(string control, bool reject = false)
        {
            fixture = "<!doctype html><meta charset='utf-8'>" + control
                + "<span class='errorstyle' style='display:none'>お店からの連絡を確認してください。</span>"
                + "<button id='next' onclick=\""
                + (reject
                    ? "document.querySelector('.errorstyle').style.display='block'"
                    : "location.href='/confirm/fixture?checked='+Boolean(document.querySelector('#contact_from_check')?.checked)")
                + "\">確定して次へ</button>";
            await page.GotoAsync("https://fixture.invalid/input_profile/fixture");
        }

        await LoadAsync("<input type='checkbox' id='contact_from_check'>");
        await contact.ClickNextAsync();
        check(page.Url.Contains("/confirm/") && confirmationsAtSubmission == 1,
            "必須の連絡確認を選択してから確認画面へ進む");
        check(!await page.EvaluateAsync<bool>("Boolean(window.finalClicked)"),
            "連絡先画面の遷移で最終予約ボタンは押さない");

        await LoadAsync("<input type='checkbox' id='contact_from_check' checked>");
        await contact.ClickNextAsync();
        check(confirmationsAtSubmission == 1, "選択済みの確認欄を解除しない");

        await LoadAsync("<input type='checkbox' id='contact_from_check' style='display:none'>"
            + "<label class='contact_from_check' onclick=\"const c=document.querySelector('#contact_from_check');c.checked=!c.checked\">確認しました</label>");
        await contact.ClickNextAsync();
        check(confirmationsAtSubmission == 1, "非表示checkboxは実画面と同じ独自ラベルから選択する");

        await LoadAsync(string.Empty);
        await contact.ClickNextAsync();
        check(page.Url.Contains("/confirm/"), "確認欄がない既存店舗も引き続き遷移できる");

        int before = submissions;
        await LoadAsync("<input type='checkbox' id='contact_from_check' disabled>");
        try
        {
            await contact.ClickNextAsync();
            check(false, "操作不能な確認欄では送信しない");
        }
        catch (InvalidOperationException)
        {
            check(submissions == before && page.Url.Contains("/input_profile/"),
                "操作不能な確認欄では送信しない");
        }

        await LoadAsync("<input type='checkbox' id='contact_from_check'>", reject: true);
        try
        {
            await contact.ClickNextAsync();
            check(false, "画面の入力エラーを具体的に報告する");
        }
        catch (InvalidOperationException ex)
        {
            check(ex.Message.Contains("お店からの連絡を確認してください。")
                && page.Url.Contains("/input_profile/"), "画面の入力エラーを具体的に報告する");
        }
        check(externalRequests == 0, "連絡先テストも実サイトへ通信しない");
    }
}
