using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace ControllerLogoffInstaller
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallWindow());
        }
    }

    internal sealed class InstallWindow : Form
    {
        private readonly ComboBox profiles = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        private readonly TextBox path = new TextBox { Dock = DockStyle.Fill, ReadOnly = true };
        private readonly Label result = new Label { Dock = DockStyle.Fill, AutoSize = true };

        public InstallWindow()
        {
            Text = "Controller Logoff 1.1.0 — vatSys installer";
            Font = SystemFonts.MessageBoxFont;
            ClientSize = new Size(670, 335);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 2, RowCount = 7 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            for (int i = 0; i < 6; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var intro = new Label { Text = "Close vatSys, select your active profile, then install.\r\nAdds a compact Logoff (UTC) box without enlarging the Connection window.", AutoSize = true, Margin = new Padding(0, 0, 0, 16) };
            layout.Controls.Add(intro, 0, 0); layout.SetColumnSpan(intro, 2);
            layout.Controls.Add(new Label { Text = "Detected profiles", AutoSize = true, Margin = new Padding(0, 0, 0, 5) }, 0, 1);
            layout.Controls.Add(profiles, 0, 2); layout.SetColumnSpan(profiles, 2);
            layout.Controls.Add(new Label { Text = "Selected profile / Plugins folder", AutoSize = true, Margin = new Padding(0, 12, 0, 5) }, 0, 3);
            layout.Controls.Add(path, 0, 4);
            var browse = new Button { Text = "Browse…", Dock = DockStyle.Fill };
            layout.Controls.Add(browse, 1, 4);
            var install = new Button { Text = "Install plugin", Width = 130, Height = 32, Margin = new Padding(0, 15, 0, 12) };
            layout.Controls.Add(install, 0, 5);
            layout.Controls.Add(result, 0, 6); layout.SetColumnSpan(result, 2);
            Controls.Add(layout);
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "vatSys Files", "Profiles");
            if (Directory.Exists(root))
            {
                foreach (string profile in Directory.GetDirectories(root).OrderBy(x => x)) profiles.Items.Add(profile);
                if (profiles.Items.Count > 0) profiles.SelectedIndex = 0;
            }
            profiles.SelectedIndexChanged += delegate { path.Text = profiles.SelectedItem as string ?? ""; result.Text = ""; };
            if (profiles.SelectedItem != null) path.Text = (string)profiles.SelectedItem;
            browse.Click += delegate
            {
                using (var dialog = new FolderBrowserDialog { Description = "Select your vatSys profile folder, or its Plugins folder.", ShowNewFolderButton = false })
                {
                    if (Directory.Exists(path.Text)) dialog.SelectedPath = path.Text;
                    if (dialog.ShowDialog(this) == DialogResult.OK) { path.Text = dialog.SelectedPath; result.Text = ""; }
                }
            };
            install.Click += delegate
            {
                install.Enabled = false;
                try { Install(); }
                catch (Exception ex) { result.ForeColor = Color.DarkRed; result.Text = "Installation failed: " + ex.Message; }
                finally { install.Enabled = true; }
            };
        }

        private void Install()
        {
            if (Process.GetProcessesByName("vatSys").Length != 0)
                throw new InvalidOperationException("Close vatSys, then click Install again.");
            if (!Directory.Exists(path.Text)) throw new InvalidOperationException("Choose your active vatSys profile folder first.");
            string selected = Path.GetFullPath(path.Text).TrimEnd(Path.DirectorySeparatorChar);
            string plugins;
            if (string.Equals(Path.GetFileName(selected), "Plugins", StringComparison.OrdinalIgnoreCase)) plugins = selected;
            else
            {
                if (!Directory.Exists(Path.Combine(selected, "Plugins")) && Directory.GetFiles(selected, "*.xml").Length == 0)
                    throw new InvalidOperationException("Choose an individual vatSys profile containing its XML files, or its Plugins folder.");
                plugins = Path.Combine(selected, "Plugins");
            }
            Directory.CreateDirectory(plugins);
            string target = Path.Combine(plugins, "ControllerLogoff.dll");
            // Detect this plugin by assembly identity, including renamed DLLs. Preserve all other plugins.
            foreach (string dll in Directory.GetFiles(plugins, "*.dll", SearchOption.AllDirectories))
            {
                if (string.Equals(Path.GetFullPath(dll), target, StringComparison.OrdinalIgnoreCase)) continue;
                string name;
                try { name = AssemblyName.GetAssemblyName(dll).Name; }
                catch (BadImageFormatException) { continue; }
                if (name == "ControllerLogoff") throw new InvalidOperationException("A second copy exists at " + dll + ". Remove that older copy before installing.");
            }
            byte[] payload;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ControllerLogoff.dll"))
            using (var memory = new MemoryStream())
            {
                if (stream == null) throw new InvalidOperationException("The embedded plugin is missing.");
                stream.CopyTo(memory); payload = memory.ToArray();
            }
            string temp = target + ".installing";
            try
            {
                File.WriteAllBytes(temp, payload);
                if (File.Exists(target)) File.Replace(temp, target, target + ".previous");
                else File.Move(temp, target);
                using (var sha = SHA256.Create())
                {
                    byte[] expected = sha.ComputeHash(payload);
                    byte[] actual = sha.ComputeHash(File.ReadAllBytes(target));
                    if (!expected.SequenceEqual(actual)) throw new IOException("Installed-file verification failed.");
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            result.ForeColor = Color.DarkGreen;
            result.Text = "Installed: " + target + "\r\nRestart vatSys and open Connection. Tools > Controller Logoff is also available.";
        }
    }
}
