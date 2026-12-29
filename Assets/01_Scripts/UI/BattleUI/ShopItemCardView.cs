using System;
using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 상점 카드 한 장: 아이콘, 이름, 설명 한 줄, 가격, 등급 색, 품절 / 살 수 없음 표시.
    /// 클릭하면 ShopPopupView에 자기 번호를 알린다 (구매 판단과 처리는 ShopFlow).
    ///
    /// 설정
    ///  - 클릭은 이 카드의 Button이 받는다. 아이콘·글자·장식 그래픽은 Raycast Target을 끈다.
    ///  - 등급 테두리는 _frame 하나에 등급별 스프라이트를 바꿔 끼운다 (스프라이트가 없으면 색만 바꾼다).
    ///  - 설명 한 줄(_descLabel)은 주사위면 눈 구성, 유물이면 짧은 요약(전체 설명은 말풍선), 그 밖은 시트 설명. 비워 두면 자식 Desc_Text를 찾아 쓴다.
    ///  - 말풍선은 유물이거나 _showTooltip을 켰을 때만 뜬다 (그 밖은 설명이 목록에 바로 보여서 기본은 끔).
    /// </summary>
    public sealed class ShopItemCardView : MonoBehaviour
    {
        [SerializeField] private Button _button;

        [Header("등급 테두리 (0 = Common 흰색, 1 = Rare 파란색, 2 = Legend 노란색, 3 = Epic 마젠타)")]
        [SerializeField] private Image _frame;
        [Tooltip("등급별 테두리 스프라이트. 비어 있는 등급은 스프라이트를 바꾸지 않고 아래 색만 입힌다.")]
        [SerializeField] private Sprite[] _frameByGrade = new Sprite[4];
        [Tooltip("스프라이트가 없을 때 _frame에 입힐 등급 색 (UI 가이드 '등급' 색, 임시값).")]
        [SerializeField] private Color[] _gradeColors =
        {
            Color.white,
            new Color32(0x4F, 0xA3, 0xFF, 0xFF),
            new Color32(0xFF, 0xD2, 0x3F, 0xFF),
            new Color32(0xFF, 0x6F, 0xC8, 0xFF),   // Epic은 enum 순서상 맨 뒤
        };

        [Header("내용")]
        [SerializeField] private Image _icon;
        [SerializeField] private TMP_Text _nameLabel;
        [Tooltip("이름 아래 설명 한 줄 (주사위 = 눈 구성, 그 밖 = 시트 설명). 비우면 자식 중 Desc_Text를 찾아 쓴다.")]
        [SerializeField] private TMP_Text _descLabel;
        [Tooltip("켜면 이름 글자도 등급 색으로 칠한다.")]
        [SerializeField] private bool _tintNameByGrade = true;
        [SerializeField] private TMP_Text _priceLabel;
        [Tooltip("가격 뒤에 붙는 재화 이름. 재화 아이콘 이미지를 따로 두면 비워도 된다.")]
        [SerializeField] private string _currencySuffix = " Dopa";

        [Header("상태 표시 (선택 사항)")]
        [SerializeField] private GameObject _soldMark;   // "SOLD OUT"
        [SerializeField] private GameObject _dim;        // 품절 / 지금 효과 없음일 때 어둡게
        [Tooltip("Dopa가 모자랄 때 가격 글자 색.")]
        [SerializeField] private Color _notEnoughPriceColor = new Color32(0xE0, 0x4A, 0x4A, 0xFF);

        [Header("설명 말풍선 (선택 사항)")]
        [Tooltip("켜면 마우스를 올리거나 단축키로 고를 때 말풍선으로 전체 설명을 띄운다. 유물은 꺼도 항상 뜬다.")]
        [SerializeField] private bool _showTooltip;
        [Tooltip("이 카드에 붙은 TooltipTarget. 카드 자신에 TooltipTarget이 있으면 이 칸보다 그쪽을 쓴다 (다른 카드 것을 잘못 연결해도 안전).")]
        [SerializeField] private TooltipTarget _tooltip;

        private int _index;
        private Action<int> _onClick;
        private Color _priceColor = Color.white;   // 가격 글자의 원래 색 (Inspector에서 정한 색)
        private bool _priceColorSaved;
        private string _diceId;
        private string _rewardDesc;   // 주사위가 아닌 품목 설명 (시트 Reward.Desc)
        private DiceHero.GameSystem.Items.ItemDefinition _item;   // 유물 품목 (아니면 null)
        private Tween _punch;

        private void Awake()
        {
            if (_button != null) _button.onClick.AddListener(() => _onClick?.Invoke(_index));

            TooltipTarget own = GetComponent<TooltipTarget>();
            if (own != null) _tooltip = own;
            if (_tooltip != null) _tooltip.TextProvider = BuildTooltip;
        }

        public void Init(int index, Action<int> onClick)
        {
            _index = index;
            _onClick = onClick;
        }

        /// <summary>
        /// 품목을 그린다. state = ShopGenerator.CanBuy 결과
        /// (모두 눌림. SoldOut / NotUseful / Invalid는 어둡게 + 누르면 상점 주인이 이유를 말함).
        /// </summary>
        public void Bind(ShopItem item, Sprite icon, BuyResult state)
        {
            RewardData reward = item != null ? item.Reward : null;
            DiceData dice = item != null ? item.Dice : null;

            DiceHero.GameSystem.Items.ItemDefinition itemDef = item != null ? item.Item : null;   // 유물 품목은 실제 유물 이름 / 설명
            if (_nameLabel != null) _nameLabel.text = dice != null ? dice.name : itemDef != null ? itemDef.Name : reward != null ? reward.name : "?";
            if (_priceLabel != null)
            {
                // 상점을 처음 열 때는 Awake보다 Bind가 먼저 불린다 → 빨갛게 칠하기 전에 여기서 원래 색을 저장한다
                if (!_priceColorSaved) { _priceColor = _priceLabel.color; _priceColorSaved = true; }
                _priceLabel.SetTextFormat("{0}{1}", item != null ? item.Price : 0, _currencySuffix);
                _priceLabel.color = state == BuyResult.NotEnoughGold ? _notEnoughPriceColor : _priceColor;
            }
            _item = dice == null ? itemDef : null;
            _diceId = dice != null ? dice.id : null;
            _rewardDesc = dice != null ? null : itemDef != null ? itemDef.Desc : reward != null ? reward.desc : null;
            // Awake보다 Bind가 먼저 불릴 수 있어서 여기서 찾는다
            if (_descLabel == null)
            {
                Transform desc = transform.Find("Desc_Text");
                if (desc != null) _descLabel = desc.GetComponent<TMP_Text>();
            }
            if (_descLabel != null)
                _descLabel.text = dice != null ? DiceFacesText.Build(dice)
                    : OneLine(_item != null ? ItemInfoText.Short(_item) : _rewardDesc);   // 유물 설명은 길어서 한 줄에 안 들어간다

            if (_icon != null)
            {
                _icon.sprite = icon;
                _icon.enabled = icon != null;
            }

            int grade = item != null ? (int)item.Grade : 0;
            if (_frame != null)
            {
                Sprite s = _frameByGrade != null && grade < _frameByGrade.Length ? _frameByGrade[grade] : null;
                if (s != null) { _frame.sprite = s; _frame.color = Color.white; }
                else if (_gradeColors != null && _gradeColors.Length > 0) _frame.color = _gradeColors[Mathf.Min(grade, _gradeColors.Length - 1)];
            }

            if (_tintNameByGrade && _nameLabel != null && _gradeColors != null && _gradeColors.Length > 0)
                _nameLabel.color = _gradeColors[Mathf.Min(grade, _gradeColors.Length - 1)];

            bool sold = state == BuyResult.SoldOut;
            bool blocked = sold || state == BuyResult.NotUseful || state == BuyResult.Invalid;
            if (_soldMark != null) _soldMark.SetActive(sold);
            if (_dim != null) _dim.SetActive(blocked);
            // 살 수 없는 품목(품절·효과 없음·DP 부족)도 눌리게 둔다 → 누르면 상점 주인이 이유를 말한다.
            // 어둡게 보이는 건 _dim이 맡는다
            if (_button != null) _button.interactable = true;
        }

        /// <summary>버리기 팝업 중처럼 상점 전체를 잠글 때만 버튼을 끈다.</summary>
        public void SetLocked(bool locked, BuyResult state)
        {
            if (_button != null) _button.interactable = !locked;
        }

        // ================= 연출 (움직임은 ShopPopupView가 정하고, 카드는 자기 아이콘 강조만 맡는다) =================

        public RectTransform Rect => (RectTransform)transform;

        private CanvasGroup _fade;

        /// <summary>목록이 서서히 나타날 때 쓰는 투명도. 없으면 붙인다.</summary>
        public CanvasGroup Fade
        {
            get
            {
                if (_fade == null && !TryGetComponent(out _fade)) _fade = gameObject.AddComponent<CanvasGroup>();
                return _fade;
            }
        }

        /// <summary>구매했을 때 아이콘만 커졌다 돌아온다 (줄 전체를 키우면 프레임 밖으로 나간다).</summary>
        public void PlayPunch(float scale, float seconds)
        {
            StopPunch();
            if (_icon == null) return;
            _punch = _icon.transform.DOPunchScale(Vector3.one * scale, seconds)
                .SetUpdate(true)            // 배속과 상관없이 (다른 UI 연출과 같게)
                .SetLink(gameObject);
        }

        /// <summary>강조를 멈추고 아이콘 크기를 원래대로 (상점을 닫을 때·다시 등장할 때).</summary>
        public void StopPunch()
        {
            if (_punch != null && _punch.IsActive()) _punch.Kill();
            _punch = null;
            if (_icon != null) _icon.transform.localScale = Vector3.one;
        }

        /// <summary>시트 설명의 줄바꿈을 띄어쓰기로 바꿔 한 줄로 만든다.</summary>
        private static string OneLine(string text)
            => string.IsNullOrEmpty(text) ? "" : text.Replace("\r", "").Replace('\n', ' ').Trim();

        /// <summary>유물은 이름 + 전체 설명, 주사위는 눈 구성(보상 화면과 같은 문구), 그 밖의 품목은 시트 설명. 둘 다 없으면 말풍선을 띄우지 않는다.</summary>
        private string BuildTooltip()
        {
            if (_item != null) return ItemInfoText.Full(_item);
            if (!_showTooltip) return null;
            if (!string.IsNullOrEmpty(_diceId)) return DiceInfoText.Build(_diceId);
            return string.IsNullOrEmpty(_rewardDesc) ? null : _rewardDesc;
        }
    }
}
