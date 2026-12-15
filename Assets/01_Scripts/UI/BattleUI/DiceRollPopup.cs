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
    /// 실제 3D/스프라이트 연출은 UI·VFX 담당이 _diceImage 쪽을 바꿔 끼우면 된다.
    /// </summary>
    public sealed class DiceRollPopup : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private Image _diceImage;
        [SerializeField] private TMP_Text _valueLabel;
        [SerializeField] private DiceIconLibrary _icons;
        [SerializeField] private float _rollSeconds = 0.8f;
        [SerializeField] private float _holdSeconds = 0.4f;

        public bool IsPlaying { get; private set; }

        private void Awake() => _root.SetActive(false);

        private void OnEnable() => SystemEventBus.Subscribe<DiceRolledEvent>(OnDiceRolled);
        private void OnDisable() => SystemEventBus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);

        private void OnDiceRolled(in DiceRolledEvent e)
        {
            if (!e.IsPlayer) return;
            PlayAsync(e.Batch.R0, e.Batch.RunningTotal).Forget();
        }

        private async UniTaskVoid PlayAsync(DiceFaceResult face, int runningTotal)
        {
            var ct = this.GetCancellationTokenOnDestroy();
            IsPlaying = true;
            _root.SetActive(true);
            _valueLabel.text = "";
            _diceImage.sprite = _icons != null ? _icons.Get(face.DefinitionId) : null;

            Transform dice = _diceImage.transform;
            dice.DOKill(true);
            dice.localRotation = Quaternion.identity;
            dice.DORotate(new Vector3(0f, 0f, 360f * 3f), _rollSeconds, RotateMode.FastBeyond360)
                .SetEase(Ease.OutCubic).SetLink(gameObject);

            await UniTask.Delay(TimeSpan.FromSeconds(_rollSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);

            _valueLabel.SetTextFormat("{0}", face.Value);
            _valueLabel.transform.DOKill(true);
            _valueLabel.transform.DOPunchScale(Vector3.one * 0.4f, 0.3f).SetLink(gameObject);

            await UniTask.Delay(TimeSpan.FromSeconds(_holdSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);

            _root.SetActive(false);
            IsPlaying = false;
            UIEventBus.Publish(new RollAnimationFinishedEvent(face.SlotIndex, face.DefinitionId, face.Value, runningTotal));
        }
    }
}
