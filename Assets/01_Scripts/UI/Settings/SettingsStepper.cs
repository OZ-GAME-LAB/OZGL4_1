using System;
using DiceHero.GameSystem.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Settings
{
    /// <summary>
    /// 설정창의 "&lt; 값 &gt;" 한 줄. 줄 전체가 하나의 선택 대상이라 키보드 위아래로 줄을 옮기고 좌우로 값을 바꾼다.
    /// 마우스는 양옆 화살표 버튼을 누른다. 값이 바뀌면 Changed(새 인덱스)를 내보낸다.
    /// 선택지가 2개(켜짐 / 꺼짐)면 끝에서 반대쪽으로 넘어가고, 그 외에는 끝에서 멈춘다.
    /// </summary>
    public sealed class SettingsStepper : Selectable
    {
        [SerializeField] private TMP_Text _valueText;
        [SerializeField] private Button _prevButton;
        [SerializeField] private Button _nextButton;

        private string[] _labels = Array.Empty<string>();
        private Func<int, bool> _canSelect;
        private int _index;
        private string _disabledLabel;

        /// <summary>사용자가 값을 바꿨을 때 (코드로 SetIndex 할 때는 나가지 않는다).</summary>
        public event Action<int> Changed;

        public int Index => _index;

        protected override void Awake()
        {
            base.Awake();
            if (!Application.isPlaying) return;
            if (_prevButton != null) _prevButton.onClick.AddListener(StepPrev);
            if (_nextButton != null) _nextButton.onClick.AddListener(StepNext);
        }

        protected override void OnDestroy()
        {
            if (_prevButton != null) _prevButton.onClick.RemoveListener(StepPrev);
            if (_nextButton != null) _nextButton.onClick.RemoveListener(StepNext);
            base.OnDestroy();
        }

        /// <summary>선택지와 현재 값. canSelect를 주면 false인 칸은 건너뛴다 (예: 모니터보다 큰 해상도).</summary>
        public void Setup(string[] labels, int index, Func<int, bool> canSelect = null)
        {
            _labels = labels ?? Array.Empty<string>();
            _canSelect = canSelect;
            SetIndex(index);
        }

        public void SetIndex(int index)
        {
            _index = Mathf.Clamp(index, 0, Mathf.Max(0, _labels.Length - 1));
            Refresh();
        }

        /// <summary>조작을 막고 값 대신 안내 문구를 보인다 (예: 전체화면일 때 해상도). null이면 원래 값.</summary>
        public void SetLocked(bool locked, string lockedLabel = null)
        {
            interactable = !locked;
            _disabledLabel = locked ? lockedLabel : null;
            Refresh();
        }

        private void StepPrev() => Step(-1);
        private void StepNext() => Step(1);

        private void Step(int dir)
        {
            if (!IsInteractable()) return;

            int i = FindNext(dir);
            if (i < 0) return;

            _index = i;
            Refresh();
            Changed?.Invoke(_index);
        }

        /// <summary>dir 방향으로 고를 수 있는 다음 칸. 없으면 -1 (끝이거나, 남은 칸이 모두 고를 수 없음).</summary>
        private int FindNext(int dir)
        {
            if (_labels.Length == 0) return -1;

            bool wrap = _labels.Length == 2;
            int i = _index;
            for (int n = 0; n < _labels.Length; n++)
            {
                i += dir;
                if (i < 0 || i >= _labels.Length)
                {
                    if (!wrap) return -1;   // 끝에서 멈춤
                    i = (i + _labels.Length) % _labels.Length;
                }
                if (i == _index) return -1;
                if (_canSelect == null || _canSelect(i)) return i;
            }
            return -1;
        }

        // 더 갈 수 없는 쪽 화살표는 끈다 (버튼의 Disabled Color로 회색이 된다)
        private void UpdateArrows()
        {
            if (!Application.isPlaying) return;   // 에디터에서 프리팹을 건드리지 않게
            bool on = IsInteractable();
            if (_prevButton != null) _prevButton.interactable = on && FindNext(-1) >= 0;
            if (_nextButton != null) _nextButton.interactable = on && FindNext(1) >= 0;
        }

        public override void OnMove(AxisEventData eventData)
        {
            if (IsInteractable() && (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right))
            {
                int before = _index;
                Step(eventData.moveDir == MoveDirection.Left ? -1 : 1);
                if (_index != before) AudioPlayer.PlayClick(SfxId.Click);   // 마우스는 화살표 버튼이 클릭음을 낸다
                eventData.Use();
                return;
            }
            base.OnMove(eventData);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            UpdateArrows();
        }

        private void Refresh()
        {
            UpdateArrows();
            if (_valueText == null) return;
            if (_disabledLabel != null) { _valueText.text = _disabledLabel; return; }
            _valueText.text = _labels.Length > 0 ? _labels[_index] : string.Empty;
        }
    }
}
