using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Katarune.Avatar
{
    [Serializable]
    public sealed class AvatarExpressionDeclaration
    {
        public string key, name, description, source;
        public bool allowAi;
    }

    [Serializable]
    public sealed class AvatarCapabilityDeclaration
    {
        public string[] actions = Array.Empty<string>();
        public AvatarExpressionDeclaration[] expressions = Array.Empty<AvatarExpressionDeclaration>();

        public static bool ValidKey(string value) => value != null && value.Length <= 80 &&
            Regex.IsMatch(value, @"\A[a-z0-9]+(?:-[a-z0-9]+)*\z");

        public void Validate()
        {
            if (actions == null || actions.Length > 256 || actions.Any(k => !ValidKey(k)) ||
                actions.Distinct().Count() != actions.Length)
                throw new InvalidDataException("AI 动作授权列表无效或重复。");
            if (expressions == null || expressions.Length > 128)
                throw new InvalidDataException("表情声明列表无效。");
            var keys = new HashSet<string>();
            foreach (var e in expressions)
            {
                if (e == null || !ValidKey(e.key) || e.key == "neutral" || !keys.Add(e.key))
                    throw new InvalidDataException($"表情标识无效、重复或保留：{e?.key}");
                if (string.IsNullOrWhiteSpace(e.name) || e.name.Length > 160 ||
                    string.IsNullOrWhiteSpace(e.description) || e.description.Length > 2000 ||
                    string.IsNullOrWhiteSpace(e.source) || e.source.Length > 512)
                    throw new InvalidDataException($"请检查表情 {e.key} 的名称、用途和绑定资源。");
            }
        }

        public void ValidateActions(IReadOnlyList<AvatarActionInfo> available)
        {
            foreach (var key in actions)
                if (available == null || available.Count(a => a.Key == key && !a.IsIdle) != 1)
                    throw new InvalidDataException($"授权动作不存在、重复或属于待机：{key}");
        }
    }
}
