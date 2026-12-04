using System;

namespace TNGameAds
{
    /// <summary>
    /// Frequency cap for interstitials: start delay, cooldown and "every Nth request".
    /// Pure C#, driven by an injected clock so it is unit-testable.
    /// (Giới hạn tần suất Interstitial: trễ đầu phiên, giãn cách và "mỗi lần thứ N".)
    /// </summary>
    public sealed class InterstitialPolicy
    {
        readonly Func<double> _now;
        readonly double _sessionStart;
        double _lastShown = double.NegativeInfinity;
        int _requestCounter;

        public float Cooldown { get; set; }
        public float FirstDelay { get; set; }
        public int EveryNth { get; set; }

        public InterstitialPolicy(Func<double> now, float cooldown, float firstDelay, int everyNth)
        {
            _now = now ?? throw new ArgumentNullException(nameof(now));
            _sessionStart = _now();
            Cooldown = cooldown;
            FirstDelay = firstDelay;
            EveryNth = everyNth;
        }

        /// <summary>Seconds until time-based caps allow an ad (0 = allowed now). (Số giây còn phải chờ.)</summary>
        public double SecondsUntilAllowed
        {
            get
            {
                var now = _now();
                var untilStart = _sessionStart + FirstDelay - now;
                var untilCooldown = _lastShown + Cooldown - now;
                return Math.Max(0d, Math.Max(untilStart, untilCooldown));
            }
        }

        /// <summary>True if time-based caps allow an interstitial now. (Có được phép theo thời gian không.)</summary>
        public bool IsTimeAllowed => SecondsUntilAllowed <= 0d;

        /// <summary>
        /// Registers a show request and returns whether it may proceed. Counts only requests that pass the
        /// time checks. (Ghi nhận một yêu cầu và trả về có được hiện hay không.)
        /// </summary>
        public bool TryConsumeRequest(out string reason)
        {
            if (!IsTimeAllowed)
            {
                reason = $"cooldown {SecondsUntilAllowed:0.#}s";
                return false;
            }

            _requestCounter++;
            var nth = Math.Max(1, EveryNth);
            if (_requestCounter % nth != 0)
            {
                reason = $"every {nth} requests ({_requestCounter % nth}/{nth})";
                return false;
            }

            reason = null;
            return true;
        }

        /// <summary>Call when a full-screen ad has been shown. (Gọi khi đã hiện quảng cáo.)</summary>
        public void MarkShown() => _lastShown = _now();
    }
}
