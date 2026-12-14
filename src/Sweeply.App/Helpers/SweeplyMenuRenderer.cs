using System.Drawing;
using System.Windows.Forms;

namespace Sweeply.App.Helpers
{
    /// <summary>Ciemny wyglad menu zasobnika (ContextMenuStrip) zgodny z paleta Sweeply.</summary>
    public class SweeplyColorTable : ProfessionalColorTable
    {
        private static readonly Color Bg = Color.FromArgb(0x1B, 0x24, 0x33);
        private static readonly Color Hover = Color.FromArgb(0x2E, 0x3C, 0x54);
        private static readonly Color Line = Color.FromArgb(0x2A, 0x37, 0x50);

        public override Color ToolStripDropDownBackground => Bg;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Line;
    }

    public class SweeplyMenuRenderer : ToolStripProfessionalRenderer
    {
        public SweeplyMenuRenderer() : base(new SweeplyColorTable()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item.ForeColor == SystemColors.ControlText || e.Item.ForeColor == Color.Empty)
                e.TextColor = Color.FromArgb(0xEE, 0xF3, 0xFA);
            base.OnRenderItemText(e);
        }

        public static ContextMenuStrip Create()
        {
            return new ContextMenuStrip
            {
                Renderer = new SweeplyMenuRenderer(),
                BackColor = Color.FromArgb(0x1B, 0x24, 0x33),
                ForeColor = Color.FromArgb(0xEE, 0xF3, 0xFA),
                ShowImageMargin = false,
                Font = new Font("Segoe UI", 9.5f),
                Padding = new Padding(4)
            };
        }
    }
}
