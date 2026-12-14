using XC.Core.Errors;
using Xunit;

namespace XC.UI.Tests
{
    public sealed class XcErrorGateTests
    {
        [Fact]
        public void Blocks_Second_Error_While_Modal_Is_Open()
        {
            var gate = new XcErrorGate(perCodeCooldownSec: 20, globalCooldownSec: 8);

            Assert.True(gate.TryAcquire("XC-1003", nowSec: 10.0));
            Assert.True(gate.IsModalOpen);
            Assert.False(gate.TryAcquire("XC-4002", nowSec: 10.1, critical: true));
            Assert.Equal(1, gate.SuppressedWhileOpen);

            gate.ReleaseModal();
            Assert.False(gate.IsModalOpen);
        }

        [Fact]
        public void Enforces_PerCode_Cooldown_Even_After_Dismissal()
        {
            var gate = new XcErrorGate(perCodeCooldownSec: 20, globalCooldownSec: 8);

            Assert.True(gate.TryAcquire("XC-1001", nowSec: 100.0, critical: true));
            gate.ReleaseModal();

            // Same error code within 20s must be suppressed even if marked critical.
            Assert.False(gate.TryAcquire("XC-1001", nowSec: 119.5, critical: true));
            // Allowed again once 20s have passed.
            Assert.True(gate.TryAcquire("XC-1001", nowSec: 120.5, critical: true));
        }

        [Fact]
        public void Enforces_Global_Cooldown_Against_CrossModule_Cascade_Spam()
        {
            var gate = new XcErrorGate(perCodeCooldownSec: 20, globalCooldownSec: 8);

            Assert.True(gate.TryAcquire("XC-1003", nowSec: 50.0, critical: false));
            gate.ReleaseModal();

            // Different non-critical code within 8s is throttled (e.g. Voice failing right after MP).
            Assert.False(gate.TryAcquire("XC-4002", nowSec: 52.0, critical: false));
            // After global cooldown window it is allowed.
            Assert.True(gate.TryAcquire("XC-4002", nowSec: 59.0, critical: false));
        }

        [Fact]
        public void Critical_Different_Code_Bypasses_Global_Cooldown_Once_Closed()
        {
            var gate = new XcErrorGate(perCodeCooldownSec: 20, globalCooldownSec: 8);

            Assert.True(gate.TryAcquire("XC-4001", nowSec: 10.0, critical: false));
            gate.ReleaseModal();

            // Critical moderation event (e.g. Kicked/Banned) should still inform the user right away.
            Assert.True(gate.TryAcquire("XC-2003", nowSec: 12.0, critical: true));
        }

        [Fact]
        public void Reset_Clears_Cooldown_History()
        {
            var gate = new XcErrorGate(perCodeCooldownSec: 20, globalCooldownSec: 8);

            Assert.True(gate.TryAcquire("XC-1003", nowSec: 10.0));
            gate.ReleaseModal();
            Assert.False(gate.TryAcquire("XC-1003", nowSec: 11.0));

            gate.Reset();
            Assert.True(gate.TryAcquire("XC-1003", nowSec: 11.5));
        }
    }
}
