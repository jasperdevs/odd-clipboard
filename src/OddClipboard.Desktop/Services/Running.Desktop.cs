using System.Runtime.InteropServices;

namespace OddClipboard.Services;

internal sealed partial class Running
{
    private PosixSignalRegistration? _ends;

    partial void AddToMenu()
    {
        // How a session tells programs that it ends. The history may have to be deleted before.
        _ends = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal =>
        {
            signal.Cancel = true;
            OnWindows(Quit);
        });
        if (!Platform.Systems.UsesStandIn)
            StartEntry.AddToMenu();
    }
}
