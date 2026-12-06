using System;
using System.ComponentModel.Composition;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using vatsys;
using vatsys.Plugin;

namespace ControllerLogoff
{
    [Export(typeof(IPlugin))]
    public sealed class ControllerLogoffPlugin : IPlugin, IDisposable
    {
        private static int activeInstance;
        private readonly bool owner;
        private readonly PlanState state = new PlanState();
        private readonly NetworkBridge bridge;
        private System.Threading.Timer startup;
        private System.Windows.Forms.Timer timer;
        private PlanEditor connectionEditor;
        private int initialized;
        private bool disposed;
        public string Name { get { return "Controller Logoff 1.1.2"; } }

        public ControllerLogoffPlugin()
        {
            bridge = new NetworkBridge(state);
            owner = Interlocked.CompareExchange(ref activeInstance, 1, 0) == 0;
            if (!owner) return;
            DiagnosticLog.Write("ControllerLogoff 1.1.2; vatSys " + typeof(Network).Assembly.GetName().Version + "; DLL " + GetType().Assembly.Location);
            startup = new System.Threading.Timer(delegate
            {
                if (disposed) return;
                try { MMI.InvokeOnGUI(Initialize); }
                catch (Exception ex) { DiagnosticLog.Write("Startup: " + ex.Message); }
            }, null, 500, 1000);
        }

        private void Initialize()
        {
            if (disposed || Interlocked.CompareExchange(ref initialized, 1, 0) != 0) return;
            try
            {
                Network.Connected += OnConnected;
                Network.Disconnected += OnDisconnected;
                Application.ApplicationExit += OnApplicationExit;
                timer = new System.Windows.Forms.Timer { Interval = 1000 };
                timer.Tick += OnTick;
                timer.Start();
                OnTick(this, EventArgs.Empty);
                if (startup != null) startup.Dispose();
                startup = null;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write("Initialization: " + ex.GetType().Name + ": " + ex.Message);
                if (timer != null) { timer.Dispose(); timer = null; }
                Network.Connected -= OnConnected;
                Network.Disconnected -= OnDisconnected;
                Application.ApplicationExit -= OnApplicationExit;
                Interlocked.Exchange(ref initialized, 0);
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (disposed) return;
            bridge.Refresh();
            if (bridge.Connected) state.ConnectionOpened();
            try { AttachConnectionWindow(); }
            catch (Exception ex) { DiagnosticLog.Write("Connection field unavailable: " + ex.Message); }
            RefreshEditor();
        }

        private void OnConnected(object sender, EventArgs e)
        {
            state.ConnectionOpened();
            bridge.Refresh();
            MMI.InvokeOnGUI(RefreshEditor);
        }
        private void OnDisconnected(object sender, EventArgs e)
        {
            state.ConnectionClosed();
            MMI.InvokeOnGUI(RefreshEditor);
        }

        private void RefreshEditor()
        {
            if (connectionEditor != null && !connectionEditor.IsDisposed) connectionEditor.Synchronize();
        }

        private void AttachConnectionWindow()
        {
            if (connectionEditor != null && !connectionEditor.IsDisposed) return;
            FieldInfo field = typeof(MMI).GetField("ConnectWindow", BindingFlags.Static | BindingFlags.NonPublic);
            Form window = field == null ? null : field.GetValue(null) as Form;
            if (window == null || window.IsDisposed) return;
            if (window.Controls.Find("ControllerLogoffEditor", true).Length != 0) return;
            Control fieldTemplate = window.Controls.Find("PasswordField", true).FirstOrDefault();
            Control statusPanel = window.Controls.Find("ErrorPanel", true).FirstOrDefault();
            Control connectButton = window.Controls.Find("ConnectButton", true).FirstOrDefault();
            Label statusLabel = statusPanel?.Controls["ErrorLabel"] as Label;
            if (fieldTemplate == null || statusLabel == null || connectButton == null ||
                statusPanel.Parent != window || connectButton.Parent != window)
                throw new NotSupportedException("The compact Connection layout was not found.");
            connectionEditor = AttachEditor(window, fieldTemplate, statusLabel, connectButton);
        }

        private PlanEditor AttachEditor(Form window, Control fieldTemplate, Label statusLabel, Control connectButton)
        {
            Control panel = statusLabel.Parent;
            int inputLeft = PositionInWindow(fieldTemplate, window).X - panel.Left;
            int inputWidth = Math.Max(fieldTemplate.Width * 2 / 5, TextRenderer.MeasureText("0000", fieldTemplate.Font).Width + 12);
            int editorWidth = inputLeft + inputWidth;
            int gap = Math.Max(0, connectButton.Left - panel.Right);
            int statusLeft = panel.Left + editorWidth + gap;
            int statusWidth = connectButton.Left - gap - statusLeft;
            if (inputLeft < 1 || statusWidth < TextRenderer.MeasureText("Disconnected", statusLabel.Font).Width)
                throw new NotSupportedException("There is insufficient room for the logoff field in this Connection layout.");

            // ErrorPanel is a FlowLayoutPanel. Keep the editor on the form so the host
            // never wraps the editor or the native status label into a second line.
            var editor = new PlanEditor(state, fieldTemplate.Font, inputLeft, inputWidth,
                fieldTemplate.Height, new Size(editorWidth, connectButton.Height));
            editor.Location = new Point(panel.Left, connectButton.Top);
            var originalPanelBounds = panel.Bounds;
            var originalBounds = statusLabel.Bounds;
            var originalAnchor = statusLabel.Anchor;
            var originalDock = statusLabel.Dock;
            var originalAlign = statusLabel.TextAlign;
            var originalMargin = statusLabel.Margin;
            bool originalAutoSize = statusLabel.AutoSize;
            LayoutEventHandler fitStatus = delegate
            {
                if (statusLabel.Bounds != panel.DisplayRectangle)
                    statusLabel.Bounds = panel.DisplayRectangle;
            };
            editor.Disposed += delegate
            {
                panel.Layout -= fitStatus;
                if (window.Disposing || panel.IsDisposed || panel.Disposing || statusLabel.IsDisposed) return;
                panel.SuspendLayout();
                try
                {
                    panel.Bounds = originalPanelBounds;
                    statusLabel.Margin = originalMargin;
                    statusLabel.Dock = originalDock;
                    if (originalDock == DockStyle.None) statusLabel.Anchor = originalAnchor;
                    statusLabel.Bounds = originalBounds;
                    statusLabel.TextAlign = originalAlign;
                    statusLabel.AutoSize = originalAutoSize;
                }
                finally { panel.ResumeLayout(true); }
            };

            window.SuspendLayout();
            panel.SuspendLayout();
            try
            {
                panel.Bounds = new Rectangle(statusLeft, connectButton.Top, statusWidth, connectButton.Height);
                statusLabel.AutoSize = false;
                statusLabel.Dock = DockStyle.None;
                statusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                statusLabel.Margin = Padding.Empty;
                statusLabel.TextAlign = ContentAlignment.MiddleCenter;
                if (string.IsNullOrEmpty(statusLabel.Text))
                    statusLabel.Text = connectButton.Text == "Disconnect" ? "Connected" : "Disconnected";
                statusLabel.Bounds = panel.DisplayRectangle;
                panel.Layout += fitStatus;
                window.Controls.Add(editor);
                editor.BringToFront();
            }
            catch
            {
                editor.Dispose();
                throw;
            }
            finally
            {
                panel.ResumeLayout(true);
                window.ResumeLayout(true);
            }
            return editor;
        }

        private static Point PositionInWindow(Control control, Form window)
        {
            Point position = control.Location;
            for (Control parent = control.Parent; parent != null && parent != window; parent = parent.Parent)
                position.Offset(parent.Location);
            return position;
        }

        public void OnFDRUpdate(FDP2.FDR updated) { }
        public void OnRadarTrackUpdate(RDP.RadarTrack updated) { }
        private void OnApplicationExit(object sender, EventArgs e) { Dispose(); }

        public void Dispose()
        {
            if (!owner || disposed) return;
            disposed = true;
            if (startup != null) startup.Dispose();
            if (timer != null) { timer.Stop(); timer.Dispose(); }
            Network.Connected -= OnConnected;
            Network.Disconnected -= OnDisconnected;
            Application.ApplicationExit -= OnApplicationExit;
            bridge.Dispose();
            if (connectionEditor != null) connectionEditor.Dispose();
            Interlocked.Exchange(ref activeInstance, 0);
        }
    }
}
