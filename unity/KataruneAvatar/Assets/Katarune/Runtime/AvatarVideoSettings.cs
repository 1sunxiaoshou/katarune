using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace Katarune.Avatar
{
    [Serializable]
    internal sealed class AvatarVideoSettings
    {
        [JsonRequired] public bool hdr = true;
        [JsonRequired] public bool bloom = true;
        [JsonRequired] public bool compression = true;
        [JsonRequired] public float threshold = 1f;
        [JsonRequired] public float strength = .12f;
        [JsonRequired] public float radius = 1f;
        [JsonRequired] public float knee = .76f;

        internal static AvatarVideoSettings Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length > 1024)
                throw new InvalidDataException("视频参数缺失。");
            var v = JsonConvert.DeserializeObject<AvatarVideoSettings>(json,
                new JsonSerializerSettings { MissingMemberHandling = MissingMemberHandling.Error });
            if (v == null || !(v.threshold >= 0 && v.threshold <= 4 && v.strength >= 0 && v.strength <= 1 &&
                v.radius >= .25f && v.radius <= 4 && v.knee >= .25f && v.knee <= .99f))
                throw new InvalidDataException("视频参数超出范围。");
            return v;
        }
    }
}
