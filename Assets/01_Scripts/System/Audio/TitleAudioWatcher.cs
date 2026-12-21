using System.Collections.Generic;
using DiceHero.GameSystem.Intro;
using DiceHero.UI.Title;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Audio
{
    /// <summary>
    /// 타이틀·인트로 소리. 이 화면들은 연출 시점을 알리는 이벤트가 없어서 화면 상태를 보고 소리를 낸다 (화면 스크립트 수정 없음).
    ///  - 씬 이름이 아니라 TitleScreen이 있는지로 타이틀을 알아본다 → 타이틀을 다른 씬으로 옮겨도 그대로 동작
    ///  - 버튼 등장: TitleIntroAnimator가 투명(CanvasGroup 0)으로 둔 버튼이 보이기 시작하는 순간
    ///  - 인트로 글자: 화면에 보이는 글자 수(maxVisibleCharacters)가 늘어날 때
    /// </summary>
    public sealed class TitleAudioWatcher : MonoBehaviour
    {
        private const int AllCharacters = 99999;   // TMP maxVisibleCharacters 기본값 (타자 연출을 쓰지 않는 글)

        private readonly List<CanvasGroup> _hiddenButtons = new List<CanvasGroup>();
        private IntroPlayer _intro;
        private TMP_Text[] _texts;
        private TMP_Text _typing;
        private int _lastVisible;
        private int _nextSfxAt;
        private bool _introPlaying;

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        // 첫 씬은 sceneLoaded가 오지 않는다. 게임 흐름의 Start보다 먼저 끝나야 노드 음악을 끄지 않으므로 Awake에서 한다
        private void Awake() => Setup(SceneManager.GetActiveScene());

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single) Setup(scene);
        }

        private void Setup(Scene scene)
        {
            _hiddenButtons.Clear();
            _intro = null;
            _texts = null;
            _typing = null;
            _introPlaying = false;

            GameObject[] roots = scene.GetRootGameObjects();
            TitleScreen title = Find<TitleScreen>(roots, false);
            // 게임 씬 음악은 노드에 들어갈 때 AudioEventBinder가 정한다
            AudioPlayer.PlayBgm(title != null ? BgmId.Title : BgmId.None);
            if (title == null) return;

            _intro = Find<IntroPlayer>(roots, true);
            if (Find<TitleIntroAnimator>(roots, false) == null) return;

            AudioPlayer.Play(SfxId.TitleLogo);
            foreach (GameObject root in roots)
                foreach (Button button in root.GetComponentsInChildren<Button>(false))
                    if (button.TryGetComponent(out CanvasGroup group) && group.alpha <= 0f) _hiddenButtons.Add(group);
        }

        private static T Find<T>(GameObject[] roots, bool includeInactive) where T : Component
        {
            foreach (GameObject root in roots)
            {
                T found = root.GetComponentInChildren<T>(includeInactive);
                if (found != null) return found;
            }
            return null;
        }

        private void Update()
        {
            for (int i = _hiddenButtons.Count - 1; i >= 0; i--)
            {
                CanvasGroup group = _hiddenButtons[i];
                if (group != null && group.alpha <= 0f) continue;
                _hiddenButtons.RemoveAt(i);
                if (group != null) AudioPlayer.Play(SfxId.TitleButton);
            }
            UpdateIntro();
        }

        private void UpdateIntro()
        {
            bool playing = _intro != null && _intro.IsPlaying;
            if (playing != _introPlaying)
            {
                _introPlaying = playing;
                _typing = null;
                // 인트로가 끝나면 바로 게임 씬으로 넘어가며 음악이 바뀐다 (끝난 뒤에는 그대로 둔다)
                if (playing)
                {
                    AudioPlayer.PlayBgm(BgmId.Intro);
                    _texts = null;
                }
            }
            if (!playing) return;

            if (_typing == null)
            {
                FindTypingText();
                if (_typing == null) return;
            }

            int visible = _typing.maxVisibleCharacters;
            if (visible < _lastVisible) _nextSfxAt = 1;   // 다음 문장이 시작됨
            int every = AudioPlayer.Table.introCharsPerSfx;
            if (every > 0 && visible > _lastVisible && visible >= _nextSfxAt)
            {
                AudioPlayer.Play(SfxId.IntroType);
                _nextSfxAt = visible + every;
            }
            _lastVisible = visible;
        }

        /// <summary>인트로 글: 켜져 있으면서 보이는 글자 수를 조절하고 있는 텍스트.</summary>
        private void FindTypingText()
        {
            if (_texts == null)
            {
                var list = new List<TMP_Text>();
                foreach (GameObject root in _intro.gameObject.scene.GetRootGameObjects())
                    list.AddRange(root.GetComponentsInChildren<TMP_Text>(true));
                _texts = list.ToArray();
            }
            foreach (TMP_Text text in _texts)
            {
                if (text == null || !text.isActiveAndEnabled || text.maxVisibleCharacters >= AllCharacters) continue;
                _typing = text;
                _lastVisible = 0;
                _nextSfxAt = 1;
                return;
            }
        }
    }
}
