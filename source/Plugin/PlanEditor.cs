using System;
using System.Drawing;
using System.Windows.Forms;
using vatsys;

namespace ControllerLogoff
{
    internal sealed class PlanEditor : Panel
    {
        private readonly PlanState state;
        private readonly TextField input;
        private LogoffPlan seenPlan;
        private bool synchronizing;

        internal PlanEditor(PlanState state, Font fieldFont,
            int inputLeft, int inputWidth, int fieldHeight, Size size)
        {
            this.state = state;
            Name = "ControllerLogoffEditor";
            Margin = Padding.Empty;
            Padding = Padding.Empty;
            BackColor = Colours.GetColour(Colours.Identities.WindowBackground);
            Size = size;
            Dock = DockStyle.Left;
            var label = new TextLabel
            {
                Text = "Logoff (UTC)", HasBorder = false, InteractiveText = false,
                AutoSize = false, TextAlign = ContentAlignment.MiddleRight,
                Bounds = new Rectangle(0, 0, Math.Max(0, inputLeft - 6), Height),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left,
                Font = fieldFont, BackColor = BackColor, TabStop = false
            };
            input = new TextField
            {
                Name = "LogoffTime", AccessibleName = "Planned logoff time in UTC, HHMM",
                Font = fieldFont, NumericCharOnly = true, OctalOnly = false, TakesReturn = true,
                MaxLength = 4, Multiline = false, AutoSize = false,
                Bounds = new Rectangle(inputLeft, (Height - fieldHeight) / 2, inputWidth, fieldHeight),
                Anchor = AnchorStyles.Left, TabIndex = 0
            };
            Controls.Add(label);
            Controls.Add(input);
            Synchronize();
            input.TextChanged += OnInputChanged;
            input.OnReturn += delegate { input.SelectAll(); };
        }

        private void OnInputChanged(object sender, EventArgs e)
        {
            if (synchronizing) return;
            bool valid = state.ApplyDraft(input.Text, DateTimeOffset.UtcNow);
            seenPlan = state.Plan;
            input.ErrorMode(!valid && input.TextLength == 4);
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
    }
}
