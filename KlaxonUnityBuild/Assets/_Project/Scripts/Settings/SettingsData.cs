using System;
using UnityEngine;

namespace Klaxon.Settings
{
    public enum KlaxonDisplayMode
    {
        ExclusiveFullScreen = 0,
        BorderlessWindow = 1,
        Windowed = 2
    }

    public enum KlaxonQualityPreset
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Ultra = 3,
        Custom = 4
    }

    public enum KlaxonTextureQuality
    {
        Full = 0,
        Half = 1,
        Quarter = 2
    }

    public enum KlaxonShadowQuality
    {
        Off = 0,
        Low = 1,
        Medium = 2,
        High = 3,
        Ultra = 4
    }

    public enum KlaxonAntiAliasingMode
    {
        Off = 0,
        FXAA = 1,
        SMAA = 2
    }

    public enum KlaxonAnisotropicMode
    {
        Disabled = 0,
        Enable = 1,
        ForceEnable = 2
    }

    public enum KlaxonVoiceMode
    {
        PushToTalk = 0,
        OpenMic = 1
    }

    public enum KlaxonSubtitleSize
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    public enum KlaxonInputMode
    {
        Hold = 0,
        Toggle = 1
    }

    public enum KlaxonCrosshairStyle
    {
        Dot = 0,
        Minimal = 1,
        Off = 2
    }

    public enum KlaxonLanguage
    {
        EN = 0,
        ZH = 1,
        RU = 2,
        ES = 3,
        PT_BR = 4,
        JA = 5
    }

    public enum SettingsTab
    {
        Display = 0,
        Graphics = 1,
        Audio = 2,
        Controls = 3,
        Accessibility = 4
    }

    /// <summary>
    /// Versioned serializable DTO persisted atomically to Application.persistentDataPath/klaxon_settings.json.
    /// </summary>
    [Serializable]
    public sealed class SettingsData
    {
        public const int CurrentSchemaVersion = 1;
        public int schemaVersion = CurrentSchemaVersion;

        // Display
        public int resolutionWidth = 1920;
        public int resolutionHeight = 1080;
        public int refreshRateNumerator = 60;
        public int refreshRateDenominator = 1;
        public KlaxonDisplayMode displayMode = KlaxonDisplayMode.BorderlessWindow;
        public bool vSync = false;
        public int frameRateLimit = 120; // 30/60/90/120/144/240/-1 (Unlimited)
        public float brightnessEv = 0.0f; // -1.5 .. +1.5

        // Graphics
        public KlaxonQualityPreset qualityPreset = KlaxonQualityPreset.High;
        public KlaxonTextureQuality textureQuality = KlaxonTextureQuality.Full;
        public KlaxonShadowQuality shadowQuality = KlaxonShadowQuality.High;
        public KlaxonAntiAliasingMode antiAliasing = KlaxonAntiAliasingMode.SMAA;
        public KlaxonAnisotropicMode anisotropicFiltering = KlaxonAnisotropicMode.Enable;
        public float renderScale = 1.00f; // 0.50 .. 1.00 (default 1.00 native)
        public bool ambientOcclusionFogEnabled = true;
        public float filmGrainIntensity = 0.07f; // 0.00 .. 0.10 subtle crisp film grain
        public bool motionBlurEnabled = false;
        public bool chromaticAberrationEnabled = false;
        public bool vignetteEnabled = true;
        public float fieldOfViewDeg = 85.0f; // 70 .. 110

        // Audio
        public float masterVolume = 0.85f;
        public float sfxVolume = 0.85f;
        public float ambientVolume = 0.75f;
        public float sirenVolume = 0.80f;
        public float voiceVolume = 0.90f;
        public float uiVolume = 0.80f;
        public bool muteWhenUnfocused = true;
        public KlaxonVoiceMode voiceMode = KlaxonVoiceMode.OpenMic;
        public string voiceInputDevice = string.Empty;
        public string voicePttKey = "t";
        public float micInputGain = 1.00f; // 0.00 .. 2.00 (0-200%)
        public float voiceNoiseGate = 0.025f; // 0.000 .. 0.180
        public bool subtitlesEnabled = true;
        public KlaxonSubtitleSize subtitleSize = KlaxonSubtitleSize.Medium;

        // Controls & Gameplay
        public float mouseSensitivityX = 1.00f; // 0.1 .. 5.0
        public float mouseSensitivityY = 1.00f; // 0.1 .. 5.0
        public bool linkSensitivityXY = true;
        public bool invertY = false;
        public KlaxonInputMode handleGripMode = KlaxonInputMode.Toggle;
        public KlaxonInputMode crouchMode = KlaxonInputMode.Hold;
        public KlaxonInputMode sprintMode = KlaxonInputMode.Hold;
        public float headBobShakeIntensity = 1.00f; // 0.0 .. 1.0
        public float crosshairOpacity = 0.85f;      // 0.0 .. 1.0
        public KlaxonCrosshairStyle crosshairStyle = KlaxonCrosshairStyle.Minimal;
        public string bindingOverridesJson = string.Empty;

        // Accessibility & Localization
        public bool reducedFlashes = false;
        public bool highContrastHud = false;
        public bool colorblindTapeSymbols = true;
        public KlaxonLanguage language = KlaxonLanguage.EN;

        public SettingsData Clone()
        {
            return (SettingsData)MemberwiseClone();
        }

        public static SettingsData CreateDefaults()
        {
            var d = new SettingsData();
            if (Screen.currentResolution.width > 0 && Screen.currentResolution.height > 0)
            {
                d.resolutionWidth = Screen.currentResolution.width;
                d.resolutionHeight = Screen.currentResolution.height;
                d.refreshRateNumerator = (int)Math.Max(1, Screen.currentResolution.refreshRateRatio.numerator);
                d.refreshRateDenominator = (int)Math.Max(1, Screen.currentResolution.refreshRateRatio.denominator);
            }

            return d;
        }

        public void ApplyQualityPreset(KlaxonQualityPreset preset)
        {
            qualityPreset = preset;
            switch (preset)
            {
                case KlaxonQualityPreset.Low:
                    textureQuality = KlaxonTextureQuality.Quarter;
                    shadowQuality = KlaxonShadowQuality.Off;
                    antiAliasing = KlaxonAntiAliasingMode.Off;
                    anisotropicFiltering = KlaxonAnisotropicMode.Disabled;
                    renderScale = 0.75f;
                    ambientOcclusionFogEnabled = false;
                    motionBlurEnabled = false;
                    chromaticAberrationEnabled = false;
                    vignetteEnabled = false;
                    break;
                case KlaxonQualityPreset.Medium:
                    textureQuality = KlaxonTextureQuality.Half;
                    shadowQuality = KlaxonShadowQuality.Low;
                    antiAliasing = KlaxonAntiAliasingMode.FXAA;
                    anisotropicFiltering = KlaxonAnisotropicMode.Enable;
                    renderScale = 0.90f;
                    ambientOcclusionFogEnabled = true;
                    motionBlurEnabled = false;
                    chromaticAberrationEnabled = false;
                    vignetteEnabled = true;
                    break;
                case KlaxonQualityPreset.High:
                    textureQuality = KlaxonTextureQuality.Full;
                    shadowQuality = KlaxonShadowQuality.High;
                    antiAliasing = KlaxonAntiAliasingMode.SMAA;
                    anisotropicFiltering = KlaxonAnisotropicMode.Enable;
                    renderScale = 1.00f;
                    ambientOcclusionFogEnabled = true;
                    motionBlurEnabled = false;
                    chromaticAberrationEnabled = false;
                    vignetteEnabled = true;
                    break;
                case KlaxonQualityPreset.Ultra:
                    textureQuality = KlaxonTextureQuality.Full;
                    shadowQuality = KlaxonShadowQuality.Ultra;
                    antiAliasing = KlaxonAntiAliasingMode.SMAA;
                    anisotropicFiltering = KlaxonAnisotropicMode.ForceEnable;
                    renderScale = 1.00f;
                    ambientOcclusionFogEnabled = true;
                    motionBlurEnabled = false;
                    chromaticAberrationEnabled = false;
                    vignetteEnabled = true;
                    break;
            }
        }

        public void ResetTab(SettingsTab tab)
        {
            SettingsData def = CreateDefaults();
            switch (tab)
            {
                case SettingsTab.Display:
                    resolutionWidth = def.resolutionWidth;
                    resolutionHeight = def.resolutionHeight;
                    refreshRateNumerator = def.refreshRateNumerator;
                    refreshRateDenominator = def.refreshRateDenominator;
                    displayMode = def.displayMode;
                    vSync = def.vSync;
                    frameRateLimit = def.frameRateLimit;
                    brightnessEv = def.brightnessEv;
                    break;
                case SettingsTab.Graphics:
                    qualityPreset = def.qualityPreset;
                    textureQuality = def.textureQuality;
                    shadowQuality = def.shadowQuality;
                    antiAliasing = def.antiAliasing;
                    anisotropicFiltering = def.anisotropicFiltering;
                    renderScale = def.renderScale;
                    ambientOcclusionFogEnabled = def.ambientOcclusionFogEnabled;
                    filmGrainIntensity = def.filmGrainIntensity;
                    motionBlurEnabled = def.motionBlurEnabled;
                    chromaticAberrationEnabled = def.chromaticAberrationEnabled;
                    vignetteEnabled = def.vignetteEnabled;
                    fieldOfViewDeg = def.fieldOfViewDeg;
                    break;
                case SettingsTab.Audio:
                    masterVolume = def.masterVolume;
                    sfxVolume = def.sfxVolume;
                    ambientVolume = def.ambientVolume;
                    sirenVolume = def.sirenVolume;
                    voiceVolume = def.voiceVolume;
                    uiVolume = def.uiVolume;
                    muteWhenUnfocused = def.muteWhenUnfocused;
                    voiceMode = def.voiceMode;
                    voiceInputDevice = def.voiceInputDevice;
                    voicePttKey = def.voicePttKey;
                    micInputGain = def.micInputGain;
                    voiceNoiseGate = def.voiceNoiseGate;
                    subtitlesEnabled = def.subtitlesEnabled;
                    subtitleSize = def.subtitleSize;
                    break;
                case SettingsTab.Controls:
                    mouseSensitivityX = def.mouseSensitivityX;
                    mouseSensitivityY = def.mouseSensitivityY;
                    linkSensitivityXY = def.linkSensitivityXY;
                    invertY = def.invertY;
                    handleGripMode = def.handleGripMode;
                    crouchMode = def.crouchMode;
                    sprintMode = def.sprintMode;
                    headBobShakeIntensity = def.headBobShakeIntensity;
                    crosshairOpacity = def.crosshairOpacity;
                    crosshairStyle = def.crosshairStyle;
                    bindingOverridesJson = string.Empty;
                    break;
                case SettingsTab.Accessibility:
                    reducedFlashes = def.reducedFlashes;
                    highContrastHud = def.highContrastHud;
                    colorblindTapeSymbols = def.colorblindTapeSymbols;
                    language = def.language;
                    break;
            }
        }
    }
}
