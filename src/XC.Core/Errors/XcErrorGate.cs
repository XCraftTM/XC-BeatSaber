#nullable enable
using System;
using System.Collections.Generic;

namespace XC.Core.Errors
{
    /// <summary>
    /// Pure anti-spam rate limiter for XC error modal popups (no Unity dependency so it can be
    /// thoroughly unit-tested offline). Prevents duplicate modals, rapid reconnect spam, and
    /// cross-module cascade storms (e.g. Multiplayer + Voice disconnecting simultaneously).
    /// </summary>
    public sealed class XcErrorGate
    {
        private readonly double _perCodeCooldownSec;
        private readonly double _globalCooldownSec;
        private readonly Dictionary<string, double> _lastShownByCode = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        private double _lastGlobalShownSec = double.NegativeInfinity;
        private bool _modalOpen;
        private int _suppressedWhileOpen;

        /// <summary>Creates a rate limiter with configurable per-code and global cooldown windows.</summary>
        public XcErrorGate(double perCodeCooldownSec = 20.0, double globalCooldownSec = 8.0)
        {
            _perCodeCooldownSec = Math.Max(0.0, perCodeCooldownSec);
            _globalCooldownSec = Math.Max(0.0, globalCooldownSec);
        }

        /// <summary>True while an error modal is currently open on screen.</summary>
        public bool IsModalOpen => _modalOpen;

        /// <summary>Number of errors suppressed while the current modal was open.</summary>
        public int SuppressedWhileOpen => _suppressedWhileOpen;

        /// <summary>
        /// Decides whether an error popup for <paramref name="errorCode"/> should be displayed at
        /// <paramref name="nowSec"/>. If accepted, marks the modal as open and records cooldown timestamps.
        /// </summary>
        public bool TryAcquire(string errorCode, double nowSec, bool critical = false)
        {
            string key = string.IsNullOrWhiteSpace(errorCode) ? "XC-9000" : errorCode.Trim();

            if (_modalOpen)
            {
                _suppressedWhileOpen++;
                return false;
            }

            if (_lastShownByCode.TryGetValue(key, out double lastCodeSec)
                && (nowSec - lastCodeSec) < _perCodeCooldownSec)
            {
                return false;
            }

            if (!critical && (nowSec - _lastGlobalShownSec) < _globalCooldownSec)
            {
                return false;
            }

            _modalOpen = true;
            _suppressedWhileOpen = 0;
            _lastShownByCode[key] = nowSec;
            _lastGlobalShownSec = nowSec;
            return true;
        }

        /// <summary>Marks the active modal as closed so future non-cooled-down errors may show.</summary>
        public void ReleaseModal()
        {
            _modalOpen = false;
            _suppressedWhileOpen = 0;
        }

        /// <summary>Resets all cooldown history (useful on clean reconnect or unit tests).</summary>
        public void Reset()
        {
            _modalOpen = false;
            _suppressedWhileOpen = 0;
            _lastGlobalShownSec = double.NegativeInfinity;
            _lastShownByCode.Clear();
        }
    }
}
