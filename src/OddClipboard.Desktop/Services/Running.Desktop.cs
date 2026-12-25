namespace OddClipboard.Services;

internal sealed partial class Running
{
    partial void AddToMenu()
    {
        if (!Platform.Systems.UsesStandIn)
            StartEntry.AddToMenu();
    }
}
