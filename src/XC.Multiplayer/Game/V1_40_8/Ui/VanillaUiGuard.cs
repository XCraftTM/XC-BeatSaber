#nullable enable
namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// True while the XC lobby shows vanilla view controllers that normally talk to the
    /// (disconnected) vanilla multiplayer session. Patches use it to skip that code.
    /// </summary>
    internal sealed class VanillaUiGuard
    {
        public bool XcLobbyActive { get; set; }
    }
}
