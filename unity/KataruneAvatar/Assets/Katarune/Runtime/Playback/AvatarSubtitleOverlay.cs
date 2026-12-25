using System;
using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed class AvatarSubtitleOverlay : IDisposable
    {
        private GUIStyle _subtitleStyle;
        private Font _subtitleFont;
        private float _subtitleScale;

        public void Draw(string text, Color foreground, Color background, float scale, bool wide)
        {
            var fontSize = AvatarSpeechSubtitles.Layout.FontSize(scale);
            if (_subtitleStyle == null || _subtitleScale != scale)
            {
                if (_subtitleFont == null)
                    _subtitleFont = Font.CreateDynamicFontFromOSFont(
                        AvatarSpeechSubtitles.Layout.FontFamilies, fontSize);
                _subtitleStyle = new GUIStyle(GUI.skin.label) {
                    font = _subtitleFont, fontSize = fontSize, wordWrap = true,
                    richText = false, alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(Mathf.RoundToInt(AvatarSpeechSubtitles.Layout.HorizontalPadding(scale)),Mathf.RoundToInt(AvatarSpeechSubtitles.Layout.HorizontalPadding(scale)),
                        Mathf.RoundToInt(AvatarSpeechSubtitles.Layout.VerticalPadding(scale)),Mathf.RoundToInt(AvatarSpeechSubtitles.Layout.VerticalPadding(scale))),
                };
                _subtitleScale = scale;
            }
            _subtitleStyle.normal.textColor = foreground;
            var maxWidth = AvatarSpeechSubtitles.Layout.MaxWidth(Screen.width,scale,wide);
            var content = new GUIContent(text);
            var width = Mathf.Min(maxWidth, Mathf.Ceil(_subtitleStyle.CalcSize(content).x));
            var bottomMargin = AvatarSpeechSubtitles.Layout.BottomMargin(Screen.height,scale);
            var edgeMargin = 6f * scale;
            var height = Mathf.Min(Mathf.Ceil(_subtitleStyle.CalcHeight(content, width)),
                Mathf.Max(1f, Screen.height - bottomMargin - edgeMargin));
            var bounds = new Rect((Screen.width - width) * .5f,
                Mathf.Max(edgeMargin, Screen.height - height - bottomMargin), width, height);
            GUI.DrawTexture(bounds, Texture2D.whiteTexture, ScaleMode.StretchToFill, true,
                0f, background, 0f, AvatarSpeechSubtitles.Layout.Radius(scale));
            GUI.Label(bounds, content, _subtitleStyle);
        }

        public void Dispose()
        {
            if (_subtitleFont != null) UnityEngine.Object.Destroy(_subtitleFont);
            _subtitleStyle = null;
        }
    }
}
