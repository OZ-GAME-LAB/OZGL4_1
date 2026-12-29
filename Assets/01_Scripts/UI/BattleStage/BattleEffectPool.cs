using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Pool;

namespace DiceHero.UI.Battle
{
    /// <summary>전투 이펙트 종류. Hit은 맞은 쪽, Blackjack은 때린 쪽 기준 이름.</summary>
    public enum BattleEffectKind : byte
    {
        EnemyHit = 0,          // 몬스터가 맞음
        PlayerHit = 1,         // 플레이어가 맞음
        PlayerBlackjack = 2,   // 플레이어의 블랙잭 공격 (몬스터 위에)
        EnemyBlackjack = 3,    // 몬스터의 블랙잭 공격 (플레이어 위에)
        CounterReflect = 4,    // 카운터 반사 (반사 피해를 받은 쪽 위에)
        Heal = 5,              // 회복한 쪽 위에
        Miss = 6,              // 아무 일도 못 한 쪽 위에 (카운터 빗나감, 피해 0 공격, 둘 다 버스트)
        BlackjackHeal = 7,     // 블랙잭으로 회복한 쪽 위에 (양쪽 공통)
        LoopHeal = 8,          // 루프를 넘긴 뒤 플레이어가 회복할 때
    }

    /// <summary>
    /// 전투 이펙트 풀 (월드 공간). BattleStage가 맞는 순간·회복 순간에 Play를 부르면 그 자리에 한 번 재생하고 되돌려 놓는다.
    ///  - 이펙트 프리팹(Super Pixel Impact FX Pack 2)은 SpriteRenderer + Animator이고 클립이 반복 재생(Loop)이라,
    ///    클립 길이만큼 지나면 꺼서 한 번만 보이게 한다. 에셋 원본은 고치지 않는다.
    ///  - 크기: 에셋이 PPU 16이라 그대로 쓰면 너무 크다. 배율 0.16 = 화면 1픽셀, 0.32 = 2픽셀, 0.48 = 3픽셀 (0.16 단위가 깔끔)
    ///  - 시간은 게임 속도를 따른다 (캐릭터 동작과 같음).
    /// BattleStage 프리팹 맨 위 오브젝트에 같이 붙인다.
    /// 작성자: RMS
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleEffectPool : MonoBehaviour
    {
        [Serializable]
        public sealed class Slot
        {
            [Tooltip("비워 두면 이 이펙트는 안 나온다")]
            public GameObject prefab;
            [Tooltip("0.16 = 화면 1픽셀, 0.32 = 2픽셀, 0.48 = 3픽셀")]
            [Min(0.01f)] public float scale = 0.32f;
            [Tooltip("캐릭터 가운데에서 얼마나 옮길지 (월드 단위)")]
            public Vector2 offset;
        }

        // 켜고 끄며 돌려 쓰는 이펙트 하나
        private sealed class Instance
        {
            public GameObject Go;
            public Animator Anim;
            public float Seconds;
            public TweenCallback Release;   // 재생할 때마다 새로 만들지 않도록 저장
        }

        [Header("피격")]
        [SerializeField] private Slot _enemyHit = new Slot();
        [SerializeField] private Slot _playerHit = new Slot();

        [Header("블랙잭 공격 (때린 쪽 기준)")]
        [SerializeField] private Slot _playerBlackjack = new Slot();
        [SerializeField] private Slot _enemyBlackjack = new Slot();

        [Header("카운터 반사 / 회복")]
        [SerializeField] private Slot _counterReflect = new Slot();
        [SerializeField] private Slot _heal = new Slot();
        [Tooltip("블랙잭을 맞추고 회복했을 때 (양쪽 공통)")]
        [SerializeField] private Slot _blackjackHeal = new Slot();
        [Tooltip("루프를 클리어하고 체력을 회복할 때 (플레이어)")]
        [SerializeField] private Slot _loopHeal = new Slot { scale = 0.48f };

        [Header("빗나감 (아무 일도 없음)")]
        [SerializeField] private Slot _miss = new Slot();

        [Header("그리기 순서")]
        [Tooltip("캐릭터(몬스터 10, 플레이어 11)보다 크게")]
        [SerializeField] private int _sortingOrder = 20;

        private const float FallbackSeconds = 0.5f;     // 클립을 못 찾았을 때
        private const float LoopGuardSeconds = 0.03f;   // 반복 재생의 첫 그림이 다시 보이기 전에 끈다 (한 그림은 약 0.067초)

        private Slot[] _slots;                    // 순서 = BattleEffectKind
        private ObjectPool<Instance>[] _pools;

        private void Awake()
        {
            _slots = new[] { _enemyHit, _playerHit, _playerBlackjack, _enemyBlackjack, _counterReflect, _heal, _miss, _blackjackHeal, _loopHeal };
            _pools = new ObjectPool<Instance>[_slots.Length];
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].prefab == null) continue;
                _pools[i] = CreatePool(_slots[i].prefab);
                _pools[i].Release(_pools[i].Get());   // 하나씩 미리 만들어 첫 타격 때 끊기지 않게
            }
        }

        private void OnDestroy()
        {
            if (_pools == null) return;
            for (int i = 0; i < _pools.Length; i++) _pools[i]?.Dispose();
        }

        /// <summary>이펙트를 한 번 재생한다. center = 캐릭터 가운데 (월드 좌표).</summary>
        public void Play(BattleEffectKind kind, Vector3 center)
        {
            int i = (int)kind;
            if (_pools == null || i >= _pools.Length || _pools[i] == null) return;

            Slot slot = _slots[i];
            Instance fx = _pools[i].Get();
            Transform t = fx.Go.transform;
            t.position = new Vector3(center.x + slot.offset.x, center.y + slot.offset.y, 0f);
            t.localScale = new Vector3(slot.scale, slot.scale, 1f);

            // 꺼졌다 켜진 Animator는 처음부터 시작한다. 지난번 마지막 그림이 잠깐 보이지 않게 첫 그림을 바로 그린다
            if (fx.Anim != null) fx.Anim.Update(0f);

            DOVirtual.DelayedCall(fx.Seconds, fx.Release, false).SetLink(gameObject);
        }

        // ================= 풀 =================

        private ObjectPool<Instance> CreatePool(GameObject prefab)
        {
            ObjectPool<Instance> pool = null;
            pool = new ObjectPool<Instance>(
                createFunc: () =>
                {
                    Instance fx = CreateInstance(prefab);
                    fx.Release = () => pool.Release(fx);
                    return fx;
                },
                actionOnGet: fx => fx.Go.SetActive(true),
                actionOnRelease: fx => fx.Go.SetActive(false),
                actionOnDestroy: fx => { if (fx.Go != null) Destroy(fx.Go); },
                collectionCheck: true,
                defaultCapacity: 2,
                maxSize: 8);
            return pool;
        }

        private Instance CreateInstance(GameObject prefab)
        {
            GameObject go = Instantiate(prefab, transform);
            SpriteRenderer[] renderers = go.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++) renderers[i].sortingOrder = _sortingOrder;

            Animator anim = go.GetComponentInChildren<Animator>(true);
            return new Instance { Go = go, Anim = anim, Seconds = ClipSeconds(anim) };
        }

        private static float ClipSeconds(Animator anim)
        {
            if (anim == null || anim.runtimeAnimatorController == null) return FallbackSeconds;
            AnimationClip[] clips = anim.runtimeAnimatorController.animationClips;
            if (clips.Length == 0 || clips[0] == null) return FallbackSeconds;
            return Mathf.Max(0.05f, clips[0].length - LoopGuardSeconds);
        }
    }
}
