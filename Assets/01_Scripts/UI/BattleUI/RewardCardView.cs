// Assets/01_Scripts/UI/BattleUI/RewardCardView.cs
using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.GameSystem.Items;
using DiceHero.UI.Common;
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
    /// 설정
    ///  - 이 카드의 Button은 Transition = None (뒤집는 동안 interactable=false라 회색으로 물드는 것 방지).
    ///  - Content / Selected_Mark / Dim 하위 그래픽은 Raycast Target 끔. 클릭은 Card_Image가 받는다.
    ///  - 주사위 보상의 눈 구성은 카드에 적지 않고 TooltipTarget(같은 오브젝트)으로 보여 준다 (L4 TooltipView 필요).
    ///  - 유물 보상은 카드에 두 줄 요약만 적고, 전체 설명은 말풍선으로 보여 준다 (문구는 ItemInfoText).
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
        [Tooltip("Card_Image보다 뒤(위쪽 형제)에 두는 창 배경. Deck D·F 앞면은 그림 창이 뚫려 있어서 뒤를 채워야 한다. 뒤집는 동안에는 꺼 둔다.")]
        [SerializeField] private GameObject _windowBg;
        [SerializeField] private GameObject _content;
        [SerializeField] private TMP_Text _nameLabel;
        [SerializeField] private Image _icon;
        [Tooltip("유물 보상일 때만 쓰는 아이콘 크기(px, 640×360 기준). 유물 그림은 23×23 칸을 거의 꽉 채워서 물약·주사위보다 작게 띄운다. 23의 배수(46 / 69 / 92)로 두면 도트 크기가 고르다. 0이면 원래 크기.")]
        [SerializeField, Min(0)] private int _itemIconSize = 69;
        [SerializeField] private TMP_Text _descLabel;

        [Header("등급 색 (선택 사항)")]
        [Tooltip("등급 색을 입힐 그래픽. 지금은 Name_Text. 비워 두면 색을 바꾸지 않는다.")]
        [SerializeField] private Graphic _gradeTint;
        [Tooltip("0 = Common(흰색), 1 = Rare(파란색), 2 = Legend(노란색). UI 가이드 '등급' 색.")]
        [SerializeField] private Color[] _gradeColors =
        {
            Color.white,
            new Color32(0x4F, 0xA3, 0xFF, 0xFF),   // 임시: 블랙잭 파랑과 다른 톤으로 확정 필요
            new Color32(0xFF, 0xD2, 0x3F, 0xFF),   // 임시
        };

        [Header("상태 표시 (선택 사항)")]
        [SerializeField] private GameObject _selectedMark;
        [SerializeField] private GameObject _dim;
        [Tooltip("고른 카드를 위로 올리는 거리(px, 640×360 기준). 정수로 둔다. 0이면 움직이지 않는다.")]
        [SerializeField] private int _selectLift = 8;

        [Header("주사위 / 유물 설명 말풍선 (선택 사항)")]
        [SerializeField] private TooltipTarget _tooltip;

        private int _index;
        private Action<int> _onClick;
        private Sprite[] _frames;
        private bool _available = true;
        private bool _revealed;
        private string _diceId;
        private ItemDefinition _item;   // 유물 보상이면 그 유물, 아니면 null

        private RectTransform _rect;
        private Vector2 _basePos;
        private Vector2 _iconBaseSize;   // 프리팹에 정해 둔 아이콘 크기 (물약·주사위용)

        private void Awake()
        {
            _rect = (RectTransform)transform;
            _basePos = _rect.anchoredPosition;
            _button.onClick.AddListener(() => _onClick?.Invoke(_index));
            if (_tooltip != null) _tooltip.TextProvider = BuildTooltip;   // 한 번만 연결 (Bind마다 할당하지 않음)
        }

        public void Init(int index, Action<int> onClick)
        {
            _index = index;
            _onClick = onClick;
        }

        /// <param name="available">false면 고를 수 없는 카드 (이미 최대치 등). 뒤집힌 뒤 어둡게 표시된다.</param>
        public void Bind(RewardOffer offer, Sprite icon, bool available)
        {
            RewardData reward = offer != null ? offer.Reward : null;
            DiceData dice = offer != null ? offer.Dice : null;

            // 주사위 보상은 실제로 받을 주사위 이름을 보여 준다
            ItemDefinition item = offer != null ? offer.Item : null;   // 유물 보상은 실제로 받을 유물 이름 / 설명
            _nameLabel.text = dice != null ? dice.name : item != null ? item.Name : reward != null ? reward.name : "?";
            _descLabel.text = item != null ? ItemInfoText.Short(item) : reward != null ? reward.desc : "";
            _diceId = dice != null ? offer.diceId : null;
            _item = item;

            if (_icon != null)
            {
                _icon.sprite = icon;
                _icon.enabled = icon != null;

                // 카드를 다시 쓰므로 유물이 아니면 원래 크기로 되돌린다
                if (_iconBaseSize == Vector2.zero) _iconBaseSize = _icon.rectTransform.sizeDelta;
                _icon.rectTransform.sizeDelta = item != null && _itemIconSize > 0
                    ? new Vector2(_itemIconSize, _itemIconSize)
                    : _iconBaseSize;
            }

            int grade = reward != null ? (int)reward.grade : 0;
            if (_gradeTint != null && _gradeColors != null && _gradeColors.Length > 0)
                _gradeTint.color = _gradeColors[Mathf.Clamp(grade, 0, _gradeColors.Length - 1)];

            _available = available;
            _frames = PickFrames(grade);
            ShowBack();
        }

        /// <summary>뒷면 상태로 되돌린다 (내용 숨김, 클릭 불가).</summary>
        public void ShowBack()
        {
            _revealed = false;
            if (_frames != null && _frames.Length > 0) _cardImage.sprite = _frames[0];
            _content.SetActive(false);
            if (_windowBg != null) _windowBg.SetActive(false);
            SetSelected(false);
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

            _revealed = true;
            if (_windowBg != null) _windowBg.SetActive(true);
            _content.SetActive(true);
            _button.interactable = _available;
            if (!_available) SetDimmed(true);
        }

        public void SetInteractable(bool value) => _button.interactable = value && _available && _revealed;

        public void SetSelected(bool value)
        {
            if (_selectedMark != null) _selectedMark.SetActive(value);
            if (_rect != null && _selectLift != 0)
                _rect.anchoredPosition = value ? _basePos + new Vector2(0f, _selectLift) : _basePos;
        }

        public void SetDimmed(bool value)
        {
            if (_dim != null) _dim.SetActive(value || !_available);
        }

        /// <summary>설명 칸에 안내 문구를 대신 보여 준다 (다음 Bind 때 원래 설명으로 돌아간다).</summary>
        public void ShowNotice(string text) => _descLabel.text = text;

        // 마우스를 올렸을 때만 호출된다. 앞면이 보이는 주사위 / 유물 보상일 때만 말풍선을 띄운다.
        private string BuildTooltip()
        {
            if (!_revealed) return null;
            if (!string.IsNullOrEmpty(_diceId)) return DiceInfoText.Build(_diceId);
            return _item != null ? ItemInfoText.Full(_item) : null;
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