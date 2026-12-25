using System.IO.Pipes;
using System.Security.Principal;

namespace OddClipboard.Services;

internal static partial class SingleInstance
{
    /// <summary>This user, or the administrators, when it was started as one of them. command/src/win.rs has the same rule.</summary>
    static partial void CheckOwner(NamedPipeClientStream pipe, ref bool isOurs)
    {
        using var me = WindowsIdentity.GetCurrent();
        isOurs = pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner
            && (owner == me.User || owner == me.Owner || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
    }
}
