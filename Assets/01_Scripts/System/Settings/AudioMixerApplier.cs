using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using UnityEngine;
using UnityEngine.Audio;

namespace DiceHero.GameSystem.Settings
{
    /// <summary>
    /// 선택 사항: AudioMixer를 쓰는 경우 볼륨 설정을 믹서에 반영한다 (0~1 → dB).
    /// 믹서에 Master 그룹 아래 BGM / VFX 그룹을 두고, 각 그룹의 Volume을 Expose해서 아래 이름과 맞춘다.
    /// 마스터는 Master 그룹에서 이미 BGM / VFX에 곱해지므로 각 채널은 자기 값만 넣는다.
    /// </summary>
    public sealed class AudioMixerApplier : MonoBehaviour
    {
        [SerializeField] private AudioMixer _mixer;
        [SerializeField] private string _masterParam = "MasterVolume";
        [SerializeField] private string _bgmParam = "BgmVolume";
        [SerializeField] private string _vfxParam = "VfxVolume";

        private void Start()
        {
            Apply(AudioChannel.Master, GameSettings.GetVolume(AudioChannel.Master));
            Apply(AudioChannel.Bgm, GameSettings.GetVolume(AudioChannel.Bgm));
            Apply(AudioChannel.Vfx, GameSettings.GetVolume(AudioChannel.Vfx));
        }

        private void OnEnable() => SystemEventBus.Subscribe<VolumeChangedEvent>(OnVolumeChanged);
        private void OnDisable() => SystemEventBus.Unsubscribe<VolumeChangedEvent>(OnVolumeChanged);

        private void OnVolumeChanged(in VolumeChangedEvent e) => Apply(e.Channel, e.Value);

        private void Apply(AudioChannel channel, float value)
        {
            string param = channel == AudioChannel.Master ? _masterParam : channel == AudioChannel.Bgm ? _bgmParam : _vfxParam;
            _mixer.SetFloat(param, value <= 0.0001f ? -80f : Mathf.Log10(value) * 20f);
        }
    }
}
