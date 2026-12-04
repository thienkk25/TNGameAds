using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// Hidden DontDestroyOnLoad object: main-thread queue + real-time timers.
    /// (Object ẩn tồn tại suốt game: hàng đợi main thread và bộ hẹn giờ thời gian thực.)
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(-10000)]
    internal sealed class TNAdsRunner : MonoBehaviour, IAdsScheduler
    {
        struct Timer
        {
            public double At;
            public Action Action;
        }

        static TNAdsRunner _instance;

        readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();
        readonly List<Timer> _timers = new List<Timer>();
        readonly List<Action> _due = new List<Action>();
        readonly object _timerLock = new object();

        public static TNAdsRunner Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("[TNGameAds]");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<TNAdsRunner>();
                return _instance;
            }
        }

        public double Now => Time.realtimeSinceStartupAsDouble;

        public void Post(Action action)
        {
            if (action != null) _queue.Enqueue(action);
        }

        public void Delay(float seconds, Action action)
        {
            if (action == null) return;
            // Called from the main thread in practice, but keep it safe. (Vẫn đảm bảo an toàn đa luồng.)
            Post(() =>
            {
                lock (_timerLock) _timers.Add(new Timer { At = Now + Mathf.Max(0f, seconds), Action = action });
            });
        }

        void Update()
        {
            while (_queue.TryDequeue(out var action)) Run(action);

            _due.Clear();
            lock (_timerLock)
            {
                var now = Now;
                for (var i = _timers.Count - 1; i >= 0; i--)
                {
                    if (_timers[i].At > now) continue;
                    _due.Add(_timers[i].Action);
                    _timers.RemoveAt(i);
                }
            }

            for (var i = _due.Count - 1; i >= 0; i--) Run(_due[i]);
        }

        static void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
            }
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
    }

    /// <summary>Default pauser: Time.timeScale = 0 and AudioListener.pause. (Tạm dừng mặc định.)</summary>
    internal sealed class TimeScaleGamePauser : IGamePauser
    {
        bool _paused;
        float _timeScale = 1f;
        bool _audioPaused;

        public void Pause()
        {
            if (_paused) return;
            _paused = true;
            _timeScale = Time.timeScale;
            _audioPaused = AudioListener.pause;
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }

        public void Resume()
        {
            if (!_paused) return;
            _paused = false;
            // Only restore if nobody changed it meanwhile. (Chỉ khôi phục nếu không ai đổi giá trị.)
            if (Mathf.Approximately(Time.timeScale, 0f)) Time.timeScale = _timeScale;
            AudioListener.pause = _audioPaused;
        }
    }

    internal sealed class NoopGamePauser : IGamePauser
    {
        public void Pause() { }
        public void Resume() { }
    }
}
