using System;
using System.Collections.Generic;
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
        private readonly List<PlanEditor> editors = new List<PlanEditor>();
        private System.Threading.Timer startup;
        private System.Windows.Forms.Timer timer;
        private CustomToolStripMenuItem menu;
        private Form connectionWindow;
        private Form toolWindow;
        private PlanEditor connectionEditor;
        private Control nativeStatusPanel;
        private Rectangle nativeStatusBounds;
        private int initialized;
        private bool disposed;
        public string Name { get { return "Controller Logoff 1.1.0"; } }

        public ControllerLogoffPlugin()
        {
            bridge = new NetworkBridge(state);
            owner = Interlocked.CompareExchange(ref activeInstance, 1, 0) == 0;
            if (!owner) return;
            DiagnosticLog.Write("ControllerLogoff 1.1.0; vatSys " + typeof(Network).Assembly.GetName().Version + "; DLL " + GetType().Assembly.Location);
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
                var item = new ToolStripMenuItem("Controller Logoff");
                item.Click += delegate { OpenToolWindow(); };
                menu = new CustomToolStripMenuItem(CustomToolStripMenuItemWindowType.Main, CustomToolStripMenuItemCategory.Tools, item);
                MMI.AddCustomMenuItem(menu);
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
                if (menu != null) { MMI.RemoveCustomMenuItem(menu); menu.Item.Dispose(); menu = null; }
                Interlocked.Exchange(ref initialized, 0);
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (disposed) return;
            bridge.Refresh();
            if (bridge.Connected) state.ConnectionOpened();
            try { AttachConnectionWindow(); }
            catch (Exception ex) { DiagnosticLog.Write("Connection field unavailable; Tools remains available: " + ex.Message); }
            RefreshEditors();
        }

        private void OnConnected(object sender, EventArgs e)
        {
            state.ConnectionOpened();
            bridge.Refresh();
            MMI.InvokeOnGUI(RefreshEditors);
        }
        private void OnDisconnected(object sender, EventArgs e)
        {
            state.ConnectionClosed();
            MMI.InvokeOnGUI(RefreshEditors);
        }

        private PlanEditor CreateEditor(Font font, int inputLeft, int inputWidth, int fieldHeight, int rowHeight)
        {
            var editor = new PlanEditor(state, RefreshEditors, font, inputLeft, inputWidth, fieldHeight, rowHeight);
            editors.Add(editor);
            return editor;
        }

        private void RefreshEditors()
        {
            editors.RemoveAll(editor => editor.IsDisposed);
            foreach (PlanEditor editor in editors) editor.Synchronize();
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
            if (fieldTemplate == null || statusPanel == null || connectButton == null)
                throw new NotSupportedException("The compact Connection layout was not found.");
            Point fieldPosition = PositionInWindow(fieldTemplate, window);
            float scale = window.DeviceDpi / 96f;
            int left = statusPanel.Left;
            int inputLeft = fieldPosition.X - left;
            int inputWidth = Math.Max((int)Math.Round(80 * scale), TextRenderer.MeasureText("0000", fieldTemplate.Font).Width + 12);
            int rowHeight = Math.Max(statusPanel.Height, fieldTemplate.Height);
            int editorWidth = inputLeft + inputWidth + 2;
            int statusLeft = left + editorWidth + (int)Math.Round(14 * scale);
            int statusRight = Math.Min(statusPanel.Right, connectButton.Left - (int)Math.Round(6 * scale));
            if (inputLeft < 1 || statusRight - statusLeft < (int)Math.Round(140 * scale))
                throw new NotSupportedException("There is insufficient room for the compact logoff field in this Connection layout.");
            window.SuspendLayout();
            try
            {
                connectionEditor = CreateEditor(fieldTemplate.Font, inputLeft, inputWidth, fieldTemplate.Height, rowHeight);
                connectionEditor.Location = new Point(left, statusPanel.Top);
                nativeStatusPanel = statusPanel;
                nativeStatusBounds = statusPanel.Bounds;
                statusPanel.Bounds = new Rectangle(statusLeft, statusPanel.Top, statusRight - statusLeft, statusPanel.Height);
                window.Controls.Add(connectionEditor);
                connectionEditor.BringToFront();
                connectionWindow = window;
                DiagnosticLog.Write("Added native compact logoff field without resizing Connection or controller information.");
            }
            finally { window.ResumeLayout(true); }
        }

        private static Point PositionInWindow(Control control, Form window)
        {
            Point position = control.Location;
            for (Control parent = control.Parent; parent != null && parent != window; parent = parent.Parent)
                position.Offset(parent.Location);
            return position;
        }

        private void OpenToolWindow()
        {
            if (toolWindow != null && !toolWindow.IsDisposed)
            {
                toolWindow.Show(); toolWindow.BringToFront(); return;
            }
            Font font = MMI.eurofont_winsml ?? SystemFonts.MessageBoxFont;
            PlanEditor editor = CreateEditor(font, 130, 80, font.Height + 8, font.Height + 12);
            toolWindow = new Form
            {
                Text = "Controller Logoff", ClientSize = new Size(editor.Width + 8, editor.Height + 8),
                StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false, BackColor = editor.BackColor
            };
            editor.Location = new Point(4, 4);
            toolWindow.Controls.Add(editor);
            toolWindow.Show();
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
            if (menu != null) { MMI.RemoveCustomMenuItem(menu); menu.Item.Dispose(); }
            if (toolWindow != null && !toolWindow.IsDisposed) toolWindow.Dispose();
            if (connectionWindow != null && !connectionWindow.IsDisposed)
            {
                if (connectionEditor != null) connectionEditor.Dispose();
                if (nativeStatusPanel != null && !nativeStatusPanel.IsDisposed) nativeStatusPanel.Bounds = nativeStatusBounds;
            }
            Interlocked.Exchange(ref activeInstance, 0);
        }
    }
}
