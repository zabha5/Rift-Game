using System;
using System.Collections.Generic;
using UnityEngine;

namespace RIFT.Audio
{
    public enum AudioChannel
    {
        Master = 0,
        Weapons = 1,
        Environment = 2,
        Music = 3,
        UI = 4
    }

    [Serializable]
    public class SoundEntry
    {
        public string key;
        public AudioChannel channel = AudioChannel.Weapons;
        public AudioClip clip;
        public AudioClip[] variations;
        [Range(0f, 1.5f)] public float defaultVolume = 1f;
        [Range(0.75f, 1.3f)] public float pitchMin = 0.96f;
        [Range(0.75f, 1.3f)] public float pitchMax = 1.04f;
        [Min(0f)] public float minRetriggerInterval = 0.02f;

        public AudioClip PickClip(ref int lastIndex)
        {
            if (variations != null && variations.Length > 0)
            {
                if (variations.Length == 1) return variations[0];
                int idx = UnityEngine.Random.Range(0, variations.Length);
                if (idx == lastIndex) idx = (idx + 1) % variations.Length;
                lastIndex = idx;
                return variations[idx] != null ? variations[idx] : clip;
            }
            return clip;
        }
    }

    [CreateAssetMenu(fileName = "RIFT_SoundLibrary", menuName = "RIFT/Audio/Sound Library")]
    public class SoundLibrary : ScriptableObject
    {
        public AudioClip backgroundMusic;
        public AudioClip environmentAmbience;
        public List<SoundEntry> sounds = new List<SoundEntry>();

        private Dictionary<string, SoundEntry> _lookup;

        public void BuildLookup()
        {
            _lookup = new Dictionary<string, SoundEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < sounds.Count; i++)
            {
                SoundEntry entry = sounds[i];
                if (entry != null && !string.IsNullOrEmpty(entry.key))
                    _lookup[entry.key] = entry;
            }
        }

        public bool TryGetSound(string key, out SoundEntry entry)
        {
            if (_lookup == null) BuildLookup();
            if (string.IsNullOrEmpty(key))
            {
                entry = null;
                return false;
            }
            return _lookup.TryGetValue(key, out entry);
        }
    }
}
