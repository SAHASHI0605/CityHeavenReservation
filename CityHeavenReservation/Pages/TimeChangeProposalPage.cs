using CityHeavenReservation.Services;
using Microsoft.Playwright;

namespace CityHeavenReservation.Pages;

public sealed class TimeChangeProposalPage : BasePage
{
    protected override string CaptureName =>
        "time_change_proposal";

    protected override string DisplayName =>
        "時刻変更提案画面";

    public TimeChangeProposalPage(
        IPage page,
        CaptureService captureService)
        : base(page, captureService)
    {
    }

    /// <summary>
    /// 時刻変更提案モーダルが表示された場合、
    /// 「変更する、元の時間のまま予約を進める」を選択します。
    /// モーダルが表示されなければ何もしません。
    /// </summary>
    public async Task<bool> KeepOriginalTimeIfDisplayedAsync()
    {
        ILocator modalTitle =
            _page.GetByText(
                "予約開始時間を変更できます",
                new PageGetByTextOptions
                {
                    Exact = false
                });

        try
        {
            await modalTitle.First.WaitForAsync(
                new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Visible,
                    Timeout = 2_000
                });
        }
        catch (TimeoutException)
        {
            Console.WriteLine(
                "時刻変更提案モーダルは表示されませんでした。");

            return false;
        }

        Console.WriteLine(
            "時刻変更提案モーダルを検出しました。");

        await CaptureAsync();

        ILocator keepOriginalButton =
            _page.Locator("#select_change");

        if (await keepOriginalButton.CountAsync() == 0)
        {
            throw new InvalidOperationException(
                "「変更する」ボタン(#select_change)が見つかりません。");
        }

        await keepOriginalButton.WaitForAsync(
            new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 5_000
            });

        Console.WriteLine(
            "「変更する」をクリックします。");

        await keepOriginalButton.HighlightAsync();

        await keepOriginalButton.ClickAsync(
            new LocatorClickOptions
            {
                Force = true,
                Timeout = 10_000
            });

        Console.WriteLine(
            "「変更する」を選択しました。");

        return true;

    }
}
