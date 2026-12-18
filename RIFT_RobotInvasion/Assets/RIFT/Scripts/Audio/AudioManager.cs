using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace RIFT.Audio
{
    /// <summary>
    /// Production-grade pooled audio manager with dedicated AudioMixer groups (Master, Weapons, Environment, Music, UI),
    /// isolated per-shot weapon voices (preventing pitch-warp or overlap clipping during rapid fire),
    /// controllable weapon-action voice (stops cleanly on disable/switch), and persisted volume settings.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [Header("Configuration")]
        [SerializeField] private SoundLibrary soundLibrary;
        [SerializeField] private AudioMixer audioMixer;
        [SerializeField] private AudioMixerGroup masterGroup;
        [SerializeField] private AudioMixerGroup weaponsGroup;
        [SerializeField] private AudioMixerGroup environmentGroup;
        [SerializeField] private AudioMixerGroup musicGroup;
        [SerializeField] private AudioMixerGroup uiGroup;

        [Header("Voice Pools")]
        [SerializeField] private int weaponShotPoolSize = 8;
        [SerializeField] private int uiPoolSize = 4;
        [SerializeField] private int spatialPoolSize = 14;

        [Header("Default Channel Volumes")]
        [Range(0f, 1f)] [SerializeField] private float masterVolume = 0.85f;
        [Range(0f, 1f)] [SerializeField] private float weaponsVolume = 0.88f;
        [Range(0f, 1f)] [SerializeField] private float environmentVolume = 0.85f;
        [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.35f;
        [Range(0f, 1f)] [SerializeField] private float uiVolume = 0.80f;

        private AudioSource _musicSource;
        private AudioSource _ambienceSource;
        private AudioSource _weaponActionSource;
        private AudioSource[] _weaponShotPool;
        private AudioSource[] _uiPool;
        private AudioSource[] _spatialPool;

        private int _nextWeaponShotIdx;
        private int _nextUiIdx;
        private int _nextSpatialIdx;

        private readonly Dictionary<string, float> _lastPlayTimes = new Dictionary<string, float>();
        private readonly Dictionary<string, int> _lastVariationIndices = new Dictionary<string, int>();

        private const string PrefPrefix = "RIFT_Vol_";

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            LoadSavedVolumes();
            if (soundLibrary != null)
                soundLibrary.BuildLookup();

            CreateSources();
            ApplyAllChannelVolumes();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public float GetChannelVolume(AudioChannel channel)
        {
            return channel switch
            {
                AudioChannel.Master => masterVolume,
                AudioChannel.Weapons => weaponsVolume,
                AudioChannel.Environment => environmentVolume,
                AudioChannel.Music => musicVolume,
                AudioChannel.UI => uiVolume,
                _ => 1f
            };
        }

        public void SetChannelVolume(AudioChannel channel, float linearValue)
        {
            float clamped = Mathf.Clamp01(linearValue);
            switch (channel)
            {
                case AudioChannel.Master: masterVolume = clamped; break;
                case AudioChannel.Weapons: weaponsVolume = clamped; break;
                case AudioChannel.Environment: environmentVolume = clamped; break;
                case AudioChannel.Music: musicVolume = clamped; break;
                case AudioChannel.UI: uiVolume = clamped; break;
            }

            PlayerPrefs.SetFloat(PrefPrefix + channel, clamped);
            ApplyChannelVolume(channel, clamped);
        }

        public void PlayMusic(float volumeScale = 1f)
        {
            if (_musicSource == null || soundLibrary == null || soundLibrary.backgroundMusic == null) return;

            float effective = audioMixer != null ? volumeScale : (masterVolume * musicVolume * volumeScale);
            _musicSource.volume = Mathf.Clamp01(effective);

            if (_musicSource.clip != soundLibrary.backgroundMusic)
                _musicSource.clip = soundLibrary.backgroundMusic;

            if (!_musicSource.isPlaying)
                _musicSource.Play();

            PlayAmbience(0.55f);
        }

        public void PlayAmbience(float volumeScale = 0.55f)
        {
            if (_ambienceSource == null || soundLibrary == null || soundLibrary.environmentAmbience == null) return;

            float effective = audioMixer != null ? volumeScale : (masterVolume * environmentVolume * volumeScale);
            _ambienceSource.volume = Mathf.Clamp01(effective);

            if (_ambienceSource.clip != soundLibrary.environmentAmbience)
                _ambienceSource.clip = soundLibrary.environmentAmbience;

            if (!_ambienceSource.isPlaying)
                _ambienceSource.Play();
        }

        /// <summary>
        /// Plays a single gunshot on its own isolated AudioSource so rapid fire never warps pitch or loops.
        /// </summary>
        public void PlayWeaponShot(string key, float volumeScale = 1f)
        {
            if (!TryResolveClip(key, out SoundEntry entry, out AudioClip clip)) return;
            if (_weaponShotPool == null || _weaponShotPool.Length == 0) return;

            AudioSource src = AcquireVoice(_weaponShotPool, ref _nextWeaponShotIdx);
            ConfigureAndPlayVoice(src, clip, entry, AudioChannel.Weapons, volumeScale);
        }

        /// <summary>
        /// Plays non-overlapping weapon mechanical sounds (reload, mag out/in, bolt rack, switch, empty click)
        /// on a dedicated source that can be cleanly cancelled when the weapon disables or switches.
        /// </summary>
        public void PlayWeaponAction(string key, float volumeScale = 1f, bool interruptCurrent = false)
        {
            if (!TryResolveClip(key, out SoundEntry entry, out AudioClip clip)) return;
            if (_weaponActionSource == null) return;

            if (interruptCurrent && _weaponActionSource.isPlaying)
                _weaponActionSource.Stop();

            ConfigureAndPlayVoice(_weaponActionSource, clip, entry, AudioChannel.Weapons, volumeScale);
        }

        public void StopWeaponActions()
        {
            if (_weaponActionSource != null && _weaponActionSource.isPlaying)
                _weaponActionSource.Stop();
        }

        public void PlaySFX(string key, float volumeScale = 1f)
        {
            if (!TryResolveClip(key, out SoundEntry entry, out AudioClip clip)) return;

            if (entry.channel == AudioChannel.Weapons)
            {
                PlayWeaponShot(key, volumeScale);
                return;
            }

            if (_uiPool == null || _uiPool.Length == 0) return;
            AudioSource src = AcquireVoice(_uiPool, ref _nextUiIdx);
            ConfigureAndPlayVoice(src, clip, entry, entry.channel, volumeScale);
        }

        public void PlaySFXAtPoint(string key, Vector3 worldPosition, float volumeScale = 1f)
        {
            if (!TryResolveClip(key, out SoundEntry entry, out AudioClip clip)) return;

            if (_spatialPool == null || _spatialPool.Length == 0)
            {
                PlaySFX(key, volumeScale);
                return;
            }

            AudioSource src = AcquireVoice(_spatialPool, ref _nextSpatialIdx);
            src.transform.position = worldPosition;
            ConfigureAndPlayVoice(src, clip, entry, AudioChannel.Environment, volumeScale);
        }

        private bool TryResolveClip(string key, out SoundEntry entry, out AudioClip clip)
        {
            entry = null;
            clip = null;
            if (soundLibrary == null || !soundLibrary.TryGetSound(key, out entry)) return false;

            float now = Time.unscaledTime;
            if (entry.minRetriggerInterval > 0f && _lastPlayTimes.TryGetValue(key, out float lastTime))
            {
                if (now - lastTime < entry.minRetriggerInterval)
                    return false;
            }

            _lastVariationIndices.TryGetValue(key, out int lastIdx);
            clip = entry.PickClip(ref lastIdx);
            if (clip == null) return false;

            _lastVariationIndices[key] = lastIdx;
            _lastPlayTimes[key] = now;
            return true;
        }

        private static AudioSource AcquireVoice(AudioSource[] pool, ref int cursor)
        {
            // Prefer an idle voice first to avoid abruptly cutting off active audio tails
            for (int i = 0; i < pool.Length; i++)
            {
                int idx = (cursor + i) % pool.Length;
                if (!pool[idx].isPlaying)
                {
                    cursor = (idx + 1) % pool.Length;
                    return pool[idx];
                }
            }

            // All voices busy: steal oldest round-robin voice cleanly
            AudioSource chosen = pool[cursor];
            cursor = (cursor + 1) % pool.Length;
            chosen.Stop();
            return chosen;
        }

        private void ConfigureAndPlayVoice(AudioSource src, AudioClip clip, SoundEntry entry, AudioChannel channel, float volumeScale)
        {
            src.loop = false;
            src.clip = clip;
            src.pitch = Random.Range(entry.pitchMin, entry.pitchMax);

            // When AudioMixer is wired, mixer handles Master & Channel attenuation; otherwise apply linear fallback
            float gain = entry.defaultVolume * volumeScale;
            if (audioMixer == null)
                gain *= masterVolume * GetChannelVolume(channel);

            src.volume = Mathf.Clamp01(gain);
            src.Play();
        }

        private void CreateSources()
        {
            _musicSource = CreateChildSource("Music_Source", musicGroup, spatialBlend: 0f, loop: true);
            _ambienceSource = CreateChildSource("Env_Ambience_Source", environmentGroup, spatialBlend: 0f, loop: true);
            _weaponActionSource = CreateChildSource("Weapon_Action_Source", weaponsGroup, spatialBlend: 0f, loop: false);

            _weaponShotPool = new AudioSource[Mathf.Max(4, weaponShotPoolSize)];
            for (int i = 0; i < _weaponShotPool.Length; i++)
            {
                _weaponShotPool[i] = CreateChildSource($"Weapon_Shot_{i}", weaponsGroup, spatialBlend: 0f, loop: false);
            }

            _uiPool = new AudioSource[Mathf.Max(2, uiPoolSize)];
            for (int i = 0; i < _uiPool.Length; i++)
            {
                _uiPool[i] = CreateChildSource($"UI_SFX_{i}", uiGroup, spatialBlend: 0f, loop: false);
            }

            _spatialPool = new AudioSource[Mathf.Max(6, spatialPoolSize)];
            for (int i = 0; i < _spatialPool.Length; i++)
            {
                AudioSource src = CreateChildSource($"Env_Spatial_{i}", environmentGroup, spatialBlend: 0.88f, loop: false);
                src.minDistance = 2.5f;
                src.maxDistance = 42f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                _spatialPool[i] = src;
            }
        }

        private AudioSource CreateChildSource(string objName, AudioMixerGroup group, float spatialBlend, bool loop)
        {
            var child = new GameObject(objName);
            child.transform.SetParent(transform, false);
            var src = child.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = spatialBlend;
            src.outputAudioMixerGroup = group != null ? group : masterGroup;
            return src;
        }

        private void LoadSavedVolumes()
        {
            masterVolume = PlayerPrefs.GetFloat(PrefPrefix + AudioChannel.Master, masterVolume);
            weaponsVolume = PlayerPrefs.GetFloat(PrefPrefix + AudioChannel.Weapons, weaponsVolume);
            environmentVolume = PlayerPrefs.GetFloat(PrefPrefix + AudioChannel.Environment, environmentVolume);
            musicVolume = PlayerPrefs.GetFloat(PrefPrefix + AudioChannel.Music, musicVolume);
            uiVolume = PlayerPrefs.GetFloat(PrefPrefix + AudioChannel.UI, uiVolume);
        }

        private void ApplyAllChannelVolumes()
        {
            ApplyChannelVolume(AudioChannel.Master, masterVolume);
            ApplyChannelVolume(AudioChannel.Weapons, weaponsVolume);
            ApplyChannelVolume(AudioChannel.Environment, environmentVolume);
            ApplyChannelVolume(AudioChannel.Music, musicVolume);
            ApplyChannelVolume(AudioChannel.UI, uiVolume);
        }

        private void ApplyChannelVolume(AudioChannel channel, float linear)
        {
            if (audioMixer != null)
            {
                float dB = linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f;
                string paramName = channel switch
                {
                    AudioChannel.Master => "MasterVolume",
                    AudioChannel.Weapons => "WeaponsVolume",
                    AudioChannel.Environment => "EnvironmentVolume",
                    AudioChannel.Music => "MusicVolume",
                    AudioChannel.UI => "UIVolume",
                    _ => "MasterVolume"
                };
                audioMixer.SetFloat(paramName, dB);
            }
            else if (channel == AudioChannel.Music || channel == AudioChannel.Master)
            {
                if (_musicSource != null)
                    _musicSource.volume = Mathf.Clamp01(masterVolume * musicVolume);
            }
        }
    }
}
