using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 모션 클립이 없는 그림 캐릭터(슬라임 등)의 "동작별 그림". 프리팹 루트에 붙인다.
    /// CharacterMotion이 이걸 찾으면 공격을 "점프해서 덮치기"로 바꾼다:
    ///   올라갈 때 Jump 그림 → 내려올 때 Fall 그림 → 착지하면 원래 그림(Animator가 있으면 Animator로 복귀).
    /// Fall을 비우면 내려올 때도 Jump 그림을 쓴다.
    /// 작성자: RMS
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpriteMotionFrames : MonoBehaviour
    {
        [Tooltip("그림을 바꿀 Sprite Renderer (비우면 이 오브젝트나 자식에서 찾음)")]
        [SerializeField] private SpriteRenderer _renderer;
        [SerializeField] private Sprite _jump;
        [SerializeField] private Sprite _fall;

        public Sprite Jump => _jump;
        public Sprite Fall => _fall != null ? _fall : _jump;

        public SpriteRenderer Renderer
        {
            get
            {
                if (_renderer == null) _renderer = GetComponentInChildren<SpriteRenderer>(true);
                return _renderer;
            }
        }
    }
}
