using System.Text.RegularExpressions;
using CityHeavenReservation.Services;
using Microsoft.Playwright;
using CityHeavenReservation.Models;
using System.Globalization;

namespace CityHeavenReservation.Pages;

public sealed class ConfirmPage : BasePage
{
    private bool _isSubmitClicked;

    protected override string CaptureName =>
        "confirm";

    protected override string DisplayName =>
    "確認画面";

    public ConfirmPage(
        IPage page,
        CaptureService captureService)
        : base(page, captureService)
    {
    }

    /// <summary>
    /// 確認画面が表示されるまで待機します。
    /// </summary>
    public override async Task WaitForDisplayAsync()
    {
        try
        {
            await _page.WaitForURLAsync(
                "**/confirm/**",
                new PageWaitForURLOptions
                {
                    Timeout = 30_000,
                    WaitUntil =
                        WaitUntilState.DOMContentLoaded
                });
        }
        catch (TimeoutException)
        {
            ILocator confirmText =
                _page.GetByText(
                    "確認",
                    new PageGetByTextOptions
                    {
                        Exact = true
                    });

            await confirmText.First.WaitForAsync(
                new LocatorWaitForOptions
                {
                    State =
                        WaitForSelectorState.Visible,
                    Timeout = 10_000
                });
        }

        await ThrowIfExpiredAsync();
    }

    /// <summary>
    /// 現在の画面が確認画面か確認します。
    /// </summary>
    public override async Task<bool> IsDisplayedAsync()
    {
        if (_page.Url.Contains(
                "/confirm/",
                StringComparison.OrdinalIgnoreCase))
        {
            return !await HasExpiredErrorAsync();
        }

        return false;
    }

    private async Task ThrowIfExpiredAsync()
    {
        if (await HasExpiredErrorAsync())
        {
            throw new InvalidOperationException(
                "確認画面でページの有効期限切れが"
                + "発生しました。");
        }
    }

    private async Task<bool> HasExpiredErrorAsync()
    {
        ILocator expiredMessage =
            _page.GetByText(
                "ページの有効期限が切れました",
                new PageGetByTextOptions
                {
                    Exact = false
                });

        return await expiredMessage.CountAsync() > 0
            && await expiredMessage.First.IsVisibleAsync();
    }

    /// <summary>
    /// dtの項目名から対応するddの内容を取得します。
    /// </summary>
    /// <param name="label">
    /// 項目名
    /// </param>
    /// <returns>
    /// ddの表示文字列
    /// </returns>
    private async Task<string> GetDefinitionValueAsync(
        string label)
    {
        /*
         * dtが指定文字列と一致するdlを探します。
         */
        ILocator definition =
            _page
                .Locator("form#next_form dl")
                .Filter(
                    new LocatorFilterOptions
                    {
                        Has =
                            _page.GetByText(
                                label,
                                new PageGetByTextOptions
                                {
                                    Exact = true
                                })
                    });

        if (await definition.CountAsync() == 0)
        {
            throw new InvalidOperationException(
                $"確認画面に「{label}」が見つかりません。");
        }

        ILocator value =
            definition
                .First
                .Locator("dd");

        if (await value.CountAsync() == 0)
        {
            throw new InvalidOperationException(
                $"確認画面の「{label}」に値がありません。");
        }

        string text =
            await value.First.InnerTextAsync();

        /*
         * 改行・タブ・連続空白を
         * 半角スペース1つへ統一します。
         */
        text =
            Regex.Replace(
                text,
                @"\s+",
                " ");

        return text.Trim();
    }

    /// <summary>
    /// 確認画面の取得テストです。
    /// </summary>
    public async Task OutputConfirmValuesAsync()
    {
        Console.WriteLine();
        Console.WriteLine("==========確認画面==========");

        Console.WriteLine(
            $"日時      : {await GetDefinitionValueAsync("日時")}");

        Console.WriteLine(
            $"女の子    : {await GetDefinitionValueAsync("女の子")}");

        Console.WriteLine(
            $"指名料    : {await GetDefinitionValueAsync("指名料")}");

        Console.WriteLine(
            $"コース    : {await GetDefinitionValueAsync("コース")}");

        Console.WriteLine(
            $"交通費    : {await GetDefinitionValueAsync("交通費")}");

        Console.WriteLine(
            $"合計      : {await GetDefinitionValueAsync("合計")}");

        Console.WriteLine("============================");
    }

    /// <summary>
    /// 確認画面の内容を取得します。
    /// </summary>
    public async Task<ReservationConfirmInfo>
        GetReservationConfirmInfoAsync()
    {
        string dateTime =
            await GetDefinitionValueAsync("日時");

        string girl =
            await GetDefinitionValueAsync("女の子");

        string nomination =
            await GetDefinitionValueAsync("指名料");

        string course =
            await GetDefinitionValueAsync("コース");

        string transportation =
            await GetDefinitionValueAsync("交通費");

        string total =
            await GetDefinitionValueAsync("合計");

        ReservationConfirmInfo info =
            new()
            {
                ReservationDate =
                    ParseReservationDate(dateTime),

                StartTime =
                    ParseReservationTime(dateTime),

                GirlName =
                    girl,

                NominationFee =
                    ParsePrice(nomination),

                CourseName =
                    ParseCourseName(course),

                CourseMinutes =
                    ParseCourseMinutes(course),

                CoursePrice =
                    ParseCoursePrice(course),

                DispatchLocationName =
                    ParseDispatchLocationName(
                        transportation),

                TransportationFee =
                    ParseTransportationPrice(
                        transportation),

                TotalPrice =
                    ParsePrice(total)
            };

        return info;
    }

    private static DateOnly
    ParseReservationDate(
        string text)
    {
        Match match =
            Regex.Match(
                text,
                @"\d{4}/\d{2}/\d{2}");

        if (!match.Success)
        {
            throw new InvalidOperationException(
                "予約日を取得できません。");
        }

        return DateOnly.ParseExact(
            match.Value,
            "yyyy/MM/dd",
            CultureInfo.InvariantCulture);
    }

    private static TimeOnly
    ParseReservationTime(
        string text)
    {
        Match match =
            Regex.Match(
                text,
                @"\d{2}:\d{2}");

        if (!match.Success)
        {
            throw new InvalidOperationException(
                "開始時刻を取得できません。");
        }

        return TimeOnly.ParseExact(
            match.Value,
            "HH:mm",
            CultureInfo.InvariantCulture);
    }

    private static decimal
    ParsePrice(
        string text)
    {
        text =
            text
                .Replace("円", "")
                .Replace(",", "")
                .Trim();

        if (!decimal.TryParse(
                text,
                out decimal price))
        {
            throw new InvalidOperationException(
                $"金額を取得できません。({text})");
        }

        return price;
    }

    private static string
    ParseCourseName(
        string text)
    {
        Match match =
            Regex.Match(
                text,
                @"^(.*?)(\d+)分");

        if (!match.Success)
        {
            throw new InvalidOperationException(
                "コース名を取得できません。");
        }

        return match.Groups[1]
            .Value
            .Trim();
    }

    private static int
    ParseCourseMinutes(
        string text)
    {
        Match match =
            Regex.Match(
                text,
                @"(\d+)分");

        if (!match.Success)
        {
            throw new InvalidOperationException(
                "コース時間を取得できません。");
        }

        return int.Parse(
            match.Groups[1].Value);
    }

    private static decimal
    ParseCoursePrice(
        string text)
    {
        Match match =
            Regex.Match(
                text,
                @"([\d,]+)円");

        if (!match.Success)
        {
            throw new InvalidOperationException(
                "コース料金を取得できません。");
        }

        return ParsePrice(
            match.Groups[1].Value);
    }
    private static string
    ParseDispatchLocationName(
        string text)
    {
        Match match =
            Regex.Match(
                text,
                @"^(.*?)\s+[\d,]+円");

        if (!match.Success)
        {
            return text.Trim();
        }

        return match.Groups[1]
            .Value
            .Trim();
    }

    private static decimal
    ParseTransportationPrice(
        string text)
    {
        Match match =
            Regex.Match(
                text,
                @"([\d,]+)円");

        if (!match.Success)
        {
            return 0;
        }

        return ParsePrice(
            match.Groups[1].Value);
    }

    /// <summary>
    /// 確認画面の内容を検証します。
    /// </summary>
    public async Task ValidateReservationAsync(
        ReservationConfirmInfo confirmInfo,
        ReservationSettings reservationSettings,
        ReservationSlot reservedSlot)
    {
        List<string> errors = [];

        ValidateReservationDate(
            confirmInfo,
            reservedSlot,
            errors);

        //ValidateStartTime(
        //    confirmInfo,
        //    reservedSlot,
        //    errors);

        ValidateCourse(
            confirmInfo,
            reservationSettings,
            errors);

        if (reservationSettings.ExpectedCoursePrice is decimal coursePrice
            && confirmInfo.CoursePrice != coursePrice)
        {
            errors.Add("コース料金が設定と一致しません。");
        }
        if (reservationSettings.ExpectedTransportationFee is decimal transportationFee
            && confirmInfo.TransportationFee != transportationFee)
        {
            errors.Add("交通費が設定と一致しません。");
        }

        ValidateDispatchLocation(
            confirmInfo,
            reservationSettings,
            errors);

        if (errors.Count == 0)
        {
            Console.ForegroundColor =
                ConsoleColor.Green;

            Console.WriteLine();
            Console.WriteLine(
                "予約内容の確認が完了しました。");

            Console.ResetColor();

            return;
        }

        Console.ForegroundColor =
            ConsoleColor.Red;

        Console.WriteLine();
        Console.WriteLine(
            "予約内容が一致しません。");

        foreach (string error in errors)
        {
            Console.WriteLine($"・{error}");
        }

        Console.ResetColor();

        await CaptureAsync(
            "error_confirm_validation");

        throw new InvalidOperationException(
            "予約内容が一致しません。");
    }

    private static void ValidateReservationDate(
        ReservationConfirmInfo confirmInfo,
        ReservationSlot reservedSlot,
        List<string> errors)
    {
        if (confirmInfo.ReservationDate
            == reservedSlot.Date)
        {
            return;
        }

        errors.Add(
            "予約日が違います。"
            + $" 選択枠={reservedSlot.Date:yyyy/MM/dd}"
            + $" 画面={confirmInfo.ReservationDate:yyyy/MM/dd}");
    }

    //private static void ValidateStartTime(
    //    ReservationConfirmInfo confirmInfo,
    //    ReservationSlot reservedSlot,
    //    List<string> errors)
    //{
    //    if (confirmInfo.StartTime
    //        == reservedSlot.Time)
    //    {
    //        return;
    //    }

    //    errors.Add(
    //        "開始時刻が違います。"
    //        + $" 選択枠={reservedSlot.Time:HH\\:mm}"
    //        + $" 画面={confirmInfo.StartTime:HH\\:mm}");
    //}

    private static void ValidateCourse(
        ReservationConfirmInfo confirmInfo,
        ReservationSettings reservationSettings,
        List<string> errors)
    {
        if (confirmInfo.CourseMinutes
            != reservationSettings.CourseMinutes)
        {
            errors.Add(
                "コース時間が違います。"
                + $" 設定={reservationSettings.CourseMinutes}分"
                + $" 画面={confirmInfo.CourseMinutes}分");
        }

        string expectedCourseName =
            reservationSettings.PriceListName.Trim();

        string actualCourseName =
            confirmInfo.CourseName.Trim();

        if (!string.Equals(
                expectedCourseName,
                actualCourseName,
                StringComparison.Ordinal))
        {
            errors.Add(
                "コース名が違います。"
                + $" 設定={expectedCourseName}"
                + $" 画面={actualCourseName}");
        }
    }

    private static void ValidateDispatchLocation(
    ReservationConfirmInfo confirmInfo,
    ReservationSettings reservationSettings,
    List<string> errors)
    {
        if (!string.IsNullOrWhiteSpace(reservationSettings.DispatchLocationLabel)
            && ReservationSettings.NormalizeLabel(confirmInfo.DispatchLocationName)
                != ReservationSettings.NormalizeLabel(
                    GetDispatchLocationName(reservationSettings.DispatchLocationLabel)))
        {
            errors.Add("派遣先が設定と一致しません。");
        }
    }

    /// <summary>
    /// 「上記に同意の上、ネット予約する」ボタンを押します。
    /// </summary>
    public async Task ClickSubmitReservationAsync()
    {
        if (_isSubmitClicked)
        {
            throw new InvalidOperationException(
                "最終予約ボタンはすでに押されています。"
                + " 二重送信を防ぐため処理を停止します。");
        }

        /*
         * ボタン押下直前に、
         * ログイン切れ・CAPTCHA・メンテナンス画面を
         * 再確認します。
         */
        await ThrowIfAbnormalPageAsync();

        ILocator submitButton =
            _page.Locator("#reservation_confirm");

        int count =
            await submitButton.CountAsync();

        if (count == 0)
        {
            throw new InvalidOperationException(
                "「上記に同意の上、ネット予約する」"
                + "ボタンが見つかりませんでした。");
        }

        if (!await submitButton.First.IsVisibleAsync())
        {
            throw new InvalidOperationException(
                "「上記に同意の上、ネット予約する」"
                + "ボタンが表示されていません。");
        }

        if (!await submitButton.First.IsEnabledAsync())
        {
            throw new InvalidOperationException(
                "「上記に同意の上、ネット予約する」"
                + "ボタンを操作できません。");
        }

        Console.WriteLine();
        Console.WriteLine(
            "最終予約ボタンの押下処理を開始します。");

        /*
         * クリック処理へ入った時点で、
         * 二重クリック防止フラグを立てます。
         */
        _isSubmitClicked = true;

        /*
         * クリックによってページ遷移または
         * JavaScript送信が発生します。
         *
         * NetworkIdleは外部通信が残るサイトで
         *待ち続ける可能性があるため、
         * DOMContentLoadedを使用します。
         */
        await submitButton.First.ClickAsync(
            new LocatorClickOptions
            {
                Timeout = 30_000
            });

        Console.WriteLine(
            "最終予約ボタンを押しました。");

        Console.WriteLine(
            $"現在URL: {_page.Url}");
    }
    /// <summary>選択肢の末尾料金を除いて派遣エリア名を取得します。</summary>
    public static string GetDispatchLocationName(string label)
    {
        return Regex.Replace(label, @"\s*[\d,]+円\s*$", string.Empty).Trim();
    }

    /// <summary>実画面で確認した固有文言のみで成立を判定します。</summary>
    public async Task<bool> WaitForCompletionAsync(string completionText, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(completionText)) return false;
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            token.ThrowIfCancellationRequested();
            await ThrowIfAbnormalPageAsync();
            ILocator text = _page.GetByText(completionText,
                new PageGetByTextOptions { Exact = true });
            if (!_page.Url.Contains("/confirm/", StringComparison.OrdinalIgnoreCase)
                && await text.CountAsync() > 0 && await text.First.IsVisibleAsync())
            {
                return true;
            }
            await Task.Delay(250, token);
        }
        return false;
    }
}