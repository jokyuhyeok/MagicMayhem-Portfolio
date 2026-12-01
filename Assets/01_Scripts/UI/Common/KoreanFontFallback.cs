using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace UI.Common
{
    // 임시 조치: 프로젝트에 한글 TMP 폰트 에셋이 들어오기 전까지,
    // PC에 설치된 마루부리(없으면 맑은 고딕)를 TMP 전역 폴백으로 등록해 한글이 깨지지 않게 함.
    // 정식 한글 폰트 에셋을 TMP Settings 폴백에 넣으면 이 파일은 삭제하면 됨.
    public static class KoreanFontFallback
    {
        private static readonly string[] s_preferred = { "maruburi-regular", "maruburi", "malgun.ttf" };

        private static TMP_FontAsset s_asset;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            try
            {
                string path = FindFontPath();
                if (path == null)
                {
                    Debug.LogWarning("[KoreanFontFallback] 마루부리/맑은 고딕을 찾지 못해 한글이 표시되지 않을 수 있음");
                    return;
                }

                s_asset = TMP_FontAsset.CreateFontAsset(path, 0, 90, 9, GlyphRenderMode.SDFAA, 2048, 2048);
                if (s_asset == null)
                {
                    Debug.LogWarning($"[KoreanFontFallback] 폰트 에셋 생성 실패: {path}");
                    return;
                }

                s_asset.name = "Korean Fallback (Runtime)";
                if (TMP_Settings.fallbackFontAssets == null)
                {
                    TMP_Settings.fallbackFontAssets = new List<TMP_FontAsset>();
                }

                TMP_Settings.fallbackFontAssets.Add(s_asset);
                Application.quitting += Unregister;
                Debug.Log($"[KoreanFontFallback] 임시 한글 폴백 등록: {path}");
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[KoreanFontFallback] 등록 실패: {e.Message}");
            }
        }

        // 플레이 종료 시 TMP Settings에 런타임 에셋 참조가 남지 않게 함
        private static void Unregister()
        {
            Application.quitting -= Unregister;
            if (s_asset != null && TMP_Settings.fallbackFontAssets != null)
            {
                TMP_Settings.fallbackFontAssets.Remove(s_asset);
            }

            s_asset = null;
        }

        private static string FindFontPath()
        {
            var paths = new List<string>(Font.GetPathsToOSFonts());

            // 사용자 계정에만 설치한 폰트 폴더도 함께 찾음
            string userFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts");
            if (Directory.Exists(userFonts))
            {
                paths.AddRange(Directory.GetFiles(userFonts));
            }

            foreach (string key in s_preferred)
            {
                foreach (string path in paths)
                {
                    string file = Path.GetFileName(path).ToLowerInvariant();
                    bool isFont = file.EndsWith(".ttf") || file.EndsWith(".otf");
                    if (isFont && file.Contains(key))
                    {
                        return path;
                    }
                }
            }

            return null;
        }
    }
}
