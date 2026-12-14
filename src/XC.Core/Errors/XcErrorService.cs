#nullable enable
using System;
using UnityEngine;
using XC.UI.Core;
using XC.UI.Overlays;

namespace XC.Core.Errors
{
    /// <summary>
    /// Global anti-spam error notification service displaying glassy <see cref="XcErrorModal"/>
    /// popups with structured <c>XC-xxxx</c> error codes on the active XC menu screen.
    /// </summary>
    public interface IXcErrorNotifier
    {
        /// <summary>Reports an error notice; rate-limited and deduplicated automatically.</summary>
        void Report(XcErrorNotice notice);

        /// <summary>Clears rate-limit history (for example after a clean reconnect).</summary>
        void ResetCooldowns();
    }

    /// <summary>Unity main-thread presenter backed by <see cref="XcErrorGate"/>.</summary>
    internal sealed class XcErrorService : IXcErrorNotifier, IDisposable
    {
        private readonly XcErrorGate _gate = new XcErrorGate(perCodeCooldownSec: 20.0, globalCooldownSec: 8.0);
        private XcErrorNotice? _pendingNotice;
        private XcModal? _activeModal;
        private bool _disposed;

        public XcErrorService()
        {
            XcViewController.AnyViewActivated += OnAnyXcViewActivated;
        }

        /// <inheritdoc />
        public void Report(XcErrorNotice notice)
        {
            if (_disposed || notice == null)
            {
                return;
            }

            XcViewController? host = XcViewController.GetPreferredModalHost();
            if (host == null)
            {
                // No XC menu screen active (e.g. player is in gameplay or main menu):
                // queue critical notices so they appear once the player returns to an XC screen.
                if (notice.Critical)
                {
                    _pendingNotice = notice;
                }

                return;
            }

            TryPresentOn(host, notice);
        }

        /// <inheritdoc />
        public void ResetCooldowns()
        {
            _pendingNotice = null;
            _gate.Reset();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            XcViewController.AnyViewActivated -= OnAnyXcViewActivated;
            _activeModal?.Close();
            _activeModal = null;
        }

        private void OnAnyXcViewActivated(XcViewController view)
        {
            if (_disposed || _pendingNotice == null)
            {
                return;
            }

            XcViewController? host = XcViewController.GetPreferredModalHost() ?? view;
            if (host == null)
            {
                return;
            }

            XcErrorNotice notice = _pendingNotice;
            _pendingNotice = null;
            TryPresentOn(host, notice);
        }

        private void TryPresentOn(XcViewController host, XcErrorNotice notice)
        {
            if (!_gate.TryAcquire(notice.Code, UnityEngine.Time.unscaledTime, notice.Critical))
            {
                return;
            }

            _activeModal = host.ShowError(
                notice.Code,
                notice.Title,
                notice.Message,
                notice.Hint,
                onDismiss: () =>
                {
                    _activeModal = null;
                    _gate.ReleaseModal();
                });
        }
    }
}
