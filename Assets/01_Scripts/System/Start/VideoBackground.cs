using Core;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace DiceHero.UI
{
    /// <summary>
    /// 움직이는 배경(타이틀 등). GIF 대신 mp4/webm을 VideoPlayer로 재생해 RawImage에 그린다.
    /// RenderTexture는 영상 크기에 맞춰 런타임에 만들고 정리하므로 에셋을 따로 만들 필요가 없다.
    /// RawImage가 붙은 오브젝트에 이 컴포넌트를 추가하고 Clip만 연결하면 끝.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RawImage))]
    public sealed class VideoBackground : MonoBehaviour
    {
        [Header("영상")]
        [SerializeField] private VideoClip _clip;
        [Tooltip("영상이 준비되기 전(첫 몇 프레임)에 보여 줄 대체 이미지. 비워도 된다.")]
        [SerializeField] private Texture _placeholder;

        [Header("옵션")]
        [SerializeField] private bool _playOnEnable = true;
        [SerializeField] private bool _fillScreen = true;   // true: 화면을 꽉 채우고 넘치는 부분은 잘라냄(Cover), false: 늘려서 맞춤
        [SerializeField] private bool _pointFilter = true;   // 픽셀 아트면 true
        [SerializeField, Range(0.1f, 3f)] private float _speed = 1f;

        private RawImage _image;
        private VideoPlayer _player;
        private RenderTexture _rt;
        private float _videoAspect = 16f / 9f;

        private void Awake()
        {
            _image = GetComponent<RawImage>();
            _image.raycastTarget = false;                 // 배경이 버튼 클릭을 막지 않도록
            if (_placeholder != null) _image.texture = _placeholder;

            _player = gameObject.GetComponent<VideoPlayer>();
            if (_player == null) _player = gameObject.AddComponent<VideoPlayer>();

            _player.playOnAwake = false;
            _player.waitForFirstFrame = true;
            _player.isLooping = true;
            _player.skipOnDrop = true;
            _player.audioOutputMode = VideoAudioOutputMode.None;   // 배경 영상은 소리 없음
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.playbackSpeed = _speed;
            _player.source = VideoSource.VideoClip;
            _player.clip = _clip;
            _player.prepareCompleted += OnPrepared;
            _player.errorReceived += OnError;
        }

        private void OnEnable()
        {
            if (_playOnEnable) Play();
        }

        private void OnDisable()
        {
            if (_player != null && _player.isPlaying) _player.Pause();
        }

        private void OnDestroy()
        {
            if (_player != null)
            {
                _player.prepareCompleted -= OnPrepared;
                _player.errorReceived -= OnError;
            }
            ReleaseTexture();
        }

        /// <summary>재생 시작 (준비가 안 됐으면 준비 후 자동 재생).</summary>
        public void Play()
        {
            if (_player == null || _clip == null) { if (_clip == null) Utils.LogWarning("[VideoBackground] Clip이 비어 있습니다."); return; }
            if (_player.isPrepared) _player.Play();
            else _player.Prepare();
        }

        public void Stop()
        {
            if (_player != null) _player.Stop();
        }

        /// <summary>런타임에 영상 교체 (예: 루프마다 다른 배경).</summary>
        public void SetClip(VideoClip clip)
        {
            _clip = clip;
            if (_player == null) return;
            _player.Stop();
            ReleaseTexture();
            _player.clip = clip;
            if (isActiveAndEnabled) Play();
        }

        private void OnPrepared(VideoPlayer vp)
        {
            ReleaseTexture();

            int w = (int)vp.width, h = (int)vp.height;
            _videoAspect = h > 0 ? (float)w / h : 16f / 9f;

            _rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32)
            {
                name = "VideoBackgroundRT",
                filterMode = _pointFilter ? FilterMode.Point : FilterMode.Bilinear,
                useMipMap = false,
                autoGenerateMips = false
            };
            _rt.Create();

            vp.targetTexture = _rt;
            _image.texture = _rt;
            ApplyUv();
            vp.Play();
        }

        private void OnError(VideoPlayer vp, string message)
        {
            Utils.LogError("[VideoBackground] 재생 실패: " + message);   // 실패해도 placeholder가 계속 보인다
        }

        private void ReleaseTexture()
        {
            if (_rt == null) return;
            if (_player != null && _player.targetTexture == _rt) _player.targetTexture = null;
            if (_image != null && _image.texture == _rt) _image.texture = _placeholder;
            _rt.Release();
            Destroy(_rt);
            _rt = null;
        }

        // 화면 비율이 영상과 다르면 uvRect로 잘라 내 찌그러짐 없이 꽉 채운다 (Cover)
        private void OnRectTransformDimensionsChange()
        {
            if (_image != null) ApplyUv();
        }

        private void ApplyUv()
        {
            if (_image == null) return;
            Rect rect = ((RectTransform)transform).rect;
            if (!_fillScreen || rect.width <= 0f || rect.height <= 0f)
            {
                _image.uvRect = new Rect(0f, 0f, 1f, 1f);
                return;
            }

            float screenAspect = rect.width / rect.height;
            if (screenAspect > _videoAspect)        // 화면이 더 가로로 넓다 → 위아래를 자른다
            {
                float h = _videoAspect / screenAspect;
                _image.uvRect = new Rect(0f, (1f - h) * 0.5f, 1f, h);
            }
            else                                     // 화면이 더 세로로 길다 → 좌우를 자른다
            {
                float w = screenAspect / _videoAspect;
                _image.uvRect = new Rect((1f - w) * 0.5f, 0f, w, 1f);
            }
        }
    }
}
