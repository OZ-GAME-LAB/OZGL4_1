using UnityEngine;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// (선택) 단축키로 가리킬 때의 "들어 올리기"를 개별 버튼에서 조정한다. 붙이지 않아도 모든 버튼에 기본값이 적용된다.
    /// - Ignore: 이 버튼은 들어 올리지 않는다 (자체 연출이 있거나 레이아웃 그룹이 위치를 관리할 때)
    /// - Target: 버튼 대신 움직일 RectTransform (예: 버튼은 고정하고 안쪽 그림만 올리고 싶을 때)
    /// - LiftPixels: 0이면 기본값(4). 기준 해상도(640×360) 단위
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HotkeyLift : MonoBehaviour
    {
        [SerializeField] private bool _ignore;
        [SerializeField] private RectTransform _target;
        [SerializeField, Min(0f)] private float _liftPixels;

        public bool Ignore => _ignore;
        public RectTransform Target => _target;
        public float LiftPixels => _liftPixels;
    }
}
