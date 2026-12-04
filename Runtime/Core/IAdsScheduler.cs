using System;

namespace TNGameAds
{
    /// <summary>
    /// Main-thread dispatcher + real-time clock. The default implementation is a hidden
    /// DontDestroyOnLoad runner; tests inject a manual one.
    /// (Bộ điều phối main thread + đồng hồ thực. Mặc định là một runner ẩn; test có thể thay thế.)
    /// </summary>
    public interface IAdsScheduler
    {
        /// <summary>Real time in seconds, unaffected by Time.timeScale. (Thời gian thực, không bị timeScale ảnh hưởng.)</summary>
        double Now { get; }

        /// <summary>Queues an action for the main thread. Safe from any thread. (Đưa action về main thread.)</summary>
        void Post(Action action);

        /// <summary>Runs an action after a real-time delay on the main thread. (Chạy action sau một khoảng trễ.)</summary>
        void Delay(float seconds, Action action);
    }

    /// <summary>Pauses / resumes the game around full-screen ads. (Tạm dừng / tiếp tục game quanh quảng cáo.)</summary>
    public interface IGamePauser
    {
        void Pause();
        void Resume();
    }
}
