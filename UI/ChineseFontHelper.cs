using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;

namespace DiceomancerGamepad.UI
{
    public static class ChineseFontHelper
    {
        private static Font _osChineseFont;
        private static TMP_FontAsset _cachedTmpFont;

        public static Font GetUnityFont()
        {
            if (_osChineseFont != null) return _osChineseFont;

            try
            {
                string[] preferred = { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "DengXian", "Segoe UI" };
                _osChineseFont = Font.CreateDynamicFontFromOSFont(preferred, 24);
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"Failed to create OS Chinese font: {ex.Message}");
            }

            if (_osChineseFont == null)
            {
                _osChineseFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            return _osChineseFont;
        }

        public static TMP_FontAsset GetTmpFont()
        {
            if (_cachedTmpFont != null) return _cachedTmpFont;

            try
            {
                if (LocalizationSettings.AssetDatabase != null)
                {
                    var localized = LocalizationSettings.AssetDatabase.GetLocalizedAsset<TMP_FontAsset>("TextAndFont", "NormalFont");
                    if (localized != null)
                    {
                        _cachedTmpFont = localized;
                        return _cachedTmpFont;
                    }
                }
            }
            catch
            {
                // Localization may not be initialized yet at startup
            }

            var loaded = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (loaded != null && loaded.Length > 0)
            {
                _cachedTmpFont = loaded.FirstOrDefault(f => f != null && f.name.IndexOf("CN", StringComparison.OrdinalIgnoreCase) >= 0)
                                 ?? loaded.FirstOrDefault(f => f != null && f.name.IndexOf("Normal", StringComparison.OrdinalIgnoreCase) >= 0)
                                 ?? loaded.FirstOrDefault(f => f != null);
            }

            return _cachedTmpFont;
        }
    }
}
