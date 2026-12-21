using System;
using UnityEngine;

namespace Katarune.Avatar
{
    internal static class AvatarBackgroundCatalog
    {
        internal const string Root = "Backgrounds/";
        internal const string ShaderPath = Root + "Backdrop";

        [Serializable]
        internal sealed class Entry
        {
            public string key;
            public string displayName;
            public string sceneType;
            public string content;

            internal AvatarSceneType SceneType => sceneType switch
            {
                "stage" => AvatarSceneType.Stage,
                "world" => AvatarSceneType.World,
                _ => throw new InvalidOperationException($"场景类型无效：{key}")
            };
            internal string Path => Root + content;
        }

        [Serializable]
        private sealed class Catalog
        {
            public Entry[] entries;
        }

        private static Entry[] _entries;
        internal static Entry[] Entries => _entries ??= JsonUtility.FromJson<Catalog>(
            (Resources.Load<TextAsset>(Root + "BackgroundCatalog")
                ?? throw new InvalidOperationException("内置背景目录缺失。")).text).entries;

        internal static Entry Find(string key) => Array.Find(Entries, entry => entry.key == key)
            ?? throw new ArgumentException("背景无效。", nameof(key));
    }
}
