using Microsoft.Playwright;
using CityHeavenReservation.Services;

namespace CityHeavenReservation.Pages;

public sealed class OptionPage : BasePage
{
    protected override string CaptureName =>
        "option";

    protected override string DisplayName =>
    "オプション選択画面";

    public OptionPage(
        IPage page,
        CaptureService captureService)
        : base(page, captureService)
    {
    }

    /// <summary>
    /// オプション選択画面が表示されるまで待機します。
    /// </summary>
    public override async Task WaitForDisplayAsync()
    {
        try
        {
            await _page.WaitForURLAsync(
                "**/select_option/**",
                new PageWaitForURLOptions
                {
                    Timeout = 30_000,
                    WaitUntil = WaitUntilState.DOMContentLoaded
                });
        }
        catch (TimeoutException)
        {
            /*
             * URL判定できなかった場合は、
             * 画面上の「確定して次へ」で確認します。
             */
            ILocator nextButton =
                GetNextButtonLocator();

            await nextButton.First.WaitForAsync(
                new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Visible,
                    Timeout = 10_000
                });
        }
    }

    /// <summary>
    /// 現在の画面がオプション選択画面か確認します。
    /// </summary>
    public override async Task<bool> IsDisplayedAsync()
    {
        if (_page.Url.Contains(
                "/select_option/",
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        ILocator nextButtons =
            GetNextButtonLocator();

        return await nextButtons.CountAsync() > 0
            && await nextButtons.First.IsVisibleAsync();
    }

    /// <summary>
    /// オプションを選択せず、
    /// 「確定して次へ」をクリックします。
    /// </summary>
    public async Task ClickNextWithoutOptionsAsync()
    {
        await WaitForDisplayAsync();

        ILocator nextButtons =
            GetNextButtonLocator();

        int buttonCount =
            await nextButtons.CountAsync();

        Console.WriteLine();
        Console.WriteLine(
            $"「確定して次へ」ボタン数: {buttonCount}");

        if (buttonCount == 0)
        {
            throw new InvalidOperationException(
                "「確定して次へ」ボタンが見つかりません。");
        }

        ILocator? targetButton =
            null;

        for (int index = 0;
             index < buttonCount;
             index++)
        {
            ILocator candidate =
                nextButtons.Nth(index);

            if (!await candidate.IsVisibleAsync())
            {
                continue;
            }

            if (!await candidate.IsEnabledAsync())
            {
                continue;
            }

            targetButton =
                candidate;

            break;
        }

        if (targetButton is null)
        {
            throw new InvalidOperationException(
                "表示中かつ操作可能な"
                + "「確定して次へ」ボタンがありません。");
        }

        // 本指名（２回目以降）を選択します。
        await SelectOrderPriceBAsync();

        // 利用可能なオプションを選択します。
        await SelectOptionsAsync("29695", "29696", "29699");

        /*
         * オプションが選択されていないことをログ出力します。
         * ラジオボタン・チェックボックスの両方を確認します。
         */
        int visibleCheckedOptionCount =
            await CountVisibleCheckedOptionsAsync();

        Console.WriteLine(
            $"表示中の選択済みオプション数: "
            + visibleCheckedOptionCount);

        if (visibleCheckedOptionCount > 0)
        {
            Console.WriteLine(
                $"選択済みオプション数: {visibleCheckedOptionCount}");
        }

        Console.WriteLine(
            "オプションを選択せず、"
            + "「確定して次へ」を押します。");

        await targetButton.ScrollIntoViewIfNeededAsync();
        await targetButton.HighlightAsync();

        await targetButton.ClickAsync(
            new LocatorClickOptions
            {
                Timeout = 15_000
            });

        Console.WriteLine(
            "「確定して次へ」を押しました。");
    }

    /// <summary>
    /// 「確定して次へ」ボタンを取得します。
    ///
    /// input、button、aの各形式に対応します。
    /// </summary>
    private ILocator GetNextButtonLocator()
    {
        return _page.Locator(
            "input[type='submit'][value='確定して次へ'],"
            + "input[type='button'][value='確定して次へ'],"
            + "button:has-text('確定して次へ'),"
            + "a:has-text('確定して次へ')");
    }

    /// <summary>
    /// 画面に表示されているチェック済みオプション数を取得します。
    ///
    /// 非表示の制御用inputや、初期状態用のラジオボタンは
    /// オプション選択として扱いません。
    /// </summary>
    private async Task<int> CountVisibleCheckedOptionsAsync()
    {
        ILocator checkedInputs =
            _page.Locator(
                "input[type='checkbox']:checked,"
                + "input[type='radio']:checked"
                + ":not([name='order_price'])");

        int inputCount =
            await checkedInputs.CountAsync();

        int visibleCheckedCount = 0;

        Console.WriteLine(
            $"チェック済みinput総数: {inputCount}");

        for (int index = 0;
             index < inputCount;
             index++)
        {
            ILocator input =
                checkedInputs.Nth(index);

            string? type =
                await input.GetAttributeAsync("type");

            string? name =
                await input.GetAttributeAsync("name");

            string? value =
                await input.GetAttributeAsync("value");

            bool isVisible =
                await input.IsVisibleAsync();

            bool isEnabled =
                await input.IsEnabledAsync();

            Console.WriteLine(
                $"  checked[{index}]"
                + $" type={type}"
                + $" name={name}"
                + $" value={value}"
                + $" visible={isVisible}"
                + $" enabled={isEnabled}");

            /*
             * 非表示のinputは画面制御用と判断し、
             * 選択済みオプションには含めません。
             */
            if (!isVisible)
            {
                continue;
            }

            /*
             * 無効化されたinputもユーザー操作対象外です。
             */
            if (!isEnabled)
            {
                continue;
            }

            visibleCheckedCount++;
        }

        return visibleCheckedCount;
    }

    /// <summary>
    /// 本指名（２回目以降）を選択します。
    /// </summary>
    public async Task SelectOrderPriceBAsync()
    {
        await WaitForDisplayAsync();

        ILocator targetLabel =
            _page.Locator(
                "label[for='option_state_repeat_order_price']");

        ILocator targetInput =
            _page.Locator(
                "#option_state_repeat_order_price");

        await targetLabel.WaitForAsync(
            new LocatorWaitForOptions
            {
                State = WaitForSelectorState.Visible,
                Timeout = 10_000
            });

        await targetLabel.ScrollIntoViewIfNeededAsync();
        await targetLabel.HighlightAsync();

        await targetLabel.ClickAsync(
            new LocatorClickOptions
            {
                Timeout = 10_000
            });

        // Bが選択されたことを確認
        if (!await targetInput.IsCheckedAsync())
        {
            throw new InvalidOperationException(
                "本指名（２回目以降）の選択に失敗しました。");
        }

        Console.WriteLine(
            "本指名（２回目以降）を選択しました。");
    }

    /// <summary>
    /// 指定された複数のオプションを選択します。
    /// </summary>
    public async Task SelectOptionsAsync(params string[] optionIds)
    {
        await WaitForDisplayAsync();

        foreach (string optionId in optionIds)
        {
            ILocator targetInput =
                _page.Locator($"#option_state{optionId}");

            ILocator targetLabel =
                _page.Locator(
                    $"label[for='option_state{optionId}']");

            await targetLabel.WaitForAsync(
                new LocatorWaitForOptions
                {
                    State = WaitForSelectorState.Visible,
                    Timeout = 10_000
                });

            // 未選択の場合のみクリック
            if (!await targetInput.IsCheckedAsync())
            {
                await targetLabel.ScrollIntoViewIfNeededAsync();
                await targetLabel.HighlightAsync();

                await targetLabel.ClickAsync(
                    new LocatorClickOptions
                    {
                        Timeout = 10_000
                    });
            }

            // 選択結果を確認
            if (!await targetInput.IsCheckedAsync())
            {
                throw new InvalidOperationException(
                    $"オプション {optionId} の選択に失敗しました。");
            }

            Console.WriteLine(
                $"オプション {optionId} を選択しました。");
        }
    }
}
