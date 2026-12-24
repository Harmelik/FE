using UnityEngine;

namespace FE.Presentation
{
    /// <summary>
    /// Lightweight pooled 2D SFX player for frame-synced combat WAV clips.
    /// Applies subtle pitch jitter (+/-5%) to reduce ear fatigue during rapid exchanges.
    /// </summary>
    public sealed class BattleAudioPlayer : MonoBehaviour
    {
        private const int VoiceCount = 8;

        private AudioSource[] voices;
        private int nextVoiceIndex;

        private void Awake()
        {
            EnsureVoices();
        }

        public void PlayVfxClip(AudioClip clip, float volume = 0.72f, float pitchJitter = 0.05f)
        {
            if (clip == null)
            {
                return;
            }

            EnsureVoices();
            AudioSource source = voices[nextVoiceIndex];
            nextVoiceIndex = (nextVoiceIndex + 1) % voices.Length;

            source.Stop();
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume);
            source.pitch = pitchJitter > 0f
                ? Random.Range(1f - pitchJitter, 1f + pitchJitter)
                : 1f;
            source.Play();
        }

        public void PlayVfxByKey(string vfxKey, float volume = 0.72f)
        {
            if (string.IsNullOrEmpty(vfxKey))
            {
                return;
            }

            AudioClip clip = Resources.Load<AudioClip>($"VFX/{vfxKey}_sfx");
            if (clip != null)
            {
                PlayVfxClip(clip, volume);
            }
        }

        public void StopAll()
        {
            if (voices == null)
            {
                return;
            }

            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i] != null && voices[i].isPlaying)
                {
                    voices[i].Stop();
                }
            }
        }

        private void EnsureVoices()
        {
            if (voices != null && voices.Length == VoiceCount)
            {
                return;
            }

            voices = new AudioSource[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                var go = new GameObject($"BattleSfxVoice_{i}");
                go.transform.SetParent(transform, false);
                AudioSource src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f; // Crisp 2D combat SFX
                voices[i] = src;
            }
        }
    }
}
