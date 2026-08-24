// ---------------------------------------------------------------------------
// NetGuard - Admin.cs  (Stage 16)
// Elevation helpers. Firewall changes need administrator rights, so the app
// offers a friendly bilingual "restart with permission" flow instead of a
// silent UAC demand. View-only mode remains available without elevation.
// ---------------------------------------------------------------------------

using System;
using System.Diagnostics;
using System.Security.Principal;

namespace NetGuard.Core
{
    public static class Admin
    {
        public static bool IsElevated()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal p = new WindowsPrincipal(id);
                return p.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Relaunch this exe with the UAC "runas" verb. Returns true if the
        /// elevated process actually started (caller should then exit).</summary>
        public static bool TryElevateRestart()
        {
            try
            {
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(exe)) return false;
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                return true;
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                // 1223 = user pressed "No" on the UAC dialog
                Log.Warn("Elevation declined (native error " + ex.NativeErrorCode + ")");
                return false;
            }
            catch (Exception ex)
            {
                Log.Error("Elevation restart failed", ex);
                return false;
            }
        }
    }
}
