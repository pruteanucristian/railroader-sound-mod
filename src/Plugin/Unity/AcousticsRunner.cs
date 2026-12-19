using System;
using DynamicTrackAcoustics.Core;
using UnityEngine;

namespace DynamicTrackAcoustics.Unity
{
    /// <summary>Drives the engine once per frame. An exception is logged once and the runner stops.</summary>
    internal sealed class AcousticsRunner : MonoBehaviour
    {
        private AcousticsEngine _engine;
        private Action<string> _warn;
        private bool _failed;

        public void Init(AcousticsEngine engine, Action<string> warn)
        {
            _engine = engine;
            _warn = warn;
        }

        private void Update()
        {
            if (_engine == null || _failed) return;
            try
            {
                _engine.Log = SoundLogWindow.Active;
                _engine.Update(Time.deltaTime);
            }
            catch (Exception e)
            {
                _failed = true;
                _warn?.Invoke("engine stopped after an error: " + e);
                try { _engine.Reset(); } catch { }
            }
        }
    }
}
