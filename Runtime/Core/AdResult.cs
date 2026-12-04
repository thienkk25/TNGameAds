namespace TNGameAds
{
    /// <summary>
    /// Result passed to every show callback. Always delivered exactly once on the main thread.
    /// (Kết quả trả về cho mọi callback hiển thị — luôn gọi đúng 1 lần trên main thread.)
    /// </summary>
    public readonly struct AdResult
    {
        public readonly AdFormat Format;
        public readonly string Placement;
        public readonly AdShowStatus Status;
        public readonly string Message;

        public AdResult(AdFormat format, string placement, AdShowStatus status, string message = null)
        {
            Format = format;
            Placement = placement;
            Status = status;
            Message = message;
        }

        /// <summary>True when the player earned the reward. (Người chơi được nhận thưởng.)</summary>
        public bool IsRewarded => Status == AdShowStatus.Rewarded;

        /// <summary>True when an ad was actually displayed. (Quảng cáo đã thực sự hiển thị.)</summary>
        public bool WasShown =>
            Status == AdShowStatus.Completed ||
            Status == AdShowStatus.Rewarded ||
            Status == AdShowStatus.Cancelled;

        public override string ToString() =>
            string.IsNullOrEmpty(Message)
                ? $"{Format}[{Placement}] {Status}"
                : $"{Format}[{Placement}] {Status} ({Message})";
    }

    /// <summary>Impression-level revenue. (Doanh thu theo lượt hiển thị.)</summary>
    public readonly struct AdRevenue
    {
        public readonly string Provider;
        public readonly string AdNetwork;
        public readonly AdFormat Format;
        public readonly string Placement;
        public readonly string AdUnitId;
        /// <summary>Revenue in <see cref="Currency"/> units (not micros). (Giá trị theo đơn vị tiền, không phải micros.)</summary>
        public readonly double Value;
        public readonly string Currency;
        public readonly string Precision;

        public AdRevenue(string provider, string adNetwork, AdFormat format, string placement,
            string adUnitId, double value, string currency, string precision)
        {
            Provider = provider;
            AdNetwork = adNetwork;
            Format = format;
            Placement = placement;
            AdUnitId = adUnitId;
            Value = value;
            Currency = string.IsNullOrEmpty(currency) ? "USD" : currency;
            Precision = precision;
        }

        public override string ToString() => $"{Provider}/{AdNetwork} {Format} {Value} {Currency}";
    }

    /// <summary>Analytics event payload. (Dữ liệu sự kiện cho analytics.)</summary>
    public readonly struct AdEventInfo
    {
        public readonly AdEventType Type;
        public readonly AdFormat Format;
        public readonly string Placement;
        public readonly string Message;

        public AdEventInfo(AdEventType type, AdFormat format, string placement, string message = null)
        {
            Type = type;
            Format = format;
            Placement = placement;
            Message = message;
        }

        public override string ToString() => $"{Type} {Format}[{Placement}] {Message}";
    }
}
