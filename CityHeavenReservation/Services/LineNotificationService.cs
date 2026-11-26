using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using CityHeavenReservation.Models;

namespace CityHeavenReservation.Services;

/// <summary>
/// LINE Messaging APIを使用して、
/// 指定ユーザーへ通知を送信します。
/// </summary>
public sealed class LineNotificationService
{
    private const string PushMessageUrl =
        "https://api.line.me/v2/bot/message/push";

    private readonly HttpClient _httpClient;

    private readonly string _channelAccessToken;

    private readonly string _userId;

    /// <summary>
    /// LINE通知サービスを初期化します。
    /// </summary>
    /// <param name="httpClient">
    /// LINE Messaging APIへの通信に使用するHttpClient。
    /// </param>
    /// <param name="channelAccessToken">
    /// LINE Messaging APIのチャネルアクセストークン。
    /// </param>
    /// <param name="userId">
    /// 通知先のLINEユーザーID。
    /// </param>
    public LineNotificationService(
        HttpClient httpClient,
        string channelAccessToken,
        string userId)
    {
        ArgumentNullException.ThrowIfNull(
            httpClient);

        if (string.IsNullOrWhiteSpace(
                channelAccessToken))
        {
            throw new ArgumentException(
                "LINEチャネルアクセストークンが"
                + "設定されていません。",
                nameof(channelAccessToken));
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new ArgumentException(
                "LINE通知先ユーザーIDが"
                + "設定されていません。",
                nameof(userId));
        }

        _httpClient = httpClient;

        _channelAccessToken =
            channelAccessToken.Trim();

        _userId =
            userId.Trim();
    }

    /// <summary>
    /// LINEへテキストメッセージを送信します。
    /// </summary>
    /// <param name="message">
    /// 送信するメッセージ。
    /// </param>
    /// <param name="cancellationToken">
    /// キャンセルトークン。
    /// </param>
    public async Task SendTextAsync(
        string message,
        CancellationToken cancellationToken =
            default)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException(
                "LINE送信メッセージが空です。",
                nameof(message));
        }

        LinePushRequest requestBody =
            new()
            {
                To = _userId,

                Messages =
                [
                    new LineTextMessage
                    {
                        Type = "text",
                        Text = message
                    }
                ]
            };

        using HttpRequestMessage request =
            new(
                HttpMethod.Post,
                PushMessageUrl);

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                _channelAccessToken);

        request.Content =
            JsonContent.Create(requestBody);

        using HttpResponseMessage response =
            await _httpClient.SendAsync(
                request,
                cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            Console.ForegroundColor =
                ConsoleColor.Green;

            Console.WriteLine(
                "LINE通知を送信しました。");

            Console.ResetColor();

            return;
        }

        string responseBody =
            await response.Content.ReadAsStringAsync(
                cancellationToken);

        throw new InvalidOperationException(
            "LINE通知の送信に失敗しました。"
            + $" StatusCode={(int)response.StatusCode}"
            + $" ({response.StatusCode})"
            + $" Response={responseBody}");
    }

    /// <summary>
    /// LINEプッシュメッセージのリクエストです。
    /// </summary>
    private sealed class LinePushRequest
    {
        [JsonPropertyName("to")]
        public string To { get; init; } =
            string.Empty;

        [JsonPropertyName("messages")]
        public List<LineTextMessage> Messages
        {
            get;
            init;
        } = [];
    }

    /// <summary>
    /// LINEのテキストメッセージです。
    /// </summary>
    private sealed class LineTextMessage
    {
        [JsonPropertyName("type")]
        public string Type { get; init; } =
            "text";

        [JsonPropertyName("text")]
        public string Text { get; init; } =
            string.Empty;
    }

    /// <summary>
    /// 予約確認画面まで正常に到達し、
    /// 予約内容の検証が成功したことをLINE通知します。
    /// </summary>
    public Task NotifyConfirmPageReachedAsync(
        ReservationConfirmInfo confirmInfo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(
            confirmInfo);

        string message =
            "✅【予約確認画面まで到達】\n"
            + "\n"
            + "予約内容の確認が完了しました。\n"
            + "最終予約ボタンは押していません。\n"
            + "\n"
            + $"予約日："
            + $"{confirmInfo.ReservationDate:yyyy/MM/dd}\n"
            + $"開始時刻："
            + $"{confirmInfo.StartTime:HH\\:mm}\n"
            + $"女の子："
            + $"{confirmInfo.GirlName}\n"
            + $"コース："
            + $"{confirmInfo.CourseName}"
            + $"{confirmInfo.CourseMinutes}分\n"
            + $"コース料金："
            + $"{confirmInfo.CoursePrice:N0}円\n"
            + $"指名料："
            + $"{confirmInfo.NominationFee:N0}円\n"
            + $"派遣エリア："
            + $"{confirmInfo.DispatchLocationName}\n"
            + $"交通費："
            + $"{confirmInfo.TransportationFee:N0}円\n"
            + $"合計："
            + $"{confirmInfo.TotalPrice:N0}円\n"
            + "\n"
            + $"確認日時："
            + $"{DateTime.Now:yyyy/MM/dd HH:mm:ss}";

        return SendTextAsync(
            message,
            cancellationToken);
    }

    /// <summary>
    /// 最終予約ボタンの押下に成功したことをLINE通知します。
    ///
    /// 予約完了画面は未確認のため、
    /// 予約成立ではなく予約送信完了として通知します。
    /// </summary>
    public Task NotifyReservationSubmittedAsync(
        ReservationConfirmInfo confirmInfo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(
            confirmInfo);

        string message =
            "📨【予約送信完了】\n"
            + "\n"
            + "最終予約ボタンを押しました。\n"
            + "\n"
            + $"予約日："
            + $"{confirmInfo.ReservationDate:yyyy/MM/dd}\n"
            + $"開始時刻："
            + $"{confirmInfo.StartTime:HH\\:mm}\n"
            + $"女の子："
            + $"{confirmInfo.GirlName}\n"
            + $"コース："
            + $"{confirmInfo.CourseName}"
            + $"{confirmInfo.CourseMinutes}分\n"
            + $"コース料金："
            + $"{confirmInfo.CoursePrice:N0}円\n"
            + $"指名料："
            + $"{confirmInfo.NominationFee:N0}円\n"
            + $"派遣エリア："
            + $"{confirmInfo.DispatchLocationName}\n"
            + $"交通費："
            + $"{confirmInfo.TransportationFee:N0}円\n"
            + $"合計："
            + $"{confirmInfo.TotalPrice:N0}円\n"
            + "\n"
            + "※予約完了画面は未確認です。\n"
            + "送信後の画面または店舗からの連絡を"
            + "確認してください。\n"
            + "\n"
            + $"送信日時："
            + $"{DateTime.Now:yyyy/MM/dd HH:mm:ss}";

        return SendTextAsync(
            message,
            cancellationToken);
    }

    /// <summary>
    /// 予約成立を確認したことをLINE通知します。
    /// </summary>
    public Task NotifyReservationCompletedAsync(
        string storeName,
        ReservationConfirmInfo confirmInfo,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(
            confirmInfo);

        string message =
            "🎉【予約成立】\n"
            + "\n"
            + "予約が正常に成立しました。\n"
            + "\n"
            + $"店舗名：{storeName}\n"
            + $"予約日："
            + $"{confirmInfo.ReservationDate:yyyy/MM/dd}\n"
            + $"開始時刻："
            + $"{confirmInfo.StartTime:HH\\:mm}\n"
            + $"女の子："
            + $"{confirmInfo.GirlName}\n"
            + $"コース："
            + $"{confirmInfo.CourseName} "
            + $"{confirmInfo.CourseMinutes}分\n"
            + $"コース料金："
            + $"{confirmInfo.CoursePrice:N0}円\n"
            + $"指名料："
            + $"{confirmInfo.NominationFee:N0}円\n"
            + $"派遣エリア："
            + $"{confirmInfo.DispatchLocationName}\n"
            + $"交通費："
            + $"{confirmInfo.TransportationFee:N0}円\n"
            + $"合計："
            + $"{confirmInfo.TotalPrice:N0}円\n"
            + "\n"
            + $"予約確定日時："
            + $"{DateTime.Now:yyyy/MM/dd HH:mm:ss}";

        return SendTextAsync(
            message,
            cancellationToken);
    }

    /// <summary>
    /// LINE通知を安全に送信します。
    ///
    /// 送信失敗時はログへ出力しますが、
    /// 呼び出し元へ例外を投げません。
    /// </summary>
    public async Task<bool> TrySendAsync(
        Func<CancellationToken, Task> sendAction,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(
            sendAction);

        try
        {
            await sendAction(
                cancellationToken);

            return true;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor =
                ConsoleColor.Yellow;

            Console.WriteLine();
            Console.WriteLine(
                "LINE通知の送信に失敗しました。");

            Console.WriteLine(
                $"エラー内容: {ex.Message}");

            Console.WriteLine(
                "予約処理の結果には影響させず、"
                + "処理を継続します。");

            Console.ResetColor();

            return false;
        }
    }
}
