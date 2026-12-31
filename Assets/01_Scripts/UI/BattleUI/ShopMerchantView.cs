using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 상점 주인 그림. 평소 동작을 반복하다가, PlayReact를 부르면 반응 동작을 한 번 재생하고 평소로 돌아온다.
    ///  - Shop_Popup/Root/Merchant/Merchant_Image에 붙인다. 상점이 열려 켜질 때마다 평소 동작 첫 장부터 시작한다.
    ///  - 속도는 게임 배속과 상관없이 일정하고, 일시정지하면 같이 멈춘다 (BattleBackground의 상점 배경과 같은 방식).
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class ShopMerchantView : MonoBehaviour
    {
        // 상점이 열리는 무거운 프레임에 여러 장을 건너뛰지 않게 한 프레임에 진행할 최대 시간
        private const float MaxStep = 0.05f;

        [Header("평소 동작 (계속 반복)")]
        [Tooltip("재생할 순서대로 넣는다. 비우면 Image에 넣어 둔 그림을 그대로 쓴다.")]
        [SerializeField] private Sprite[] _idleFrames;
        [Tooltip("초당 장수")]
        [SerializeField, Min(1f)] private float _idleFps = 8f;

        [Header("반응 동작 (구매·다시 굴리기 때 한 번)")]
        [Tooltip("재생할 순서대로 넣는다. 비우면 반응 없이 평소 동작을 이어 간다.")]
        [SerializeField] private Sprite[] _reactFrames;
        [Tooltip("초당 장수")]
        [SerializeField, Min(1f)] private float _reactFps = 12f;

        private Image _image;
        private float _time;
        private bool _reacting;

        private void Awake() => _image = GetComponent<Image>();

        private void OnEnable() => PlayIdle();

        /// <summary>반응 동작을 한 번 재생한다. 이미 재생 중이면 끊지 않고 이어 간다 (주사위가 순간 이동하지 않게).</summary>
        public void PlayReact()
        {
            if (_reacting || !isActiveAndEnabled || !HasFrames(_reactFrames)) return;
            _reacting = true;
            _time = 0f;
            Show(_reactFrames, 0);
        }

        private void PlayIdle()
        {
            _reacting = false;
            _time = 0f;
            if (HasFrames(_idleFrames)) Show(_idleFrames, 0);
        }

        private void Update()
        {
            if (Time.timeScale <= 0f) return;
            _time += Mathf.Min(Time.unscaledDeltaTime, MaxStep);

            if (_reacting)
            {
                int frame = (int)(_time * _reactFps);
                if (frame < _reactFrames.Length) Show(_reactFrames, frame);
                else PlayIdle();
                return;
            }

            if (!HasFrames(_idleFrames)) return;
            _time %= _idleFrames.Length / _idleFps;   // 오래 머물러도 시간이 계속 커지지 않게 한 바퀴마다 되감는다
            Show(_idleFrames, Mathf.Min((int)(_time * _idleFps), _idleFrames.Length - 1));
        }

        private void Show(Sprite[] frames, int index)
        {
            Sprite next = frames[index];
            if (next != null && _image.sprite != next) _image.sprite = next;   // 빈 칸이 섞여 있으면 앞 그림을 유지
        }

        private static bool HasFrames(Sprite[] frames) => frames != null && frames.Length > 0;

#if UNITY_EDITOR
        [ContextMenu("Test/반응 동작 재생 (Play 중)")]
        private void TestReact()
        {
            if (Application.isPlaying) PlayReact();
        }
#endif
    }
}
