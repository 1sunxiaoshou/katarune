using System;
using System.IO;
using UnityEngine;

namespace Katarune.Avatar
{
    public sealed class GroundPhysicsProfile : ScriptableObject
    {
        [Serializable]
        public struct Contact
        {
            public string action;
            public bool left;
            public float start, end;
        }

        public BrakeCurve[] brakes;
        public Contact[] contacts;
        public GroundPhysicsProfile inherited;

        internal static GroundPhysicsProfile Load(string profile)
        {
            var asset = Resources.Load<GroundPhysicsProfile>("GroundPhysics/" + profile);
            return asset ? asset : throw new InvalidDataException("Missing ground physics " + profile);
        }

        internal BrakeCurve Brake(string action) =>
            Array.Find(brakes, b => b.action == action) ?? inherited?.Brake(action);

        internal float ContactWeight(string action, float seconds, bool left)
        {
            if (action == "idle") return 1f;
            action = LocomotionController.Canonical(action);
            var found = false;
            foreach (var contact in contacts)
            {
                if (contact.action != action || contact.left != left) continue;
                found = true;
                if (seconds < contact.start || seconds >= contact.end) continue;
                var edge = Mathf.Min(seconds - contact.start, contact.end - seconds);
                return Mathf.SmoothStep(0f, 1f, edge / .05f);
            }
            return !found && inherited ? inherited.ContactWeight(action, seconds, left) : 0f;
        }
    }
}
