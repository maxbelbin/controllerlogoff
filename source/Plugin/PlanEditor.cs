using System;
using System.Drawing;
using System.Windows.Forms;
using vatsys;

namespace ControllerLogoff
{
    internal sealed class PlanEditor : UserControl
    {
        private readonly PlanState state;
        private readonly Action changed;
        private readonly TextField input;
        private readonly TextLabel label;
        private readonly int inputLeft;
        private readonly int inputWidth;
        private LogoffPlan seenPlan;
        private bool synchronizing;

        internal PlanEditor(PlanState state, Action changed, Font fieldFont,
            int inputLeft, int inputWidth, int fieldHeight, int rowHeight)
        {
            this.state = state;
            this.changed = changed;
            this.inputLeft = inputLeft;
            this.inputWidth = inputWidth;
            Name = "ControllerLogoffEditor";
            Margin = Padding.Empty;
            Padding = Padding.Empty;
            BackColor = Colours.GetColour(Colours.Identities.WindowBackground);
            Size = new Size(inputLeft + inputWidth + 2, rowHeight);
            label = new TextLabel
            {
                Text = "Logoff (UTC)", HasBorder = false, InteractiveText = false,
                AutoSize = false, TextAlign = ContentAlignment.MiddleRight,
                Font = fieldFont, BackColor = BackColor, TabStop = false
            };
            input = new TextField
            {
                Name = "LogoffTime", AccessibleName = "Planned logoff time in UTC, HHMM",
                Font = fieldFont, NumericCharOnly = true, OctalOnly = false, TakesReturn = true,
                MaxLength = 4, Multiline = false, AutoSize = false,
                Width = inputWidth, Height = fieldHeight, TabIndex = 0
            };
            Controls.Add(label);
            Controls.Add(input);
            Synchronize();
            input.TextChanged += OnInputChanged;
            input.OnReturn += delegate { input.SelectAll(); };
            PerformLayout();
        }

        private void OnInputChanged(object sender, EventArgs e)
        {
            if (synchronizing) return;
            bool valid = state.ApplyDraft(input.Text, DateTimeOffset.UtcNow);
            seenPlan = state.Plan;
            input.ErrorMode(!valid && input.TextLength == 4);
            changed();
        }

        internal void Synchronize()
        {
            LogoffPlan plan = state.Plan;
            if (ReferenceEquals(plan, seenPlan)) return;
            seenPlan = plan;
            synchronizing = true;
            input.Text = plan == null ? "" : plan.NetworkTime;
            input.ErrorMode(false);
            synchronizing = false;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (label == null || input == null) return;
            label.Bounds = new Rectangle(0, 0, Math.Max(0, inputLeft - 6), Height);
            input.Location = new Point(inputLeft, Math.Max(0, (Height - input.Height) / 2));
            input.Width = inputWidth;
        }
    }
}
