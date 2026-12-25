using System.Collections.Generic;
using UnityEngine;

namespace Katarune.Avatar
{
    internal sealed class AutomaticActions
    {
        private readonly PackageActionController _controller;
        internal readonly List<string> Variations = new();
        internal string Entrance;
        private bool _speaking;
        private float _remaining;
        private string _instance;

        internal AutomaticActions(PackageActionController controller)
        {
            _controller = controller;
            Postpone();
        }

        internal bool Active => _instance != null && _instance == _controller.CurrentInstanceId;
        internal void Postpone() => _remaining = Random.Range(20f, 40f);

        internal void Interrupt()
        {
            Postpone();
            if (Active) _controller.CancelAction(_controller.CurrentActionId);
            _instance = null;
        }

        internal void TakeOver(string actionId)
        {
            if (actionId != _controller.CurrentActionId) Interrupt();
            _instance = null;
        }

        internal void SetSpeaking(bool speaking)
        {
            _speaking = speaking;
            if (speaking) Interrupt();
        }

        internal void BeginEntrance()
        {
            if (!_speaking && _controller.ActiveCount == 0 && Entrance != null) Request(Entrance);
        }

        internal void Tick(float seconds)
        {
            if (_speaking || _controller.ActiveCount != 0 || Variations.Count == 0) return;
            _remaining -= seconds;
            if (_remaining <= 0f) Request(Variations[Random.Range(0, Variations.Count)]);
        }

        private void Request(string id)
        {
            if (_controller.Request(id)) _instance = _controller.InstanceFor(id);
        }
    }
}
