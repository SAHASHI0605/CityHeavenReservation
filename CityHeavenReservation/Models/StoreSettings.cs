namespace CityHeavenReservation.Models;

/// <summary>店舗ごとの予約条件です。未指定の既存店舗条件は従来設定を使用します。</summary>
public sealed class StoreSettings
{
    public string Name { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public string EntryUrl { get; set; } = string.Empty;
    public ReservationSettings? Reservation { get; set; }
    public MonitoringSettings? Monitoring { get; set; }

    /// <summary>実画面で確認した予約完了の固有文言。空なら成立とは判定しません。</summary>
    public string CompletionText { get; set; } = string.Empty;
}
