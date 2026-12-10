using System;
using System.Collections.Generic;

namespace TNGameAds
{
    /// <summary>
    /// Loads the ids of one slot in order until one has an ad. Only one id is requested at a time, so the later ids
    /// cost nothing while the first one fills. Useful in adapters that implement <see cref="IMultiAdUnitProvider"/>.
    /// (Tải lần lượt các ID của một nhóm tới khi có quảng cáo; mỗi lúc chỉ tải một ID nên không tải thừa.)
    /// </summary>
    public sealed class AdUnitWaterfall
    {
        readonly IReadOnlyList<string> _ids;
        readonly Action<string> _load;
        readonly Action _onLoaded;
        readonly Action<string> _onFailed;
        readonly List<string> _errors = new List<string>();
        int _index;

        /// <param name="load">Starts loading one id; report back with <see cref="Loaded"/> / <see cref="Failed"/>. (Bắt đầu tải một ID.)</param>
        /// <param name="onLoaded">An id has an ad. (Một ID đã có quảng cáo.)</param>
        /// <param name="onFailed">No id has an ad. (Không ID nào có quảng cáo.)</param>
        public AdUnitWaterfall(IReadOnlyList<string> ids, Action<string> load, Action onLoaded, Action<string> onFailed)
        {
            _ids = ids ?? throw new ArgumentNullException(nameof(ids));
            _load = load ?? throw new ArgumentNullException(nameof(load));
            _onLoaded = onLoaded;
            _onFailed = onFailed;
        }

        public IReadOnlyList<string> Ids => _ids;
        public bool IsLoading { get; private set; }

        /// <summary>The id being loaded, or null. (ID đang tải, hoặc null.)</summary>
        public string LoadingId => IsLoading ? _ids[_index] : null;

        /// <summary>Starts from the first id; does nothing while loading. (Bắt đầu từ ID đầu; đang tải thì bỏ qua.)</summary>
        public void Load()
        {
            if (IsLoading || _ids.Count == 0) return;
            IsLoading = true;
            _errors.Clear();
            _index = 0;
            LoadCurrent();
        }

        /// <summary>Returns false when this id is not the one being loaded. (Trả false nếu không phải ID đang tải.)</summary>
        public bool Loaded(string id)
        {
            if (LoadingId != id || id == null) return false;
            IsLoading = false;
            _onLoaded?.Invoke();
            return true;
        }

        /// <summary>Moves on to the next id. (Chuyển sang ID tiếp theo.)</summary>
        public bool Failed(string id, string error)
        {
            if (LoadingId != id || id == null) return false;
            _errors.Add(_ids.Count > 1 ? $"{id}: {error}" : error);
            if (++_index < _ids.Count)
            {
                LoadCurrent();
                return true;
            }

            IsLoading = false;
            _onFailed?.Invoke(string.Join("; ", _errors));
            return true;
        }

        /// <summary>Forgets the current load. (Bỏ lượt tải hiện tại.)</summary>
        public void Cancel() => IsLoading = false;

        void LoadCurrent()
        {
            var id = _ids[_index];
            try
            {
                _load(id);
            }
            catch (Exception e)
            {
                TNAdsLog.Exception(e);
                Failed(id, e.Message);
            }
        }
    }
}
