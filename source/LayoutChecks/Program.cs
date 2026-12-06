using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace ControllerLogoff.LayoutChecks
{
    internal static class Program
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [STAThread]
        private static void Main(string[] args)
        {
            string hostDir = Path.GetFullPath(args.Single());
            // The plugin normally runs inside vatSys. This standalone test must resolve
            // the same host assemblies when the CLR loads the plugin into its own context.
            AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
            {
                string name = new AssemblyName(request.Name).Name;
                string path = Path.Combine(hostDir, name == "vatSys" ? "vatSys.exe" : name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            var host = Assembly.LoadFrom(Path.Combine(hostDir, "vatSys.exe"));
            var windowType = host.GetType("vatsys.ConnectWindow", true);
            CheckRow(windowType, 1f, "Connect", "Disconnected");
            CheckRow(windowType, 1.5f, "Disconnect", "Connected");
            Console.WriteLine("Passed native Connection window layout checks.");
        }

        private static void CheckRow(Type windowType, float scale, string buttonText, string initialStatus)
        {
            // Initialise the real designer without constructing or subscribing a VATSIM session.
            using (var window = (Form)FormatterServices.GetUninitializedObject(windowType))
            {
                windowType.BaseType.GetConstructor(Instance, null, Type.EmptyTypes, null).Invoke(window, null);
                windowType.GetMethod("InitializeComponent", Instance).Invoke(window, null);
                var onVisible = windowType.GetMethod("ConnectWindow_VisibleChanged", Instance);
                window.VisibleChanged -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), window, onVisible);
                window.StartPosition = FormStartPosition.Manual;
                window.Location = new Point(8, 8);
                window.ShowInTaskbar = false;
                window.Opacity = 0;
                window.Show();
                if (scale != 1f)
                {
                    // Windows limits top-level window sizes to the display. Choose the
                    // largest requested quarter-step that fits the test desktop.
                    Size desktop = Screen.FromControl(window).WorkingArea.Size;
                    float fit = Math.Min((desktop.Width - 16f) / window.Width,
                        (desktop.Height - 16f) / window.Height);
                    scale = Math.Max(1f, Math.Min(scale, (float)Math.Floor(fit * 4f) / 4f));
                    Size originalSize = window.ClientSize;
                    window.Scale(new SizeF(scale, scale));
                    window.ClientSize = new Size((int)Math.Round(originalSize.Width * scale),
                        (int)Math.Round(originalSize.Height * scale));
                    window.PerformLayout();
                }

                Console.WriteLine($"Checking the native Connection window at {scale}x, client {window.ClientSize}.");
                var flow = (FlowLayoutPanel)window.Controls.Find("ErrorPanel", true).Single();
                var label = (Label)flow.Controls["ErrorLabel"];
                var field = window.Controls.Find("PasswordField", true).Single();
                var button = window.Controls.Find("ConnectButton", true).Single();
                Require(window.ClientRectangle.Contains(BoundsInWindow(button, window)),
                    $"Native button {BoundsInWindow(button, window)} outside test viewport {window.ClientRectangle} at {scale}x.");
                button.Text = buttonText;
                var originalPanel = flow.Bounds;
                var originalAlignment = label.TextAlign;
                var originalMargin = label.Margin;
                Require(label.Text.Length == 0, "Expected the designer's initially empty status.");

                var pluginType = typeof(ControllerLogoffPlugin);
                var plugin = FormatterServices.GetUninitializedObject(pluginType);
                pluginType.GetField("state", Instance).SetValue(plugin, new PlanState());
                var attach = pluginType.GetMethod("AttachEditor", Instance);
                using (var editor = (Control)attach.Invoke(plugin, new object[] { window, field, label, button }))
                {
                    Require(label.Text == initialStatus, "Initial connection status is missing or incorrect.");
                    var input = editor.Controls["LogoffTime"];
                    var caption = editor.Controls.OfType<Label>().Single();
                    foreach (string text in new[] { "Connected", "Disconnected" })
                    {
                        label.Text = text;
                        window.PerformLayout();
                        flow.PerformLayout();
                        var status = BoundsInWindow(label, window);
                        var time = BoundsInWindow(input, window);
                        var action = BoundsInWindow(button, window);
                        var title = BoundsInWindow(caption, window);
                        Require(window.ClientRectangle.Contains(title) && window.ClientRectangle.Contains(time) &&
                            window.ClientRectangle.Contains(status) && window.ClientRectangle.Contains(action),
                            $"Viewport {window.ClientRectangle} at {scale}x, caption {title}, UTC {time}, status {status}, button {action}.");
                        Require(BoundsInWindow(editor, window).Contains(time) && BoundsInWindow(editor, window).Contains(title)
                            && BoundsInWindow(flow, window).Contains(status), "A control is clipped by its parent.");
                        Require(time.Width > 0 && title.Right <= time.Left && time.Right <= status.Left && status.Right <= action.Left,
                            "Bottom row controls overlap.");
                        Require(label.TextAlign == ContentAlignment.MiddleCenter && TextRenderer.MeasureText(text, label.Font).Width <= status.Width,
                            "Status text does not fit or is misaligned.");
                        Require(Math.Abs(status.Left + status.Right - time.Right - action.Left) <= 2 &&
                            Math.Abs(status.Top + status.Bottom - action.Top - action.Bottom) <= 2 &&
                            Math.Abs(time.Top + time.Bottom - action.Top - action.Bottom) <= 2,
                            "The status or UTC field is off centre.");
                    }
                }
                Require(flow.Bounds == originalPanel && flow.Controls.Count == 1 && label.Parent == flow && label.AutoSize &&
                    label.Margin == originalMargin && label.TextAlign == originalAlignment && label.Text == "Disconnected",
                    "Detaching the plugin changed the native status layout or text.");
            }
        }

        private static Rectangle BoundsInWindow(Control control, Form window)
        {
            return window.RectangleToClient(control.Parent.RectangleToScreen(control.Bounds));
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
