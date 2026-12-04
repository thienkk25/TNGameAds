using System;
using UnityEngine;

namespace TNGameAds
{
    /// <summary>
    /// Where the Ad-Free flag is saved. Replace it to use your own save system / cloud save.
    /// (Nơi lưu trạng thái Ad-Free. Có thể thay bằng hệ thống save riêng.)
    /// </summary>
    public interface IAdFreeStorage
    {
        bool Load();
        void Save(bool isAdFree);
    }

    /// <summary>Default storage based on PlayerPrefs. (Lưu mặc định bằng PlayerPrefs.)</summary>
    public sealed class PlayerPrefsAdFreeStorage : IAdFreeStorage
    {
        public const string DefaultKey = "tngameads.adfree";
        readonly string _key;

        public PlayerPrefsAdFreeStorage(string key = DefaultKey)
        {
            _key = key;
        }

        public bool Load() => PlayerPrefs.GetInt(_key, 0) == 1;

        public void Save(bool isAdFree)
        {
            PlayerPrefs.SetInt(_key, isAdFree ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    /// <summary>In-memory storage, handy for tests. (Lưu trong bộ nhớ, dùng cho test.)</summary>
    public sealed class MemoryAdFreeStorage : IAdFreeStorage
    {
        bool _value;
        public bool Load() => _value;
        public void Save(bool isAdFree) => _value = isAdFree;
    }

    /// <summary>
    /// Holds the "Remove Ads" entitlement. Ad-Free blocks Interstitial + Banner; Rewarded stays available
    /// because the player chooses to watch it. (Quản lý quyền Không quảng cáo: chặn Interstitial và Banner,
    /// Rewarded vẫn dùng được vì người chơi tự chọn xem.)
    /// </summary>
    public sealed class AdFreeService
    {
        IAdFreeStorage _storage;
        bool _isAdFree;

        public event Action<bool> Changed;

        public AdFreeService(IAdFreeStorage storage)
        {
            SetStorage(storage);
        }

        public bool IsAdFree => _isAdFree;

        public void SetStorage(IAdFreeStorage storage)
        {
            _storage = storage ?? new PlayerPrefsAdFreeStorage();
            var loaded = _storage.Load();
            if (loaded == _isAdFree) return;
            _isAdFree = loaded;
            Changed?.Invoke(_isAdFree);
        }

        public void Set(bool isAdFree)
        {
            _storage.Save(isAdFree);
            if (_isAdFree == isAdFree) return;
            _isAdFree = isAdFree;
            Changed?.Invoke(isAdFree);
        }
    }
}
