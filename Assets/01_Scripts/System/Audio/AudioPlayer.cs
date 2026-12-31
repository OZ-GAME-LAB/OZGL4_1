using System.Collections.Generic;
using Core;
using DiceHero.GameSystem.Settings;
using UnityEngine;

namespace DiceHero.GameSystem.Audio
{
    /// <summary>
    /// 효과음·배경음 재생 담당. 게임이 시작될 때 스스로 만들어지므로 씬에 놓을 필요가 없다 (HotkeyManager와 같은 방식).
    ///
    ///   AudioPlayer.Play(SfxId.ShopBuy);
    ///   AudioPlayer.PlayBgm(BgmId.Battle);
    ///
    /// 파일과 크기는 AudioTable 에셋에서 정한다. 표나 파일이 없으면 오류 없이 무음.
    /// 소리를 부르는 쪽: ButtonSfxBinder(모든 버튼), AudioEventBinder(게임 이벤트), TitleAudioWatcher(타이틀·인트로).
    /// 설정창 음량(GameSettings)을 직접 곱하므로 AudioMixer가 필요 없다.
    /// 나중에 믹서를 쓰게 되면 AudioMixerApplier와 두 번 곱해지지 않게 여기의 GetEffectiveVolume을 뺀다.
    /// </summary>
    public sealed class AudioPlayer : MonoBehaviour
    {
        private const int SfxSourceCount = 12;   // 동시에 낼 수 있는 효과음 수

        private sealed class BgmChannel
        {
            public AudioSource Source;
            public AudioTable.BgmEntry Entry;
            public float Fade;   // 0~1
        }

        private static AudioPlayer _instance;

        private AudioTable _table;
        private AudioSource[] _sources;
        private float[] _startedAt;
        private readonly Dictionary<SfxId, float> _lastPlayed = new Dictionary<SfxId, float>();
        private SfxId _pendingClick = SfxId.None;
        private int _resultFrame = -1;   // 구매·거절 같은 결과 소리가 마지막으로 난 프레임

        private readonly BgmChannel[] _bgm = new BgmChannel[2];
        private BgmChannel _activeBgm;   // null = 무음이거나 무음으로 넘어가는 중
        private BgmId _currentBgm = BgmId.None;

        public static BgmId CurrentBgm => _instance != null ? _instance._currentBgm : BgmId.None;
        internal static AudioTable Table => _instance != null ? _instance._table : null;

        // ───────────────────────── 생성 ─────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null) return;
            var table = Resources.Load<AudioTable>(AudioTable.ResourceName);
            if (table == null)
            {
                Utils.LogWarning("[Audio] 사운드 표가 없어 소리를 내지 않습니다. Tools → Audio → 사운드 표 만들기·갱신을 실행하세요.");
                return;
            }
            var go = new GameObject("[AudioPlayer]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<AudioPlayer>();
            _instance.Init(table);
            go.AddComponent<AudioEventBinder>();
            go.AddComponent<ButtonSfxBinder>();
            go.AddComponent<TitleAudioWatcher>();
        }

        private void Init(AudioTable table)
        {
            _table = table;
            _sources = new AudioSource[SfxSourceCount];
            _startedAt = new float[SfxSourceCount];
            for (int i = 0; i < _sources.Length; i++) _sources[i] = CreateSource();
            for (int i = 0; i < _bgm.Length; i++) _bgm[i] = new BgmChannel { Source = CreateSource() };

            // 첫 재생 때 늦지 않게 효과음을 미리 읽어 둔다
            foreach (AudioTable.SfxEntry entry in table.sfx)
            {
                if (entry.clips == null) continue;
                foreach (AudioClip clip in entry.clips)
                    if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            }
        }

        private AudioSource CreateSource()
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;   // 2D
            return source;
        }

        // ───────────────────────── 효과음 ─────────────────────────

        public static void Play(SfxId id)
        {
            if (_instance == null || id == SfxId.None) return;
            // 바로 나는 소리만 "결과 소리"로 친다 (늦게 나는 소리 때문에 클릭음이 빠지면 누른 느낌이 없다)
            if (_instance.PlaySfx(id, out bool immediate) && immediate) _instance._resultFrame = Time.frameCount;
        }

        /// <summary>마우스 올림처럼 클릭음 생략과 상관없는 소리.</summary>
        internal static void PlayHover(SfxId id)
        {
            if (_instance != null && id != SfxId.None) _instance.PlaySfx(id, out _);
        }

        /// <summary>
        /// 버튼 클릭음. 같은 프레임에 구매·거절·팝업 같은 결과 소리가 나면 생략한다 (두 소리가 겹치지 않게).
        /// 버튼 처리 순서와 상관없도록 프레임 끝(LateUpdate)에서 정한다.
        /// </summary>
        internal static void PlayClick(SfxId id)
        {
            if (_instance != null && id != SfxId.None) _instance._pendingClick = id;
        }

        private bool PlaySfx(SfxId id, out bool immediate)
        {
            immediate = false;
            AudioTable.SfxEntry entry = _table.Find(id);
            if (entry == null || entry.clips == null || entry.clips.Length == 0) return false;
            AudioClip clip = entry.clips[Random.Range(0, entry.clips.Length)];
            if (clip == null) return false;
            immediate = entry.delay <= 0f;

            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(id, out float last) && now - last < entry.minInterval) return true;   // 방금 났으니 낸 것으로 친다
            _lastPlayed[id] = now;

            AudioSource source = NextSource(now);
            source.clip = clip;
            source.volume = Mathf.Clamp01(entry.volume * _table.sfxBoost) * GameSettings.GetEffectiveVolume(AudioChannel.Vfx);
            source.pitch = (entry.pitch > 0f ? entry.pitch : 1f) + Random.Range(-entry.pitchRandom, entry.pitchRandom);
            if (entry.delay > 0f) source.PlayDelayed(entry.delay);
            else source.Play();
            return true;
        }

        /// <summary>쉬고 있는 재생기. 모두 쓰는 중이면 가장 오래된 소리를 끊고 쓴다.</summary>
        private AudioSource NextSource(float now)
        {
            int pick = 0;
            for (int i = 0; i < _sources.Length; i++)
            {
                if (!_sources[i].isPlaying) { pick = i; break; }
                if (_startedAt[i] < _startedAt[pick]) pick = i;
            }
            _startedAt[pick] = now;
            _sources[pick].Stop();
            return _sources[pick];
        }

        private void LateUpdate()
        {
            if (_pendingClick == SfxId.None) return;
            if (_resultFrame != Time.frameCount) PlaySfx(_pendingClick, out _);
            _pendingClick = SfxId.None;
        }

        // ───────────────────────── 배경음 ─────────────────────────

        /// <summary>배경음을 바꾼다. 같은 파일이면 끊지 않고 이어 간다. None이거나 파일이 없으면 서서히 끈다.</summary>
        public static void PlayBgm(BgmId id)
        {
            if (_instance != null) _instance.SwitchBgm(id);
        }

        private void SwitchBgm(BgmId id)
        {
            _currentBgm = id;
            AudioTable.BgmEntry entry = _table.Resolve(id);
            if (entry == null) { _activeBgm = null; return; }   // Update가 서서히 끈다

            // 이미 나오는 중(서서히 꺼지는 중 포함)인 같은 파일이면 그대로 이어서
            foreach (BgmChannel channel in _bgm)
            {
                if (channel.Source.clip != entry.clip || !channel.Source.isPlaying) continue;
                channel.Entry = entry;
                channel.Source.loop = entry.loop;
                _activeBgm = channel;
                return;
            }

            // 더 작게 들리는 쪽을 새 음악에 쓴다 (한 프레임에 두 번 바뀌어도 나오던 음악이 뚝 끊기지 않게)
            BgmChannel next = _bgm[0].Fade <= _bgm[1].Fade ? _bgm[0] : _bgm[1];
            next.Source.Stop();
            next.Entry = entry;
            next.Fade = 0f;
            next.Source.clip = entry.clip;
            next.Source.loop = entry.loop;
            next.Source.volume = 0f;
            next.Source.Play();
            _activeBgm = next;
        }

        private void Update()
        {
            float step = _table.bgmFadeSeconds > 0f
                ? Mathf.Min(Time.unscaledDeltaTime, 0.1f) / _table.bgmFadeSeconds   // 씬 로드 직후 한 번에 커지지 않게
                : 1f;
            float master = GameSettings.GetEffectiveVolume(AudioChannel.Bgm);   // 설정 음량이 바뀌면 바로 반영
            foreach (BgmChannel channel in _bgm)
            {
                if (channel.Entry == null) continue;
                channel.Fade = Mathf.MoveTowards(channel.Fade, channel == _activeBgm ? 1f : 0f, step);
                channel.Source.volume = channel.Fade * Mathf.Clamp01(channel.Entry.volume * _table.bgmBoost) * master;
                if (channel != _activeBgm && channel.Fade <= 0f)
                {
                    channel.Source.Stop();
                    channel.Source.clip = null;
                    channel.Entry = null;
                }
            }
        }
    }
}
