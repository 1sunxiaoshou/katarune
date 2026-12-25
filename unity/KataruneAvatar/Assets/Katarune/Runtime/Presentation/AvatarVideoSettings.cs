using System;
using System.IO;
using Newtonsoft.Json.Linq;

namespace Katarune.Avatar
{
    [Serializable]
    internal sealed class AvatarVideoSettings
    {
        public bool postProcessing = true;

        internal static AvatarVideoSettings Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 1024)
                throw new InvalidDataException("视频设置缺失。");
            var data = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (data.Count != 1 || data[nameof(postProcessing)]?.Type != JTokenType.Boolean)
                throw new InvalidDataException("后处理开关必须为布尔值。");
            return new AvatarVideoSettings { postProcessing = (bool)data[nameof(postProcessing)] };
        }
    }
}
