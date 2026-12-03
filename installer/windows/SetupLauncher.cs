using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

internal static class SetupLauncher {
    [STAThread]
    private static void Main() {
        try {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            string wizard = Path.Combine(root, "Setup-Wizard.ps1");
            var start = new ProcessStartInfo(powershell, "-NoProfile -ExecutionPolicy Bypass -File \"" + wizard + "\"");
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.WorkingDirectory = root;
            Process.Start(start);
        } catch (Exception error) {
            MessageBox.Show("Could not start the setup wizard: " + error.Message, "JungleDesktop setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
