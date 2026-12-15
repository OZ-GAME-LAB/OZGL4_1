using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 보상 카드 한 장. 카드 에셋의 프레임(01~08: 뒷면 → 앞면)을 순서대로 바꿔 끼워 뒤집는다.
    /// 그림 자체가 프레임마다 좁아지게 그려져 있어서 Scale을 건드리지 않는다 → 픽셀이 깨지지 않음.
    /// Animator를 쓰지 않는 이유: UI에 Animator를 붙이면 재생하지 않을 때도 Canvas를 매 프레임 다시 그린다.
    ///
    /// 버튼 설정: 이 카드의 Button은 Transition = None 으로 둔다 (뒤집는 동안 interactable=false라 회색으로 물드는 것 방지).
    /// 작성자: RMS
    /// </summary>
    public sealed class RewardCardView : MonoBehaviour
    {
        [Serializable]
        private struct FlipFrames
        {
            public Sprite[] frames;   // 01 ~ 08 순서 (마지막 장 = 앞면)
        }

        [SerializeField] private Button _button;
        [SerializeField] private Image _cardImage;

        [Tooltip("등급별 뒤집기 프레임. 0 = Common, 1 = Rare, 2 = Legend. 비어 있는 등급은 0번을 쓴다.")]
        [SerializeField] private FlipFrames[] _framesByGrade = new FlipFrames[3];
        [SerializeField, Min(1)] private int _framesPerSecond = 12;

        [Header("앞면 내용 (뒤집기가 끝나면 켜짐)")]
        [SerializeField] private GameObject _content;
        [SerializeField] private TMP_Text _nameLabel;
        [SerializeField] private Image _icon;
        [SerializeField] private TMP_Text _descLabel;

        [Header("상태 표시 (선택 사항)")]
        [SerializeField] private GameObject _selectedMark;
        [SerializeField] private GameObject _dim;

        private int _index;
        private Action<int> _onClick;
        private Sprite[] _frames;
        private bool _available = true;

        private void Awake() => _button.onClick.AddListener(() => _onClick?.Invoke(_index));

        public void Init(int index, Action<int> onClick)
        {
            _index = index;
            _onClick = onClick;
        }

        /// <param name="available">false면 고를 수 없는 카드 (이미 최대치 등). 뒤집힌 뒤 어둡게 표시된다.</param>
        public void Bind(RewardData reward, Sprite icon, bool available)
        {
            _nameLabel.text = reward != null ? reward.name : "?";
            _descLabel.text = reward != null ? reward.desc : "";
            if (_icon != null)
            {
                _icon.sprite = icon;
                _icon.enabled = icon != null;
            }

            _available = available;
            _frames = PickFrames(reward != null ? (int)reward.grade : 0);
            ShowBack();
        }

        /// <summary>뒷면 상태로 되돌린다 (내용 숨김, 클릭 불가).</summary>
        public void ShowBack()
        {
            if (_frames != null && _frames.Length > 0) _cardImage.sprite = _frames[0];
            _content.SetActive(false);
            if (_selectedMark != null) _selectedMark.SetActive(false);
            if (_dim != null) _dim.SetActive(false);
            _button.interactable = false;
        }

        /// <summary>뒷면 → 앞면. 배속(Time.timeScale)을 따른다.</summary>
        public async UniTask PlayFlipAsync(CancellationToken ct)
        {
            if (_frames != null && _frames.Length > 0)
            {
                TimeSpan step = TimeSpan.FromSeconds(1.0 / _framesPerSecond);
                for (int i = 0; i < _frames.Length; i++)
                {
                    _cardImage.sprite = _frames[i];
                    if (i < _frames.Length - 1) await UniTask.Delay(step, cancellationToken: ct);
                }
            }

            _content.SetActive(true);
            _button.interactable = _available;
            if (!_available) SetDimmed(true);
        }

        public void SetInteractable(bool value) => _button.interactable = value && _available;

        public void SetSelected(bool value)
        {
            if (_selectedMark != null) _selectedMark.SetActive(value);
        }

        public void SetDimmed(bool value)
        {
            if (_dim != null) _dim.SetActive(value || !_available);
        }

        private Sprite[] PickFrames(int grade)
        {
            if (_framesByGrade == null || _framesByGrade.Length == 0) return null;
            if (grade >= 0 && grade < _framesByGrade.Length)
            {
                Sprite[] f = _framesByGrade[grade].frames;
                if (f != null && f.Length > 0) return f;
            }
            return _framesByGrade[0].frames;
        }
    }
}