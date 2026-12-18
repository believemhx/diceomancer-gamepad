using System;
using FMOD.Studio;
using FMODUnity;
using UnityEngine;

namespace DiceomancerGamepad.Core
{
    /// <summary>
    /// Automatically mutes all FMOD buses and Unity AudioListener when the game window loses focus.
    /// </summary>
    public class BackgroundMuteModule : MonoBehaviour
    {
        private bool _isMuted;
        private bool _hasSyncedInitialFocus;
        private bool _lastFocused = true;

        private void Start()
        {
            _lastFocused = Application.isFocused;
            ApplyMuteState(!_lastFocused);
        }

        private void Update()
        {
            if (!ModConfig.EnableBackgroundMute.Value)
            {
                if (_isMuted)
                {
                    ApplyMuteState(false);
                }
                return;
            }

            bool focused = Application.isFocused;
            if (!_hasSyncedInitialFocus || focused != _lastFocused)
            {
                _lastFocused = focused;
                ApplyMuteState(!focused);
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!ModConfig.EnableBackgroundMute.Value)
            {
                if (_isMuted) ApplyMuteState(false);
                return;
            }

            _lastFocused = hasFocus;
            ApplyMuteState(!hasFocus);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (!ModConfig.EnableBackgroundMute.Value) return;
            if (pauseStatus)
            {
                ApplyMuteState(true);
            }
            else if (Application.isFocused)
            {
                ApplyMuteState(false);
            }
        }

        private void ApplyMuteState(bool mute)
        {
            try
            {
                AudioListener.pause = mute;

                if (RuntimeManager.IsInitialized)
                {
                    Bus masterBus = RuntimeManager.GetBus("bus:/");
                    if (masterBus.isValid())
                    {
                        masterBus.setMute(mute);
                        _hasSyncedInitialFocus = true;
                    }
                }

                if (_isMuted != mute)
                {
                    _isMuted = mute;
                    Plugin.Log?.LogDebug($"BackgroundMute: {(mute ? "Muted" : "Unmuted")}");
                }
            }
            catch (Exception ex)
            {
                // FMOD banks may not be loaded on the very first frame; will retry on Update.
                Plugin.Log?.LogDebug($"BackgroundMute deferred: {ex.Message}");
            }
        }

        private void OnApplicationQuit()
        {
            ApplyMuteState(false);
        }

        private void OnDestroy()
        {
            ApplyMuteState(false);
        }
    }
}
