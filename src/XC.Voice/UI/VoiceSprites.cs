#nullable enable
using System.IO;
using System.Reflection;
using UnityEngine;

namespace XC.Voice.UI
{
    /// <summary>
    /// Embedded microphone icons for the head-locked HUD overlay.
    /// Icons: Google Material Design Icons (MicOn.png, MicOff.png), Apache License 2.0.
    /// </summary>
    internal static class VoiceSprites
    {
        private static Sprite? _micOn;
        private static Sprite? _micOff;

        public static Sprite? MicOn => _micOn ??= Load("XC.Voice.Assets.MicOn.png", "MicOn");

        public static Sprite? MicOff => _micOff ??= Load("XC.Voice.Assets.MicOff.png", "MicOff");

        private static Sprite? Load(string resourcePath, string spriteName)
        {
            Assembly assembly = typeof(VoiceSprites).Assembly;
            using Stream? stream = assembly.GetManifestResourceStream(resourcePath);
            if (stream == null)
            {
                return null;
            }

            byte[] bytes = new byte[stream.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int read = stream.Read(bytes, offset, bytes.Length - offset);
                if (read <= 0)
                {
                    break;
                }

                offset += read;
            }

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false);
            if (!texture.LoadImage(bytes, markNonReadable: false))
            {
                Object.Destroy(texture);
                return null;
            }

            texture.wrapMode = TextureWrapMode.Clamp;
            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit: 100f);
            sprite.name = spriteName;
            return sprite;
        }
    }
}
