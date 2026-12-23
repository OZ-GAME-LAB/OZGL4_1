using System;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Common;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 화면 가운데 주사위 굴림 팝업. ROLL을 누르면(= 플레이어의 DiceRolledEvent) 주사위가 굴러가고 나온 눈을 보여 준 뒤 닫히며,
    /// 끝나는 순간 RollAnimationFinishedEvent를 발행한다 (총합 갱신, ROLL/STOP 재활성화, 총합 공개의 기준 시점).
    /// 몬스터의 굴림은 이벤트로 오지 않으므로 이 팝업에도 나타나지 않는다.
    /// 굴리는 동안은 _rollFrames(스프라이트 시트 프레임)를 스크립트로 바꿔 끼우고,
    /// 끝나면 나온 눈 값의 숫자 주사위 그림(_faces)을 보여 준다. 그림이 없는 값은 아이콘 + 숫자 텍스트로 대신한다.
    /// 벨페고르 디버프로 눈이 가려진 턴(DiceRolledEvent.HideFace)에는 나온 눈 대신 "?" 주사위를 보여 준다. 총합은 그대로 보인다. (RMS)
    /// Animator를 쓰지 않는 이유: UI에 Animator를 붙이면 재생하지 않을 때도 Canvas를 매 프레임 다시 그리고,
    /// 이 팝업의 다른 연출과 시간 기준(배속 무시)을 맞추기도 어렵다. (RMS: 프레임 굴림 추가)
    /// </summary>
    public sealed class DiceRollPopup : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private Image _diceImage;
        [SerializeField] private TMP_Text _valueLabel;
        [SerializeField] private DiceIconLibrary _icons;
        [SerializeField] private float _rollSeconds = 0.8f;
        [SerializeField] private float _holdSeconds = 0.4f;

        [Header("굴림 프레임 (비워 두면 예전처럼 아이콘을 회전)")]
        [Tooltip("DiceRoll_sprite_0 ~ 12 순서대로")]
        [SerializeField] private Sprite[] _rollFrames;
        [SerializeField, Min(1)] private int _framesPerSecond = 16;
        [Tooltip("결과 그림이 없는 값일 때, 굴린 주사위의 아이콘으로 바꿔 보여 준다. 끄면 마지막 프레임에서 멈춘다.")]
        [SerializeField] private bool _showIconAfterRoll = true;

        [Header("결과 눈 그림")]
        [Tooltip("눈 값 → 숫자 주사위 그림. 그림이 있는 값은 숫자 텍스트를 숨긴다.")]
        [SerializeField] private DiceFaceLibrary _faces;
        [Tooltip("눈이 가려진 턴(벨페고르)에 보여 줄 ? 주사위. 비워 두면 주사위 아이콘 + ? 글자로 대신한다.")]
        [SerializeField] private Sprite _hiddenFace;
        [Tooltip("결과 그림이 나올 때 한 번 커졌다 돌아오는 정도 (0.2 = 20%). 0이면 끔.")]
        [SerializeField, Range(0f, 1f)] private float _facePunch = 0.2f;
        [SerializeField, Min(0.05f)] private float _facePunchSeconds = 0.25f;

        public bool IsPlaying { get; private set; }

        private void Awake() => _root.SetActive(false);

        private void OnEnable() => SystemEventBus.Subscribe<DiceRolledEvent>(OnDiceRolled);
        private void OnDisable() => SystemEventBus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);

        private void OnDiceRolled(in DiceRolledEvent e)
        {
            if (!e.IsPlayer) return;
            PlayAsync(e.Batch.R0, e.Batch.RunningRawTotal, e.HideFace).Forget();
        }

        private async UniTaskVoid PlayAsync(DiceFaceResult face, int runningTotal, bool hideFace)
        {
            var ct = this.GetCancellationTokenOnDestroy();
            IsPlaying = true;
            _root.SetActive(true);
            _valueLabel.text = "";
            Sprite icon = _icons != null ? _icons.Get(face.DefinitionId) : null;

            Transform dice = _diceImage.transform;
            dice.DOKill(true);
            dice.localRotation = Quaternion.identity;

            if (_rollFrames != null && _rollFrames.Length > 0)
            {
                // 프레임 굴림: 시트 그림이 이미 구르고 있으므로 회전하지 않는다 (회전하면 픽셀이 깨짐)
                float step = 1f / _framesPerSecond;
                float elapsed = 0f;
                int frame = 0;
                while (elapsed < _rollSeconds)
                {
                    _diceImage.sprite = _rollFrames[frame % _rollFrames.Length];
                    frame++;
                    await UniTask.Delay(TimeSpan.FromSeconds(step), DelayType.UnscaledDeltaTime, cancellationToken: ct);
                    elapsed += step;
                }
            }
            else
            {
                // 프레임이 없을 때: 예전 방식 (아이콘 회전)
                _diceImage.sprite = icon;
                dice.DORotate(new Vector3(0f, 0f, 360f * 3f), _rollSeconds, RotateMode.FastBeyond360)
                    .SetEase(Ease.OutCubic).SetLink(gameObject);
                await UniTask.Delay(TimeSpan.FromSeconds(_rollSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);
            }

            // 결과 표시: 숫자 주사위 그림이 있으면 그것만, 없으면 아이콘 + 숫자 텍스트
            if (TryGetFace(face.Value, hideFace, out Sprite faceSprite))
            {
                dice.DOKill(true);
                dice.localRotation = Quaternion.identity;
                _diceImage.sprite = faceSprite;
                _valueLabel.gameObject.SetActive(false);

                // 결과 강조: 한 번 "툭" 커졌다 돌아옴 (vibrato 1, elasticity 0 → 흔들림 없이 한 번만)
                if (_facePunch > 0f)
                {
                    dice.localScale = Vector3.one;
                    dice.DOPunchScale(Vector3.one * _facePunch, _facePunchSeconds, 1, 0f)
                        .SetUpdate(true)   // 이 팝업은 배속과 상관없이 돈다
                        .SetLink(gameObject);
                }
            }
            else
            {
                bool usedFrames = _rollFrames != null && _rollFrames.Length > 0;
                if (usedFrames && _showIconAfterRoll && icon != null) _diceImage.sprite = icon;
                _valueLabel.gameObject.SetActive(true);
                if (hideFace) _valueLabel.text = "?";
                else _valueLabel.SetTextFormat("{0}", face.Value);
                _valueLabel.transform.DOKill(true);
                _valueLabel.transform.DOPunchScale(Vector3.one * 0.4f, 0.3f).SetLink(gameObject);
            }

            await UniTask.Delay(TimeSpan.FromSeconds(_holdSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);

            _root.SetActive(false);
            IsPlaying = false;
            UIEventBus.Publish(new RollAnimationFinishedEvent(face.SlotIndex, face.DefinitionId, face.Value, runningTotal));
        }

        // 보여 줄 결과 그림. 눈이 가려진 턴에는 나온 값과 상관없이 ? 주사위
        private bool TryGetFace(int value, bool hidden, out Sprite sprite)
        {
            if (hidden)
            {
                sprite = _hiddenFace;
                return sprite != null;
            }
            sprite = null;
            return _faces != null && _faces.TryGet(value, out sprite);
        }
    }
}
