#nullable enable
namespace XC.Core.Api
{
    /// <summary>Opens module pages from outside the XC menu (inject in the menu context).</summary>
    public interface IXcPages
    {
        /// <summary>
        /// Opens the page directly from the game's main menu; closing it returns there
        /// (e.g. a module replacing a main menu button).
        /// </summary>
        void OpenFromMainMenu<TPage>() where TPage : XcPageFlowCoordinator;
    }
}
