using UnityEngine;
using UnityEngine.Audio;

namespace Klaxon.Core
{
    public enum KlaxonAudioChannel
    {
        Master,
        SFX,
        Ambient,
        Siren,
        VOIP,
        UI
    }

    /// <summary>
    /// Cached AudioMixer group router for Resources/KlaxonMixer.mixer so every runtime/scene
    /// AudioSource scales independently with SettingsScreen volume sliders.
    /// </summary>
    public static class KlaxonAudioGroups
    {
        private static AudioMixer _mixer;
        private static AudioMixerGroup _master;
        private static AudioMixerGroup _sfx;
        private static AudioMixerGroup _ambient;
        private static AudioMixerGroup _siren;
        private static AudioMixerGroup _voip;
        private static AudioMixerGroup _ui;
        private static bool _loaded;

        public static void EnsureLoaded()
        {
            if (_loaded && _mixer != null) return;
            _loaded = true;
            _mixer = Resources.Load<AudioMixer>("KlaxonMixer");
            if (_mixer == null) return;

            _master = FindFirst("Master");
            _sfx = FindFirst("SFX");
            _ambient = FindFirst("Ambient");
            _siren = FindFirst("Siren");
            _voip = FindFirst("VOIP");
            _ui = FindFirst("UI");
        }

        public static AudioMixerGroup GetGroup(KlaxonAudioChannel channel)
        {
            EnsureLoaded();
            return channel switch
            {
                KlaxonAudioChannel.SFX => _sfx ?? _master,
                KlaxonAudioChannel.Ambient => _ambient ?? _master,
                KlaxonAudioChannel.Siren => _siren ?? _master,
                KlaxonAudioChannel.VOIP => _voip ?? _master,
                KlaxonAudioChannel.UI => _ui ?? _master,
                _ => _master
            };
        }

        public static void Route(AudioSource source, KlaxonAudioChannel channel)
        {
            if (source == null) return;
            AudioMixerGroup grp = GetGroup(channel);
            if (grp != null) source.outputAudioMixerGroup = grp;
        }

        private static AudioMixerGroup FindFirst(string name)
        {
            if (_mixer == null) return null;
            AudioMixerGroup[] matches = _mixer.FindMatchingGroups(name);
            return matches != null && matches.Length > 0 ? matches[0] : null;
        }
    }
}
