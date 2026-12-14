using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// UI 스타일 가이드: 640x360 기준 화면을 정수 배율(2x, 3x, 4x…)로만 확대한다 (픽셀 아트라 비정수 배율은 흐려짐).
    /// Canvas에 붙이면 CanvasScaler를 Constant Pixel Size로 바꾸고, 창 크기가 바뀔 때마다 배율을 다시 맞춘다.
    /// 남는 가장자리는 배경 이미지가 채워야 한다 (UI 담당).
    /// </summary>
    [RequireComponent(typeof(Canvas), typeof(CanvasScaler))]
    public sealed class IntegerCanvasScaler : MonoBehaviour
    {
        [SerializeField] private Vector2Int _referenceResolution = new Vector2Int(640, 360);

        private CanvasScaler _scaler;
        private int _width, _height;

        public int CurrentScale { get; private set; } = 1;

        private void Awake()
        {
            _scaler = GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            Apply();
        }

        private void Update()
        {
            if (Screen.width != _width || Screen.height != _height) Apply();   // 정수 비교 두 번이라 비용이 거의 없다
        }

        private void Apply()
        {
            _width = Screen.width;
            _height = Screen.height;

            int scale = Mathf.Min(_width / _referenceResolution.x, _height / _referenceResolution.y);   // 정수 나눗셈 = 내림
            if (scale < 1) scale = 1;   // 기준보다 작은 창은 축소 대신 1배 (잘림)

            CurrentScale = scale;
            if (!Mathf.Approximately(_scaler.scaleFactor, scale)) _scaler.scaleFactor = scale;
        }
    }
}
