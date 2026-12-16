using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WmsNative
{
    public enum ButtonKind
    {
        Primary,
        Secondary,
        Ghost,
        DangerGhost
    }

    public class NavItem : Control
    {
        private bool _active;
        private bool _hover;
        public string IconName { get; set; }

        public bool Active
        {
            get { return _active; }
            set
            {
                _active = value;
                Invalidate();
            }
        }

        public NavItem(string text, string icon)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Text = text;
            IconName = icon;
            Height = 46;
            Cursor = Cursors.Hand;
            TabStop = true;
            BackColor = Theme.Rail;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            g.Clear(Theme.Rail);
            var rect = new RectangleF(0.5f, 2.5f * s, Width - 1f, Height - 5f * s);
            Color fill = _active ? Theme.RailActive : (_hover ? Theme.RailHover : Theme.Rail);
            if (fill != Theme.Rail)
            {
                using (var path = Gfx.Round(rect, 9f * s))
                using (var brush = new SolidBrush(fill))
                {
                    g.FillPath(brush, path);
                }
            }
            if (Focused && ShowFocusCues)
            {
                using (var path = Gfx.Round(rect, 9f * s))
                using (var pen = new Pen(Color.FromArgb(150, Theme.Accent), 2f))
                {
                    g.DrawPath(pen, path);
                }
            }
            Color fore = _active ? Theme.RailActiveText : Theme.RailText;
            bool compact = Width < (int)Math.Round(210f * s);
            float iconSize = (compact ? 18f : 20f) * s;
            float iconX = (compact ? 10f : 16f) * s;
            Icons.Draw(g, IconName, new RectangleF(iconX, (Height - iconSize) / 2f, iconSize, iconSize), fore, 2f);
            float textX = (compact ? 36f : 48f) * s;
            TextRenderer.DrawText(g, Text, Theme.BodyStrong,
                new Rectangle((int)Math.Round(textX), 0, Math.Max(10, Width - (int)Math.Round(textX + 6f * s)), Height),
                fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    public class SoftButton : Control
    {
        private bool _hover;
        private bool _down;
        private ButtonKind _kind;
        public string IconName { get; set; }

        public ButtonKind Kind
        {
            get { return _kind; }
            set
            {
                _kind = value;
                Invalidate();
            }
        }

        public SoftButton(string text, ButtonKind kind, string icon)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Text = text;
            _kind = kind;
            IconName = icon;
            Height = 44;
            Cursor = Cursors.Hand;
            TabStop = true;
            Font = Theme.BodyStrong;
        }

        public int MeasureWidth()
        {
            int w = TextRenderer.MeasureText(Text, Font, new Size(4000, Math.Max(20, Height)), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Ui.Scale(36);
            if (!string.IsNullOrEmpty(IconName)) w += Ui.Scale(26);
            return w;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _down = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _down = true;
            Focus();
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _down = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            Color bg = Theme.Surface;
            if (Parent != null && Parent.BackColor != Color.Transparent && Parent.BackColor.A > 0)
            {
                bg = Parent.BackColor;
            }
            g.Clear(bg);

            Color fill = Color.Transparent;
            Color border = Color.Transparent;
            Color fore = Theme.Ink;

            switch (_kind)
            {
                case ButtonKind.Primary:
                    fill = _down ? Theme.AccentPress : (_hover ? Theme.AccentHover : Theme.Accent);
                    fore = Color.White;
                    break;
                case ButtonKind.Secondary:
                    fill = _down ? Theme.AccentSoft : (_hover ? Theme.SurfaceTint : Theme.Surface);
                    border = Theme.InputBorder;
                    fore = Theme.Ink;
                    break;
                case ButtonKind.Ghost:
                    fill = _hover ? Theme.SurfaceTint : Color.Transparent;
                    fore = Theme.Muted;
                    break;
                case ButtonKind.DangerGhost:
                    fill = _hover ? Theme.DangerSoft : Color.Transparent;
                    fore = Theme.Danger;
                    break;
            }

            if (!Enabled)
            {
                fill = _kind == ButtonKind.Primary ? Gfx.Blend(Theme.Accent, bg, 0.6f) : fill;
                fore = Gfx.Blend(fore, bg, 0.55f);
            }

            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Color effectiveBorder = (bg.GetBrightness() < 0.35f && _kind == ButtonKind.Secondary)
                ? Color.Transparent
                : border;
            Gfx.FillRoundedRectSS(g, rect, 9f * s, fill, effectiveBorder, 1f);

            if (Focused && ShowFocusCues)
            {
                var ring = new RectangleF(2.5f, 2.5f, Width - 5f, Height - 5f);
                using (var path = Gfx.Round(ring, 7f * s))
                using (var pen = new Pen(_kind == ButtonKind.Primary ? Color.FromArgb(200, 255, 255, 255) : Theme.Accent, 1.5f))
                {
                    g.DrawPath(pen, path);
                }
            }

            var textSize = TextRenderer.MeasureText(g, Text, Font, new Size(4000, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            bool hasIcon = !string.IsNullOrEmpty(IconName);
            int iconGap = (int)Math.Round(26f * s);
            int contentWidth = textSize.Width + (hasIcon ? iconGap : 0);
            int startX = Math.Max((int)Math.Round(10f * s), (Width - contentWidth) / 2);
            if (hasIcon)
            {
                float iconSize = 18f * s;
                Icons.Draw(g, IconName, new RectangleF(startX, (Height - iconSize) / 2f, iconSize, iconSize), fore, 2.1f);
                startX += iconGap;
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(startX, 0, Math.Max(10, Width - startX - (int)Math.Round(8f * s)), Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    public class SoftInput : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private bool _focused;
        private string _placeholder = "";
        public TextBox Box { get; private set; }
        public string IconName { get; set; }

        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? "";
                ApplyPlaceholder();
            }
        }

        public SoftInput(string icon)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            IconName = icon;
            BackColor = Theme.Surface;
            Box = new TextBox
            {
                BorderStyle = BorderStyle.None,
                Font = Theme.Body,
                BackColor = Theme.Surface,
                ForeColor = Theme.Ink
            };
            Box.GotFocus += (s, e) =>
            {
                _focused = true;
                if (Box.Text == "0") Box.Text = "";
                Invalidate();
            };
            Box.KeyPress += (s, e) =>
            {
                if (Box.Text == "0" && char.IsDigit(e.KeyChar))
                {
                    Box.Text = e.KeyChar == '0' ? "" : e.KeyChar.ToString();
                    Box.SelectionStart = Box.Text.Length;
                    e.Handled = true;
                }
            };
            Box.LostFocus += (s, e) => { _focused = false; Invalidate(); };
            Box.HandleCreated += (s, e) =>
            {
                ApplyPlaceholder();
                LayoutBox();
            };
            Controls.Add(Box);
            Height = 44;
            LayoutBox();
        }

        public override string Text
        {
            get { return Box.Text; }
            set { Box.Text = value; }
        }

        public override bool Focused
        {
            get { return Box.Focused; }
        }

        private void ApplyPlaceholder()
        {
            if (Box != null && Box.IsHandleCreated)
            {
                SendMessage(Box.Handle, 0x1501, new IntPtr(1), _placeholder);
            }
        }

        private void LayoutBox()
        {
            if (Box == null) return;
            int left = Ui.Scale(string.IsNullOrEmpty(IconName) ? 14 : 40);
            int right = Ui.Scale(14);
            int h = Box.Height;
            Box.SetBounds(left, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - left - right), h);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Box.Focus();
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            Color bg = Theme.Surface;
            if (Parent != null && Parent.BackColor != Color.Transparent && Parent.BackColor.A > 0)
            {
                bg = Parent.BackColor;
            }
            g.Clear(bg);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (_focused) rect.Inflate(-0.5f, -0.5f);
            using (var path = Gfx.Round(rect, 8f * s))
            {
                using (var brush = new SolidBrush(Theme.Surface)) g.FillPath(brush, path);
                using (var pen = new Pen(_focused ? Theme.Accent : Theme.InputBorder, _focused ? 2f : 1f)) g.DrawPath(pen, path);
            }
            if (!string.IsNullOrEmpty(IconName))
            {
                float iconSize = 18f * s;
                Icons.Draw(g, IconName, new RectangleF(14f * s, (Height - iconSize) / 2f, iconSize, iconSize), _focused ? Theme.Accent : Theme.Faint, 2f);
            }
        }
    }

    public class SoftSelect : Control
    {
        private int _selected = -1;
        private bool _hover;
        private bool _open;
        private ToolTip _tip;
        public readonly List<ComboBoxItem> Items = new List<ComboBoxItem>();
        public string Placeholder { get; set; }
        public event EventHandler SelectedIndexChanged;

        public SoftSelect()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Height = 44;
            Cursor = Cursors.Hand;
            TabStop = true;
            Placeholder = "Chưa có dữ liệu";
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                int next = (value >= 0 && value < Items.Count) ? value : -1;
                if (next == _selected)
                {
                    Invalidate();
                    return;
                }
                _selected = next;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public ComboBoxItem SelectedItem
        {
            get { return (_selected >= 0 && _selected < Items.Count) ? Items[_selected] : null; }
        }

        public void ClearItems()
        {
            Items.Clear();
            _selected = -1;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            var sel = SelectedItem;
            string tipText = sel != null ? (sel.Text ?? "") : "";
            if (!string.IsNullOrEmpty(tipText))
            {
                if (_tip == null) _tip = new ToolTip();
                _tip.SetToolTip(this, tipText);
            }
            else if (_tip != null)
            {
                _tip.SetToolTip(this, "");
            }
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!Enabled) return;
            Focus();
            if (!_open) ShowPopup();
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Enabled) return;
            if (e.KeyCode == Keys.Down && _selected < Items.Count - 1) SelectedIndex = _selected + 1;
            else if (e.KeyCode == Keys.Up && _selected > 0) SelectedIndex = _selected - 1;
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) ShowPopup();
            base.OnKeyDown(e);
        }

        private void ShowPopup()
        {
            if (!Enabled || Items.Count == 0) return;
            int rowHeight = Ui.Scale(44);
            var list = new ListBox
            {
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = rowHeight,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface,
                IntegralHeight = false,
                Font = Theme.Body
            };
            foreach (var it in Items) list.Items.Add(it);
            int rows = Math.Min(Items.Count, 7);
            int scrollW = Items.Count > rows ? SystemInformation.VerticalScrollBarWidth : 0;
            int maxItemW = Math.Max(Width, Ui.Scale(220));
            for (int idx = 0; idx < Items.Count; idx++)
            {
                string txt = Items[idx] != null ? (Items[idx].Text ?? "") : "";
                int tw = TextRenderer.MeasureText(txt, Theme.BodyStrong, new Size(4000, rowHeight), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Ui.Scale(60) + scrollW;
                if (tw > maxItemW) maxItemW = tw;
            }
            var wa = Screen.FromControl(this).WorkingArea;
            int maxPopupW = Math.Max(Width, Math.Min(wa.Width - Ui.Scale(32), Ui.Scale(620)));
            int popupW = Math.Min(maxItemW, maxPopupW);
            list.Size = new Size(popupW, rows * rowHeight);
            if (_selected >= 0) list.TopIndex = Math.Max(0, _selected - 3);
            int hover = -1;
            list.MouseMove += (s, ev) =>
            {
                int i = list.IndexFromPoint(ev.Location);
                if (i != hover)
                {
                    hover = i;
                    list.Invalidate();
                }
            };
            list.DrawItem += (s, ev) =>
            {
                if (ev.Index < 0) return;
                var g = ev.Graphics;
                Gfx.Smooth(g);
                bool isSel = ev.Index == _selected;
                bool isHover = ev.Index == hover;
                using (var brush = new SolidBrush(isHover ? Theme.AccentSoft : Theme.Surface)) g.FillRectangle(brush, ev.Bounds);
                var text = Items[ev.Index].Text;
                TextRenderer.DrawText(g, text, isSel ? Theme.BodyStrong : Theme.Body, new Rectangle(ev.Bounds.X + 14, ev.Bounds.Y, ev.Bounds.Width - 48, ev.Bounds.Height), Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                if (isSel) Icons.Draw(g, "check", new RectangleF(ev.Bounds.Right - 32, ev.Bounds.Y + (ev.Bounds.Height - 16) / 2f, 16, 16), Theme.Accent, 2.4f);
            };
            var borderBox = new Panel
            {
                Size = new Size(list.Width + 2, list.Height + 2),
                Padding = new Padding(1),
                BackColor = Theme.InputBorder
            };
            list.Location = new Point(1, 1);
            borderBox.Controls.Add(list);
            var host = new ToolStripControlHost(borderBox)
            {
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                AutoSize = false,
                Size = borderBox.Size
            };
            var drop = new ToolStripDropDown
            {
                Padding = Padding.Empty,
                Renderer = new PopupRenderer(),
                DropShadowEnabled = true
            };
            drop.Items.Add(host);
            list.MouseClick += (s, ev) =>
            {
                int i = list.IndexFromPoint(ev.Location);
                if (i >= 0)
                {
                    drop.Close();
                    SelectedIndex = i;
                }
            };
            list.KeyDown += (s, ev) =>
            {
                if (ev.KeyCode == Keys.Enter && list.SelectedIndex >= 0)
                {
                    int i = list.SelectedIndex;
                    drop.Close();
                    SelectedIndex = i;
                }
                else if (ev.KeyCode == Keys.Escape) drop.Close();
            };
            drop.Closed += (s, ev) =>
            {
                _open = false;
                Invalidate();
            };
            _open = true;
            Invalidate();
            drop.Show(this, new Point(0, Height + 4));
            list.Focus();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            Color bg = Theme.Surface;
            if (Parent != null && Parent.BackColor != Color.Transparent && Parent.BackColor.A > 0)
            {
                bg = Parent.BackColor;
            }
            g.Clear(bg);
            bool active = _open || (Focused && ShowFocusCues);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (active) rect.Inflate(-0.5f, -0.5f);
            using (var path = Gfx.Round(rect, 8f * s))
            {
                using (var brush = new SolidBrush(!Enabled ? Theme.Ground : (_hover && !active ? Theme.SurfaceTint : Theme.Surface))) g.FillPath(brush, path);
                using (var pen = new Pen(active ? Theme.Accent : Theme.InputBorder, active ? 2f : 1f)) g.DrawPath(pen, path);
            }
            var item = SelectedItem;
            string text = item != null ? item.Text : Placeholder;
            Color fore = (item != null && Enabled) ? Theme.Ink : Theme.Faint;
            int padLeft = (int)Math.Round(14f * s);
            int padRight = (int)Math.Round(52f * s);
            TextRenderer.DrawText(g, text, Theme.Body, new Rectangle(padLeft, 0, Math.Max(10, Width - padRight), Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            float chev = 18f * s;
            Icons.Draw(g, "chevron", new RectangleF(Width - 34f * s, (Height - chev) / 2f, chev, chev), Enabled ? Theme.Muted : Theme.Faint, 2.2f);
        }
    }

    internal class PopupRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.InputBorder, 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Theme.Surface);
        }
    }

    public class SoftSearchSelect : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        private sealed class SuggestionPopupForm : Form
        {
            protected override bool ShowWithoutActivation
            {
                get { return true; }
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= 0x08000000 | 0x00000080;
                    return cp;
                }
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0021)
                {
                    m.Result = new IntPtr(3);
                    return;
                }
                base.WndProc(ref m);
            }
        }

        private sealed class OutsideClickFilter : IMessageFilter
        {
            private readonly SoftSearchSelect _owner;

            public OutsideClickFilter(SoftSearchSelect owner)
            {
                _owner = owner;
            }

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg == 0x0201 || m.Msg == 0x0204 || m.Msg == 0x0207 || m.Msg == 0x00A1 || m.Msg == 0x00A4)
                {
                    _owner.HandleGlobalMouseDown(m.HWnd);
                }
                return false;
            }
        }

        private sealed class SearchTextBox : TextBox
        {
            protected override bool IsInputKey(Keys keyData)
            {
                var k = keyData & Keys.KeyCode;
                if (k == Keys.Up || k == Keys.Down || k == Keys.Enter || k == Keys.Escape) return true;
                return base.IsInputKey(keyData);
            }
        }

        private sealed class PopupListBox : ListBox
        {
            public PopupListBox()
            {
                SetStyle(ControlStyles.Selectable, false);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0021)
                {
                    m.Result = new IntPtr(3);
                    return;
                }
                if (m.Msg == 0x0201 || m.Msg == 0x0203)
                {
                    int xy = unchecked((int)m.LParam.ToInt64());
                    int x = (short)(xy & 0xFFFF);
                    int y = (short)((xy >> 16) & 0xFFFF);
                    Capture = true;
                    OnMouseDown(new MouseEventArgs(MouseButtons.Left, m.Msg == 0x0203 ? 2 : 1, x, y, 0));
                    return;
                }
                if (m.Msg == 0x0202)
                {
                    int xy = unchecked((int)m.LParam.ToInt64());
                    int x = (short)(xy & 0xFFFF);
                    int y = (short)((xy >> 16) & 0xFFFF);
                    if (Capture) Capture = false;
                    OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
                    return;
                }
                if (m.Msg >= 0x0204 && m.Msg <= 0x0209)
                {
                    return;
                }
                base.WndProc(ref m);
            }
        }

        private static int PopupRowHeight { get { return Ui.Scale(44); } }
        private int _selected = -1;
        private bool _focused;
        private bool _hover;
        private bool _hoverClear;
        private bool _hoverChevron;
        private bool _open;
        private bool _suppressTextChanged;
        private bool _suppressFocusOpen;
        private bool _selectAllOnMouseUp;
        private bool _userTyping;
        private string _placeholder = "";
        private readonly List<int> _filteredIndices = new List<int>();
        private int _highlightFilteredIdx = -1;
        private int _hoverPopupIdx = -1;
        private int _mouseDownPopupIdx = -1;
        private SuggestionPopupForm _popup;
        private PopupListBox _popupList;
        private OutsideClickFilter _clickFilter;
        private Form _hookedOwner;

        public readonly List<ComboBoxItem> Items = new List<ComboBoxItem>();
        public TextBox Box { get; private set; }
        public string EmptyMatchText { get; set; }
        public event EventHandler SelectedIndexChanged;

        public string Placeholder
        {
            get { return _placeholder; }
            set
            {
                _placeholder = value ?? "";
                ApplyPlaceholder();
            }
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                int next = (value >= 0 && value < Items.Count) ? value : -1;
                bool changed = next != _selected;
                _selected = next;
                _userTyping = false;
                SyncTextFromSelection();
                if (_open) RebuildSuggestions(false);
                Invalidate();
                if (changed && SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        public ComboBoxItem SelectedItem
        {
            get { return (_selected >= 0 && _selected < Items.Count) ? Items[_selected] : null; }
        }

        public bool IsPopupOpen
        {
            get { return _open; }
        }

        public int SuggestionCount
        {
            get { return _filteredIndices.Count; }
        }

        public SoftSearchSelect()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Height = 44;
            TabStop = false;
            Cursor = Cursors.IBeam;
            BackColor = Theme.Surface;
            _placeholder = "Tìm kiếm...";
            EmptyMatchText = "Không tìm thấy kết quả phù hợp";

            Box = new SearchTextBox
            {
                BorderStyle = BorderStyle.None,
                Font = Theme.Body,
                BackColor = Theme.Surface,
                ForeColor = Theme.Ink
            };
            Box.GotFocus += (s, e) =>
            {
                _focused = true;
                _selectAllOnMouseUp = !string.IsNullOrEmpty(Box.Text);
                Invalidate();
                if (!_suppressFocusOpen && !_open)
                {
                    OpenPopup(false);
                }
            };
            Box.MouseDown += (s, e) =>
            {
                if (!_open && !_suppressFocusOpen)
                {
                    OpenPopup(false);
                }
            };
            Box.MouseUp += (s, e) =>
            {
                if (_selectAllOnMouseUp)
                {
                    _selectAllOnMouseUp = false;
                    if (Box.SelectionLength == 0 && !string.IsNullOrEmpty(Box.Text))
                    {
                        Box.SelectAll();
                    }
                }
            };
            Box.LostFocus += (s, e) =>
            {
                _focused = false;
                _selectAllOnMouseUp = false;
                Invalidate();
                if (_open && _popup != null && _popup.Visible)
                {
                    var pt = Cursor.Position;
                    if (_popup.DesktopBounds.Contains(pt) || RectangleToScreen(ClientRectangle).Contains(pt))
                    {
                        return;
                    }
                }
                ClosePopup(true);
            };
            Box.TextChanged += (s, e) =>
            {
                if (_suppressTextChanged) return;
                _userTyping = true;
                if (string.IsNullOrWhiteSpace(Box.Text) && Items.Count > 0 && string.IsNullOrEmpty(Items[0].Value) && _selected != 0)
                {
                    _selected = 0;
                    if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
                }
                LayoutBox();
                Invalidate();
                if (_open)
                {
                    RebuildSuggestions(true);
                }
                else
                {
                    OpenPopup(true);
                }
            };
            Box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down)
                {
                    e.Handled = true;
                    if (!_open)
                    {
                        OpenPopup(_userTyping);
                    }
                    else if (_filteredIndices.Count > 0)
                    {
                        _highlightFilteredIdx = Math.Min(_filteredIndices.Count - 1, _highlightFilteredIdx + 1);
                        EnsureHighlightVisible();
                        if (_popupList != null) _popupList.Invalidate();
                    }
                }
                else if (e.KeyCode == Keys.Up)
                {
                    e.Handled = true;
                    if (!_open)
                    {
                        OpenPopup(_userTyping);
                    }
                    else if (_filteredIndices.Count > 0)
                    {
                        _highlightFilteredIdx = Math.Max(0, _highlightFilteredIdx - 1);
                        EnsureHighlightVisible();
                        if (_popupList != null) _popupList.Invalidate();
                    }
                }
                else if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    if (_open)
                    {
                        if (_filteredIndices.Count > 0)
                        {
                            int pickIdx = (_highlightFilteredIdx >= 0 && _highlightFilteredIdx < _filteredIndices.Count) ? _filteredIndices[_highlightFilteredIdx] : _filteredIndices[0];
                            CommitSelection(pickIdx);
                        }
                        else
                        {
                            ClosePopup(true);
                        }
                    }
                    else if (_userTyping)
                    {
                        OpenPopup(true);
                    }
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    if (_open)
                    {
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        ClosePopup(true);
                        if (CanFocus) Focus();
                    }
                }
            };
            Box.HandleCreated += (s, e) =>
            {
                ApplyPlaceholder();
                LayoutBox();
            };

            Controls.Add(Box);
            LayoutBox();
        }

        private bool HasClear
        {
            get { return !string.IsNullOrEmpty(Box.Text) || (_selected > 0 && _selected < Items.Count); }
        }

        private Rectangle ClearRect
        {
            get { return HasClear ? new Rectangle(Math.Max(0, Width - 59), 0, 24, Height) : Rectangle.Empty; }
        }

        private Rectangle ChevronRect
        {
            get { return new Rectangle(Math.Max(0, Width - 34), 0, 34, Height); }
        }

        public void ClearItems()
        {
            ClosePopup(false);
            Items.Clear();
            _filteredIndices.Clear();
            _selected = -1;
            _userTyping = false;
            SyncTextFromSelection();
        }

        public void SetSearchQueryForTest(string query)
        {
            _userTyping = true;
            _suppressTextChanged = true;
            try
            {
                Box.Text = query ?? "";
                Box.SelectionStart = Box.Text.Length;
            }
            finally
            {
                _suppressTextChanged = false;
            }
            LayoutBox();
            Invalidate();
            RebuildSuggestions(true);
        }

        public ComboBoxItem GetSuggestedItem(int suggestionIndex)
        {
            if (suggestionIndex < 0 || suggestionIndex >= _filteredIndices.Count) return null;
            int idx = _filteredIndices[suggestionIndex];
            return (idx >= 0 && idx < Items.Count) ? Items[idx] : null;
        }

        public void CommitSuggestion(int suggestionIndex)
        {
            if (suggestionIndex < 0 || suggestionIndex >= _filteredIndices.Count) return;
            CommitSelection(_filteredIndices[suggestionIndex]);
        }

        public void ClearToDefault(bool openList = false)
        {
            _userTyping = false;
            int next = Items.Count > 0 ? 0 : -1;
            bool changed = next != _selected;
            _selected = next;
            SyncTextFromSelection();
            if (changed && SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            if (openList)
            {
                _suppressFocusOpen = true;
                Box.Focus();
                _suppressFocusOpen = false;
                OpenPopup(false);
            }
            else
            {
                ClosePopup(false);
            }
        }

        private void ApplyPlaceholder()
        {
            if (Box != null && Box.IsHandleCreated)
            {
                SendMessage(Box.Handle, 0x1501, new IntPtr(1), _placeholder);
            }
        }

        private void LayoutBox()
        {
            if (Box == null) return;
            int left = Ui.Scale(36);
            int rightReserve = Ui.Scale(HasClear ? 62 : 36);
            int h = Box.Height;
            Box.SetBounds(left, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - left - rightReserve), h);
        }

        private void SyncTextFromSelection()
        {
            string nextText = "";
            if (_selected >= 0 && _selected < Items.Count)
            {
                var item = Items[_selected];
                if (!string.IsNullOrEmpty(item.Value) || _selected > 0)
                {
                    nextText = item.Text ?? "";
                }
            }
            _suppressTextChanged = true;
            try
            {
                if (Box.Text != nextText)
                {
                    Box.Text = nextText;
                    Box.SelectionStart = nextText.Length;
                }
            }
            finally
            {
                _suppressTextChanged = false;
            }
            LayoutBox();
            Invalidate();
        }

        private static string NormalizeSearch(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string decomposed = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            for (int i = 0; i < decomposed.Length; i++)
            {
                char ch = decomposed[i];
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                if (ch == 'đ') ch = 'd';
                sb.Append(ch);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static bool ContainsWordPrefix(string normalizedText, string token)
        {
            if (string.IsNullOrEmpty(normalizedText) || string.IsNullOrEmpty(token)) return false;
            string[] words = normalizedText.Split(new[] { ' ', '·', '(', ')', '-', '_', '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++)
            {
                if (words[i].StartsWith(token, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private void RebuildSuggestions(bool useTypedFilter)
        {
            _filteredIndices.Clear();
            string rawQuery = useTypedFilter ? (Box.Text ?? "") : "";
            string normQuery = NormalizeSearch(rawQuery);
            if (string.IsNullOrEmpty(normQuery))
            {
                for (int i = 0; i < Items.Count; i++) _filteredIndices.Add(i);
            }
            else
            {
                string[] tokens = normQuery.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var ranked = new List<KeyValuePair<int, int>>();
                for (int i = 0; i < Items.Count; i++)
                {
                    string normItem = NormalizeSearch(Items[i].Text);
                    bool allMatch = true;
                    for (int t = 0; t < tokens.Length; t++)
                    {
                        if (!normItem.Contains(tokens[t]))
                        {
                            allMatch = false;
                            break;
                        }
                    }
                    if (!allMatch) continue;
                    int rank = 2;
                    if (normItem.StartsWith(normQuery, StringComparison.Ordinal)) rank = 0;
                    else if (tokens.Length > 0 && ContainsWordPrefix(normItem, tokens[0])) rank = 1;
                    ranked.Add(new KeyValuePair<int, int>(rank, i));
                }
                ranked.Sort((a, b) =>
                {
                    int cmp = a.Key.CompareTo(b.Key);
                    return cmp != 0 ? cmp : a.Value.CompareTo(b.Value);
                });
                for (int i = 0; i < ranked.Count; i++) _filteredIndices.Add(ranked[i].Value);
            }

            if (_filteredIndices.Count == 0)
            {
                _highlightFilteredIdx = -1;
            }
            else if (!useTypedFilter && _selected >= 0)
            {
                int pos = _filteredIndices.IndexOf(_selected);
                _highlightFilteredIdx = pos >= 0 ? pos : 0;
            }
            else
            {
                _highlightFilteredIdx = 0;
            }

            SyncPopupContent();
        }

        private void EnsurePopupCreated()
        {
            if (_popup != null) return;
            _popupList = new PopupListBox
            {
                Dock = DockStyle.Fill,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = PopupRowHeight,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface,
                IntegralHeight = false,
                Font = Theme.Body
            };
            _popupList.MouseMove += (s, ev) =>
            {
                int i = _popupList.IndexFromPoint(ev.Location);
                if (i != _hoverPopupIdx)
                {
                    _hoverPopupIdx = i;
                    if (_filteredIndices.Count > 0 && i >= 0 && i < _filteredIndices.Count)
                    {
                        _highlightFilteredIdx = i;
                    }
                    _popupList.Invalidate();
                }
            };
            _popupList.MouseLeave += (s, ev) =>
            {
                if (_hoverPopupIdx != -1)
                {
                    _hoverPopupIdx = -1;
                    _popupList.Invalidate();
                }
            };
            _popupList.MouseDown += (s, ev) =>
            {
                if (ev.Button == MouseButtons.Left)
                {
                    _mouseDownPopupIdx = _popupList.IndexFromPoint(ev.Location);
                }
            };
            _popupList.MouseUp += (s, ev) =>
            {
                if (ev.Button != MouseButtons.Left) return;
                int upIdx = _popupList.IndexFromPoint(ev.Location);
                int downIdx = _mouseDownPopupIdx;
                _mouseDownPopupIdx = -1;
                if (downIdx >= 0 && upIdx == downIdx && _filteredIndices.Count > 0 && upIdx < _filteredIndices.Count)
                {
                    CommitSelection(_filteredIndices[upIdx]);
                }
            };
            _popupList.LostFocus += (s, ev) =>
            {
                if (_open && !Box.Focused && (_popup == null || !_popup.Visible || !_popup.DesktopBounds.Contains(Cursor.Position)))
                {
                    ClosePopup(true);
                }
            };
            _popupList.DrawItem += (s, ev) =>
            {
                if (ev.Index < 0) return;
                var g = ev.Graphics;
                Gfx.Smooth(g);
                if (_filteredIndices.Count == 0)
                {
                    using (var brush = new SolidBrush(Theme.Surface)) g.FillRectangle(brush, ev.Bounds);
                    TextRenderer.DrawText(g, EmptyMatchText, Theme.Body, new Rectangle(ev.Bounds.X + 14, ev.Bounds.Y, ev.Bounds.Width - 28, ev.Bounds.Height), Theme.Muted,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                    return;
                }
                if (ev.Index >= _filteredIndices.Count) return;
                int itemIdx = _filteredIndices[ev.Index];
                bool isSel = itemIdx == _selected;
                bool isHi = ev.Index == _hoverPopupIdx || ev.Index == _highlightFilteredIdx;
                using (var brush = new SolidBrush(isHi ? Theme.AccentSoft : Theme.Surface)) g.FillRectangle(brush, ev.Bounds);
                TextRenderer.DrawText(g, Items[itemIdx].Text, isSel ? Theme.BodyStrong : Theme.Body, new Rectangle(ev.Bounds.X + 14, ev.Bounds.Y, ev.Bounds.Width - 48, ev.Bounds.Height), Theme.Ink,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                if (isSel) Icons.Draw(g, "check", new RectangleF(ev.Bounds.Right - 32, ev.Bounds.Y + (ev.Bounds.Height - 16) / 2f, 16, 16), Theme.Accent, 2.4f);
            };

            _popup = new SuggestionPopupForm
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                BackColor = Theme.InputBorder,
                Padding = new Padding(1)
            };
            _popup.Controls.Add(_popupList);
        }

        private void SyncPopupContent()
        {
            if (!_open || _popup == null || _popupList == null) return;
            _hoverPopupIdx = -1;
            _popupList.BeginUpdate();
            _popupList.Items.Clear();
            if (_filteredIndices.Count == 0)
            {
                _popupList.Items.Add(EmptyMatchText);
            }
            else
            {
                for (int i = 0; i < _filteredIndices.Count; i++)
                {
                    _popupList.Items.Add(Items[_filteredIndices[i]]);
                }
            }
            _popupList.EndUpdate();
            EnsureHighlightVisible();
            UpdatePopupBounds();
            _popupList.Invalidate();
        }

        private void EnsureHighlightVisible()
        {
            if (_popupList == null || _highlightFilteredIdx < 0 || _highlightFilteredIdx >= _popupList.Items.Count) return;
            int visibleRows = Math.Min(Math.Max(1, _filteredIndices.Count), 7);
            if (_highlightFilteredIdx < _popupList.TopIndex)
            {
                _popupList.TopIndex = _highlightFilteredIdx;
            }
            else if (_highlightFilteredIdx >= _popupList.TopIndex + visibleRows)
            {
                _popupList.TopIndex = Math.Max(0, _highlightFilteredIdx - visibleRows + 1);
            }
        }

        private void UpdatePopupBounds()
        {
            if (_popup == null) return;
            int rows = _filteredIndices.Count > 0 ? Math.Min(_filteredIndices.Count, 7) : 1;
            int popupW = Math.Max(Width, 352);
            int popupH = rows * PopupRowHeight + 2;
            if (!IsHandleCreated) return;
            var below = PointToScreen(new Point(0, Height + 4));
            var wa = Screen.FromControl(this).WorkingArea;
            int x = Math.Min(below.X, wa.Right - popupW - 4);
            x = Math.Max(wa.Left + 4, x);
            int y = below.Y;
            if (y + popupH > wa.Bottom - 4)
            {
                int above = PointToScreen(new Point(0, -popupH - 4)).Y;
                if (above >= wa.Top + 4) y = above;
            }
            _popup.Bounds = new Rectangle(x, y, popupW, popupH);
        }

        private void OpenPopup(bool useTypedFilter)
        {
            if (Items.Count == 0) return;
            _open = true;
            RebuildSuggestions(useTypedFilter);
            if (!IsHandleCreated || !Visible)
            {
                Invalidate();
                return;
            }
            EnsurePopupCreated();
            SyncPopupContent();
            AttachClickFilter();
            var owner = FindForm();
            HookOwnerForm(owner);
            if (!_popup.Visible)
            {
                if (owner != null) _popup.Show(owner);
                else _popup.Show();
                UpdatePopupBounds();
            }
            Invalidate();
        }

        private void ClosePopup(bool revertTyped)
        {
            bool prevSuppress = _suppressFocusOpen;
            _suppressFocusOpen = true;
            try
            {
                _open = false;
                _hoverPopupIdx = -1;
                _mouseDownPopupIdx = -1;
                RemoveClickFilter();
                if (_popupList != null && _popupList.Capture)
                {
                    _popupList.Capture = false;
                }
                if (_popup != null && _popup.Visible)
                {
                    _popup.Hide();
                }
                if (revertTyped)
                {
                    _userTyping = false;
                    SyncTextFromSelection();
                }
            }
            finally
            {
                _suppressFocusOpen = prevSuppress;
            }
            Invalidate();
        }

        private void CommitSelection(int itemIndex)
        {
            int next = (itemIndex >= 0 && itemIndex < Items.Count) ? itemIndex : -1;
            bool changed = next != _selected;
            _selected = next;
            _userTyping = false;
            SyncTextFromSelection();
            bool prevSuppress = _suppressFocusOpen;
            _suppressFocusOpen = true;
            try
            {
                ClosePopup(false);
                if (CanFocus) Focus();
            }
            finally
            {
                _suppressFocusOpen = prevSuppress;
            }
            if (changed && SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
        }

        private void AttachClickFilter()
        {
            if (_clickFilter != null || !Application.MessageLoop) return;
            _clickFilter = new OutsideClickFilter(this);
            Application.AddMessageFilter(_clickFilter);
        }

        private void RemoveClickFilter()
        {
            if (_clickFilter == null) return;
            Application.RemoveMessageFilter(_clickFilter);
            _clickFilter = null;
        }

        private void HookOwnerForm(Form owner)
        {
            if (_hookedOwner == owner) return;
            UnhookOwnerForm();
            _hookedOwner = owner;
            if (_hookedOwner != null)
            {
                _hookedOwner.Deactivate += OwnerFormChanged;
                _hookedOwner.Move += OwnerFormChanged;
                _hookedOwner.Resize += OwnerFormChanged;
            }
        }

        private void UnhookOwnerForm()
        {
            if (_hookedOwner == null) return;
            _hookedOwner.Deactivate -= OwnerFormChanged;
            _hookedOwner.Move -= OwnerFormChanged;
            _hookedOwner.Resize -= OwnerFormChanged;
            _hookedOwner = null;
        }

        private void OwnerFormChanged(object sender, EventArgs e)
        {
            if (_open) ClosePopup(true);
        }

        private bool IsOwnHandle(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            if (IsHandleCreated && hwnd == Handle) return true;
            if (Box != null && Box.IsHandleCreated && hwnd == Box.Handle) return true;
            if (_popup != null && _popup.IsHandleCreated && hwnd == _popup.Handle) return true;
            if (_popupList != null && _popupList.IsHandleCreated && hwnd == _popupList.Handle) return true;
            return false;
        }

        internal void HandleGlobalMouseDown(IntPtr targetHwnd)
        {
            if (!_open || _popup == null || !_popup.Visible) return;
            if (IsOwnHandle(targetHwnd)) return;
            var pt = Cursor.Position;
            if (RectangleToScreen(ClientRectangle).Contains(pt) || _popup.DesktopBounds.Contains(pt)) return;
            if (IsHandleCreated)
            {
                BeginInvoke((Action)(() =>
                {
                    if (_open)
                    {
                        ClosePopup(true);
                        if (Box.Focused && CanFocus) Focus();
                    }
                }));
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
            if (_open) UpdatePopupBounds();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (_open) UpdatePopupBounds();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && _open) ClosePopup(true);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool nextClear = HasClear && ClearRect.Contains(e.Location);
            bool nextChevron = ChevronRect.Contains(e.Location);
            if (nextClear != _hoverClear || nextChevron != _hoverChevron)
            {
                _hoverClear = nextClear;
                _hoverChevron = nextChevron;
                Cursor = (_hoverClear || _hoverChevron) ? Cursors.Hand : Cursors.IBeam;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _hoverClear = false;
            _hoverChevron = false;
            Cursor = Cursors.IBeam;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (HasClear && ClearRect.Contains(e.Location))
                {
                    ClearToDefault(true);
                    base.OnMouseDown(e);
                    return;
                }
                if (ChevronRect.Contains(e.Location))
                {
                    if (_open)
                    {
                        ClosePopup(true);
                    }
                    else
                    {
                        _userTyping = false;
                        SyncTextFromSelection();
                        _suppressFocusOpen = true;
                        Box.Focus();
                        _suppressFocusOpen = false;
                        OpenPopup(false);
                    }
                    base.OnMouseDown(e);
                    return;
                }
                Box.Focus();
                if (!_open) OpenPopup(false);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            Color bg = Theme.Surface;
            if (Parent != null && Parent.BackColor != Color.Transparent && Parent.BackColor.A > 0)
            {
                bg = Parent.BackColor;
            }
            g.Clear(bg);
            bool active = _open || _focused || (Focused && ShowFocusCues);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (active) rect.Inflate(-0.5f, -0.5f);
            using (var path = Gfx.Round(rect, 8f * s))
            {
                using (var brush = new SolidBrush(!Enabled ? Theme.Ground : (_hover && !active ? Theme.SurfaceTint : Theme.Surface))) g.FillPath(brush, path);
                using (var pen = new Pen(active ? Theme.Accent : Theme.InputBorder, active ? 2f : 1f)) g.DrawPath(pen, path);
            }
            float searchSz = 16f * s;
            Icons.Draw(g, "search", new RectangleF(12f * s, (Height - searchSz) / 2f, searchSz, searchSz), active ? Theme.Accent : Theme.Faint, 2f);
            if (HasClear)
            {
                if (_hoverClear)
                {
                    float dotSz = 22f * s;
                    using (var brush = new SolidBrush(Theme.SurfaceTint))
                    {
                        g.FillEllipse(brush, Width - 58f * s, (Height - dotSz) / 2f, dotSz, dotSz);
                    }
                }
                float closeSz = 14f * s;
                Icons.Draw(g, "close", new RectangleF(Width - 54f * s, (Height - closeSz) / 2f, closeSz, closeSz), _hoverClear ? Theme.Ink : Theme.Faint, 2f);
            }
            float chevSz = 16f * s;
            Icons.Draw(g, "chevron", new RectangleF(Width - 29f * s, (Height - chevSz) / 2f, chevSz, chevSz), _hoverChevron ? Theme.Ink : Theme.Muted, 2.2f);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                RemoveClickFilter();
                UnhookOwnerForm();
                if (_popup != null)
                {
                    _popup.Dispose();
                    _popup = null;
                }
            }
            base.Dispose(disposing);
        }
    }

    public class SoftSlider : Control
    {
        private int _min = 5;
        private int _max = 30;
        private int _value = 30;
        private bool _dragging;
        private bool _hover;
        public string Suffix { get; set; }
        public Func<int, string> ValueFormatter { get; set; }
        public event EventHandler ValueChanged;

        public SoftSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Height = 44;
            Cursor = Cursors.Hand;
            TabStop = true;
            Suffix = "dBm";
        }

        public int Minimum
        {
            get { return _min; }
            set { _min = value; Invalidate(); }
        }

        public int Maximum
        {
            get { return _max; }
            set { _max = value; Invalidate(); }
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(_min, Math.Min(_max, value));
                if (clamped == _value) return;
                _value = clamped;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        private int TrackStartX { get { return 8; } }
        private int TrackEndX { get { return Math.Max(TrackStartX + 20, Width - 108); } }

        private void UpdateValueFromMouse(int mouseX)
        {
            int startX = TrackStartX;
            int endX = TrackEndX;
            float ratio = (float)(mouseX - startX) / (float)(endX - startX);
            ratio = Math.Max(0f, Math.Min(1f, ratio));
            Value = _min + (int)Math.Round(ratio * (_max - _min));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                Capture = true;
                UpdateValueFromMouse(e.X);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging)
            {
                UpdateValueFromMouse(e.X);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (e.Delta > 0) Value = Math.Min(_max, _value + 1);
            else if (e.Delta < 0) Value = Math.Max(_min, _value - 1);
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value = Math.Max(_min, _value - 1);
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value = Math.Min(_max, _value + 1);
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            Color bg = Theme.Surface;
            if (Parent != null && Parent.BackColor != Color.Transparent && Parent.BackColor.A > 0)
            {
                bg = Parent.BackColor;
            }
            g.Clear(bg);

            int startX = TrackStartX;
            int endX = TrackEndX;
            int trackH = Math.Max(4, (int)Math.Round(6f * s));
            int trackY = (Height - trackH) / 2;
            float ratio = (_max > _min) ? (float)(_value - _min) / (_max - _min) : 0f;
            float thumbX = startX + ratio * (endX - startX);

            using (var trackPath = Gfx.Round(new RectangleF(startX, trackY, endX - startX, trackH), trackH / 2f))
            using (var brush = new SolidBrush(Theme.InputBorder))
            {
                g.FillPath(brush, trackPath);
            }

            if (thumbX > startX)
            {
                using (var activePath = Gfx.Round(new RectangleF(startX, trackY, thumbX - startX, trackH), trackH / 2f))
                using (var brush = new SolidBrush(Theme.Accent))
                {
                    g.FillPath(brush, activePath);
                }
            }

            float thumbRadius = ((_dragging || _hover) ? 9f : 8f) * s;
            var thumbRect = new RectangleF(thumbX - thumbRadius, Height / 2f - thumbRadius, thumbRadius * 2f, thumbRadius * 2f);
            using (var brush = new SolidBrush(Theme.Surface))
            using (var pen = new Pen(Theme.Accent, 2.5f * s))
            {
                g.FillEllipse(brush, thumbRect);
                g.DrawEllipse(pen, thumbRect);
            }

            string text = ValueFormatter != null ? ValueFormatter(_value) : (_value.ToString() + (string.IsNullOrEmpty(Suffix) ? "" : " " + Suffix));
            int textX = endX + (int)Math.Round(8f * s);
            var textRect = new Rectangle(textX, 0, Math.Max(10, Width - textX), Height);
            TextRenderer.DrawText(g, text, Theme.BodyStrong, textRect, Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    public class Field : Panel
    {
        private readonly Label _label;
        private readonly Control _control;

        public Field(string label, Control control)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _control = control;
            _label = new Label
            {
                Text = label,
                Font = Theme.Label,
                ForeColor = Color.FromArgb(40, 48, 64),
                AutoSize = false,
                Height = 24
            };
            Controls.Add(_label);
            Controls.Add(_control);
            Height = 28 + _control.Height;
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_label == null || _control == null) return;
            if (_label.Left != 0 || _label.Top != 0 || _label.Width != Width || _label.Height != 24)
            {
                _label.SetBounds(0, 0, Width, 24);
            }
            if (_control.Left != 0 || _control.Top != 28 || _control.Width != Width)
            {
                _control.SetBounds(0, 28, Width, _control.Height);
            }
        }
    }

    public class VStack : Panel
    {
        private static readonly Func<Control, int, bool> GetControlState = CreateGetStateDelegate();
        private bool _busy;
        public int Gap { get; set; }
        public new bool AutoSize { get; set; }

        private static Func<Control, int, bool> CreateGetStateDelegate()
        {
            var mi = typeof(Control).GetMethod("GetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (mi == null) return null;
            return (Func<Control, int, bool>)Delegate.CreateDelegate(typeof(Func<Control, int, bool>), mi);
        }

        internal static bool IsChildAssignedVisible(Control c)
        {
            if (c == null) return false;
            return GetControlState != null ? GetControlState(c, 2) : c.Visible;
        }

        public VStack()
        {
            Gap = 16;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            if (AutoScroll)
            {
                HorizontalScroll.Maximum = 0;
                HorizontalScroll.Enabled = false;
                HorizontalScroll.Visible = false;
                base.OnLayout(levent);
            }
            if (_busy) return;
            int targetH = Height;
            _busy = true;
            try
            {
                int y = Padding.Top + (AutoScroll ? AutoScrollPosition.Y : 0);
                int w = Math.Max(10, ClientSize.Width - Padding.Horizontal);
                int visibleCount = 0;
                for (int i = 0; i < Controls.Count; i++)
                {
                    var c = Controls[i];
                    if (!IsChildAssignedVisible(c)) continue;
                    if (visibleCount > 0) y += Gap;
                    visibleCount++;
                    var childStack = c as VStack;
                    if (childStack != null)
                    {
                        if (childStack.Width != w) childStack.Width = w;
                        childStack.PerformLayout();
                    }
                    int ch = c.Height;
                    if (c.Left != Padding.Left || c.Top != y || c.Width != w)
                    {
                        c.SetBounds(Padding.Left, y, w, ch);
                    }
                    y += c.Height;
                }
                if (AutoSize)
                {
                    targetH = y + Padding.Bottom;
                }
            }
            finally
            {
                _busy = false;
            }
            if (AutoSize && Height != targetH)
            {
                Height = targetH;
            }
        }
    }

    public class PairRow : Panel
    {
        private readonly Control _left;
        private readonly Control _right;

        public PairRow(Control left, Control right)
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            _left = left;
            _right = right;
            Height = Math.Max(left.Height, right.Height);
            Controls.Add(_left);
            Controls.Add(_right);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_left == null || _right == null) return;
            int half = (Width - 14) / 2;
            int rightX = half + 14;
            int rightW = Width - half - 14;
            if (_left.Left != 0 || _left.Top != 0 || _left.Width != half || _left.Height != Height)
            {
                _left.SetBounds(0, 0, half, Height);
            }
            if (_right.Left != rightX || _right.Top != 0 || _right.Width != rightW || _right.Height != Height)
            {
                _right.SetBounds(rightX, 0, rightW, Height);
            }
        }
    }

    public class Card : Panel
    {
        public int Radius { get; set; }

        public Card()
        {
            Radius = 12;
            Dock = DockStyle.Fill;
            BackColor = Theme.Surface;
            Padding = new Padding(1);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Ground);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Gfx.Round(rect, Radius * s))
            {
                using (var brush = new SolidBrush(Theme.Surface)) g.FillPath(brush, path);
                using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
            }
        }
    }

    public class StatItem
    {
        public string Label;
        public string Value;
        public Color Tone;

        public StatItem(string label, string value, Color tone)
        {
            Label = label;
            Value = value;
            Tone = tone;
        }
    }

    public class StatStrip : Control
    {
        private List<StatItem> _items = new List<StatItem>();
        private const int CellWidth = 220;

        public StatStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 76;
            Dock = DockStyle.Top;
        }

        public void SetItems(params StatItem[] items)
        {
            _items = new List<StatItem>(items);
            SyncStripHeight();
            Invalidate();
        }

        private bool ShouldWrapTwoRows()
        {
            return _items.Count >= 4 && Width > 0 && Width < _items.Count * Ui.Scale(148);
        }

        private void SyncStripHeight()
        {
            int targetH = ShouldWrapTwoRows() ? Ui.Scale(138) : Ui.Scale(76);
            if (Height != targetH) Height = targetH;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            SyncStripHeight();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Ground);
            if (_items.Count == 0) return;

            bool twoRows = ShouldWrapTwoRows();
            int cols = twoRows ? (_items.Count + 1) / 2 : _items.Count;
            int total = twoRows ? (Width - 1) : Math.Min(Width - 1, cols * (int)Math.Round(CellWidth * s));
            var rect = new RectangleF(0.5f, 0.5f, Math.Max(10f, total - 1f), Math.Max(10f, Height - 9f * s));
            using (var path = Gfx.Round(rect, 12f * s))
            {
                using (var brush = new SolidBrush(Theme.Surface)) g.FillPath(brush, path);
                using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawPath(pen, path);
            }

            int cell = Math.Max(1, total / Math.Max(1, cols));
            int pad16 = (int)Math.Round(14f * s);
            int pad20 = (int)Math.Round(18f * s);
            int innerH = (int)Math.Round(rect.Height);
            int rowH = twoRows ? (innerH / 2) : innerH;

            if (twoRows)
            {
                using (var pen = new Pen(Theme.Hairline, 1f))
                {
                    g.DrawLine(pen, pad16, rowH, total - pad16, rowH);
                }
            }

            for (int i = 0; i < _items.Count; i++)
            {
                int row = twoRows ? (i / cols) : 0;
                int col = twoRows ? (i % cols) : i;
                int x = col * cell;
                int y = row * rowH;
                if (col > 0)
                {
                    int dTop = y + (int)Math.Round(12f * s);
                    int dBot = y + rowH - (int)Math.Round(12f * s);
                    using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawLine(pen, x, dTop, x, dBot);
                }
                TextRenderer.DrawText(g, _items[i].Label, Theme.Caption, new Rectangle(x + pad16, y + (int)Math.Round(8f * s), Math.Max(10, cell - pad20), (int)Math.Round(20f * s)), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, _items[i].Value, Theme.Figure, new Rectangle(x + pad16, y + (int)Math.Round(28f * s), Math.Max(10, cell - pad20), (int)Math.Round(34f * s)), _items[i].Tone,
                    TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
    }

    public class PageHeader : Panel
    {
        private readonly List<Control> _actions = new List<Control>();
        public string Title { get; set; }
        public string Subtitle { get; set; }

        public PageHeader(string title, string subtitle)
        {
            Title = title;
            Subtitle = "";
            Dock = DockStyle.Top;
            Height = 60;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        }

        public void AddAction(SoftButton button)
        {
            button.Width = button.MeasureWidth();
            _actions.Add(button);
            Controls.Add(button);
            PerformLayout();
        }

        private bool _actionsWrapped;

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int yPos = Ui.Scale(8);
            int gap = Ui.Scale(10);
            int visibleCount = 0;
            int totalActionsW = 0;
            for (int i = 0; i < _actions.Count; i++)
            {
                if (!_actions[i].Visible) continue;
                if (visibleCount > 0) totalActionsW += gap;
                totalActionsW += _actions[i].Width;
                visibleCount++;
            }

            int minTitleW = Ui.Scale(210);
            bool wrap = visibleCount > 0 && Width > 0 && (totalActionsW + minTitleW > Width);
            _actionsWrapped = wrap;

            if (!wrap)
            {
                int right = Width;
                for (int i = _actions.Count - 1; i >= 0; i--)
                {
                    var c = _actions[i];
                    if (!c.Visible) continue;
                    right -= c.Width;
                    c.Location = new Point(right, yPos);
                    right -= gap;
                }
                int targetH = Ui.Scale(60);
                if (Height != targetH) Height = targetH;
                return;
            }

            int rowY = Ui.Scale(50);
            int curX = 0;
            int rowH = Ui.Scale(44);
            int rowGap = Ui.Scale(8);
            int maxBottom = rowY;
            for (int i = 0; i < _actions.Count; i++)
            {
                var c = _actions[i];
                if (!c.Visible) continue;
                if (curX > 0 && curX + c.Width > Width)
                {
                    curX = 0;
                    rowY += rowH + rowGap;
                }
                c.Location = new Point(curX, rowY);
                curX += c.Width + gap;
                maxBottom = Math.Max(maxBottom, rowY + c.Height);
            }
            int wrappedH = maxBottom + Ui.Scale(10);
            if (Height != wrappedH) Height = wrappedH;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Ground);
            int titleW;
            if (_actionsWrapped)
            {
                titleW = Math.Max(140, Width - (int)Math.Round(8f * s));
            }
            else
            {
                int actionsLeft = Width;
                for (int i = 0; i < _actions.Count; i++)
                {
                    if (_actions[i].Visible) actionsLeft = Math.Min(actionsLeft, _actions[i].Left);
                }
                titleW = Math.Max(140, actionsLeft - (int)Math.Round(16f * s));
            }
            TextRenderer.DrawText(g, Title, Theme.Title, new Rectangle(0, (int)Math.Round(2f * s), titleW, (int)Math.Round(42f * s)), Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            if (!string.IsNullOrEmpty(Subtitle))
            {
                TextRenderer.DrawText(g, Subtitle, Theme.Body, new Rectangle(1, (int)Math.Round(52f * s), Math.Max(100, Width - (int)Math.Round(20f * s)), (int)Math.Round(28f * s)), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
    }

    public class ServerStatus : Control
    {
        private bool _online;
        private bool _known;

        public ServerStatus()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Height = 54;
        }

        public void SetState(bool online)
        {
            _known = true;
            _online = online;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            g.Clear(Theme.Rail);
            using (var pen = new Pen(Theme.RailHairline, 1f)) g.DrawLine(pen, 8f * s, 0f, Width - 8f * s, 0f);
            Color dot = !_known ? Theme.Faint : (_online ? Color.FromArgb(74, 210, 120) : Color.FromArgb(248, 113, 113));
            float dotSz = 8f * s;
            using (var brush = new SolidBrush(dot)) g.FillEllipse(brush, 20f * s, Height / 2f - dotSz / 2f, dotSz, dotSz);
            string state = !_known ? "Đang kiểm tra" : (_online ? "Đã kết nối" : "Mất kết nối");
            float textX = 38f * s;
            float textW = Math.Max(10f, Width - 44f * s);
            Gfx.DrawSmoothText(g, "Máy chủ dữ liệu", Theme.Caption, new RectangleF(textX, 7f * s, textW, 19f * s), Theme.Muted, StringAlignment.Near, StringAlignment.Center, true);
            Gfx.DrawSmoothText(g, state, Theme.Label, new RectangleF(textX, 27f * s, textW, 21f * s), Theme.Ink, StringAlignment.Near, StringAlignment.Center, true);
        }
    }

    public class Toast : Control
    {
        private readonly System.Windows.Forms.Timer _timer;
        private bool _error;
        private Control _host;

        public Toast()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Visible = false;
            Height = 50;
            _timer = new System.Windows.Forms.Timer { Interval = 3200 };
            _timer.Tick += (s, e) =>
            {
                _timer.Stop();
                Visible = false;
            };
        }

        public void Notify(Control host, string message, bool error)
        {
            _host = host;
            _error = error;
            Text = message;
            if (Parent != host)
            {
                host.Controls.Add(this);
                host.Resize += (s, e) => Reposition();
            }
            int w = TextRenderer.MeasureText(message, Theme.Body, new Size(900, 44), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 64;
            Width = Math.Min(Math.Max(w, 240), 800);
            Reposition();
            BringToFront();
            Visible = true;
            Invalidate();
            _timer.Stop();
            _timer.Start();
        }

        private void Reposition()
        {
            if (_host == null) return;
            Location = new Point((_host.ClientSize.Width - Width) / 2, _host.ClientSize.Height - Height - 28);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Ground);
            var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Gfx.Round(rect, 12f * s))
            using (var brush = new SolidBrush(Theme.Ink))
            {
                g.FillPath(brush, path);
            }
            float dotSz = 8f * s;
            using (var brush = new SolidBrush(_error ? Color.FromArgb(248, 113, 113) : Color.FromArgb(74, 210, 120)))
            {
                g.FillEllipse(brush, 18f * s, Height / 2f - dotSz / 2f, dotSz, dotSz);
            }
            float textX = 38f * s;
            Gfx.DrawSmoothText(g, Text, Theme.Body, new RectangleF(textX, 0f, Math.Max(10f, Width - 52f * s), Height), Color.White, StringAlignment.Near, StringAlignment.Center, true);
        }
    }

    public class EpcView : Control
    {
        private readonly ListBox _list;
        private readonly string _emptyTitle;
        private readonly string _emptyHint;

        public EpcView(string emptyTitle, string emptyHint)
        {
            _emptyTitle = emptyTitle;
            _emptyHint = emptyHint;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            _list = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = Ui.Scale(44),
                IntegralHeight = false,
                Visible = false
            };
            _list.DrawItem += DrawRow;
            Controls.Add(_list);
        }

        public int Count
        {
            get { return _list.Items.Count; }
        }

        public bool Contains(string value)
        {
            return _list.Items.Contains(value);
        }

        public void Add(string value, bool atTop)
        {
            if (atTop) _list.Items.Insert(0, value);
            else _list.Items.Add(value);
            Sync();
        }

        public void AddRange(IList<string> values, bool atTop)
        {
            if (values == null || values.Count == 0) return;
            _list.BeginUpdate();
            if (atTop)
            {
                for (int i = values.Count - 1; i >= 0; i--)
                {
                    _list.Items.Insert(0, values[i]);
                }
            }
            else
            {
                for (int i = 0; i < values.Count; i++)
                {
                    _list.Items.Add(values[i]);
                }
            }
            _list.EndUpdate();
            Sync();
        }

        public void Clear()
        {
            _list.Items.Clear();
            Sync();
        }

        public void SetItems(IList<string> values)
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var v in values) _list.Items.Add(v);
            _list.EndUpdate();
            Sync();
        }

        public List<string> ToList()
        {
            var result = new List<string>();
            foreach (var item in _list.Items) result.Add(item.ToString());
            return result;
        }

        private void Sync()
        {
            _list.Visible = _list.Items.Count > 0;
            _list.Invalidate();
            Invalidate();
        }

        private void DrawRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var g = e.Graphics;
            Gfx.Smooth(g);
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (var brush = new SolidBrush(selected ? Theme.AccentSoft : Theme.Surface)) g.FillRectangle(brush, e.Bounds);
            using (var pen = new Pen(Theme.Hairline, 1f)) g.DrawLine(pen, e.Bounds.X, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(g, (e.Index + 1).ToString(CultureInfo.InvariantCulture), Theme.Small, new Rectangle(e.Bounds.X + 12, e.Bounds.Y, 42, e.Bounds.Height), Theme.Faint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _list.Items[e.Index].ToString(), Theme.Mono, new Rectangle(e.Bounds.X + 54, e.Bounds.Y, e.Bounds.Width - 66, e.Bounds.Height), Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            g.Clear(Theme.Surface);
            if (_list.Items.Count > 0) return;
            Icons.Draw(g, "scan", new RectangleF(Width / 2f - 14, Height / 2f - 58, 28, 28), Theme.InputBorder, 1.8f);
            TextRenderer.DrawText(g, _emptyTitle, Theme.BodyStrong, new Rectangle(0, Height / 2 - 20, Width, 28), Theme.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _emptyHint, Theme.Small, new Rectangle(16, Height / 2 + 12, Width - 32, 52), Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    public class ComboBoxItem
    {
        public string Value { get; set; }
        public string Text { get; set; }

        public ComboBoxItem(string val, string txt)
        {
            Value = val;
            Text = txt;
        }

        public override string ToString()
        {
            return Text;
        }
    }

    public class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    public class BufferedTableLayoutPanel : TableLayoutPanel
    {
        public BufferedTableLayoutPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }

    public class SpacerPanel : Panel
    {
        public SpacerPanel()
        {
            DoubleBuffered = true;
            BackColor = Theme.Ground;
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            BackColor = (Parent != null && Parent.BackColor != Color.Transparent && Parent.BackColor.A > 0)
                ? Parent.BackColor
                : Theme.Ground;
        }
    }

    public static class Ui
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        public static EventHandler Debounced(Action action, int delayMs = 220)
        {
            var timer = new System.Windows.Forms.Timer { Interval = delayMs };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                action();
            };
            return (s, e) =>
            {
                timer.Stop();
                timer.Start();
            };
        }

        private static float _dpiScale = 0f;

        public static float DpiScale
        {
            get
            {
                if (_dpiScale <= 0f)
                {
                    try
                    {
                        uint sysDpi = GetDpiForSystem();
                        if (sysDpi >= 96)
                        {
                            _dpiScale = sysDpi / 96f;
                        }
                    }
                    catch
                    {
                    }
                    if (_dpiScale <= 0f)
                    {
                        try
                        {
                            using (var g = Graphics.FromHwnd(IntPtr.Zero))
                            {
                                _dpiScale = Math.Max(1f, g.DpiX / 96f);
                            }
                        }
                        catch
                        {
                            _dpiScale = 1f;
                        }
                    }
                }
                return _dpiScale;
            }
        }

        public static int Scale(int px)
        {
            return (int)Math.Round(px * DpiScale);
        }

        public static float ScaleF(float px)
        {
            return px * DpiScale;
        }

        public static string Money(decimal value)
        {
            return value.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + " đ";
        }

        public static DataGridView CreateGrid(string emptyTitle, string emptyHint)
        {
            int padX = Scale(12);
            int hdrPadX = Scale(10);
            int hdrPadY = Scale(6);
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Theme.Surface,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                RowHeadersVisible = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                EnableHeadersVisualStyles = false,
                GridColor = Theme.Hairline,
                ColumnHeadersHeight = Scale(48)
            };

            try
            {
                typeof(DataGridView).InvokeMember("DoubleBuffered",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.SetProperty,
                    null, grid, new object[] { true });
            }
            catch
            {
            }

            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.SurfaceTint;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            grid.ColumnHeadersDefaultCellStyle.Font = Theme.Label;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.SurfaceTint;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(hdrPadX, hdrPadY, hdrPadX, hdrPadY);
            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
            grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;

            grid.DefaultCellStyle.BackColor = Theme.Surface;
            grid.DefaultCellStyle.ForeColor = Theme.Ink;
            grid.DefaultCellStyle.Font = Theme.Body;
            grid.DefaultCellStyle.SelectionBackColor = Theme.AccentSoft;
            grid.DefaultCellStyle.SelectionForeColor = Theme.Ink;
            grid.DefaultCellStyle.Padding = new Padding(padX, 0, padX, 0);
            grid.RowTemplate.Height = Scale(52);

            grid.SizeChanged += (s, e) => UpdateGridHeaderHeight(grid);
            grid.ColumnAdded += (s, e) => UpdateGridHeaderHeight(grid);
            grid.ColumnWidthChanged += (s, e) => UpdateGridHeaderHeight(grid);
            grid.ColumnStateChanged += (s, e) => UpdateGridHeaderHeight(grid);
            grid.VisibleChanged += (s, e) => UpdateGridHeaderHeight(grid);

            grid.Tag = new[] { emptyTitle, emptyHint };
            grid.Paint += (s, e) =>
            {
                var texts = grid.Tag as string[];
                if (grid.Rows.Count > 0 || texts == null) return;
                Gfx.Smooth(e.Graphics);
                float sc = e.Graphics.DpiX / 96f;
                int top = grid.ColumnHeadersHeight;
                int mid = top + (grid.Height - top) / 2;
                float iconSz = 32f * sc;
                Icons.Draw(e.Graphics, "scan", new RectangleF(grid.Width / 2f - iconSz / 2f, mid - 66f * sc, iconSz, iconSz), Theme.InputBorder, 1.8f);
                TextRenderer.DrawText(e.Graphics, texts[0], Theme.Heading, new Rectangle(0, mid - (int)Math.Round(22f * sc), grid.Width, (int)Math.Round(32f * sc)), Theme.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, texts[1], Theme.Body, new Rectangle((int)Math.Round(24f * sc), mid + (int)Math.Round(14f * sc), Math.Max(40, grid.Width - (int)Math.Round(48f * sc)), (int)Math.Round(56f * sc)), Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            };
            return grid;
        }

        public static void UpdateGridHeaderHeight(DataGridView grid)
        {
            if (grid == null || grid.IsDisposed || grid.Columns.Count == 0) return;
            int minHeight = Scale(48);
            int maxCap = Scale(120);
            int maxHeight = minHeight;
            Font defaultFont = grid.ColumnHeadersDefaultCellStyle.Font ?? Theme.Label;
            Padding defaultPad = grid.ColumnHeadersDefaultCellStyle.Padding;
            for (int i = 0; i < grid.Columns.Count; i++)
            {
                var col = grid.Columns[i];
                if (!col.Visible) continue;
                string text = col.HeaderText;
                if (string.IsNullOrEmpty(text)) continue;
                Font font = (col.HeaderCell != null && col.HeaderCell.Style != null && col.HeaderCell.Style.Font != null)
                    ? col.HeaderCell.Style.Font
                    : defaultFont;
                Padding pad = (col.HeaderCell != null && col.HeaderCell.Style != null && col.HeaderCell.Style.Padding != Padding.Empty)
                    ? col.HeaderCell.Style.Padding
                    : defaultPad;
                int availW = Math.Max(Scale(24), col.Width - pad.Horizontal - Scale(4));
                int measuredH = TextRenderer.MeasureText(
                    text,
                    font,
                    new Size(availW, int.MaxValue),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
                int needed = measuredH + pad.Vertical + Scale(6);
                if (needed > maxHeight) maxHeight = needed;
            }
            if (maxHeight > maxCap) maxHeight = maxCap;
            if (grid.ColumnHeadersHeight != maxHeight)
            {
                try
                {
                    grid.ColumnHeadersHeight = maxHeight;
                }
                catch (InvalidOperationException)
                {
                    if (grid.IsHandleCreated && !grid.IsDisposed)
                    {
                        grid.BeginInvoke((Action)(() => UpdateGridHeaderHeight(grid)));
                    }
                }
            }
        }

        public static void BatchGridUpdate(DataGridView grid, Action update)
        {
            if (grid == null || grid.IsDisposed || update == null) return;
            bool freeze = grid.IsHandleCreated && grid.Visible;
            if (freeze) SendMessage(grid.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
            grid.SuspendLayout();
            try
            {
                update();
            }
            finally
            {
                grid.ResumeLayout(true);
                if (freeze)
                {
                    SendMessage(grid.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
                    grid.Invalidate(false);
                }
            }
        }

        public static void AlignRight(DataGridViewColumn column)
        {
            column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            column.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        }

        public static Form CreateDialog(string title, int width, int height)
        {
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            int maxW = Math.Max(360, wa.Width - 40);
            int maxH = Math.Max(320, wa.Height - 64);
            int clampedW = Math.Min(width, maxW);
            int clampedH = Math.Min(height, maxH);
            bool needsScroll = clampedW < width || clampedH < height;
            return new Form
            {
                Text = title,
                AutoScaleDimensions = new SizeF(96F, 96F),
                AutoScaleMode = AutoScaleMode.Dpi,
                ClientSize = new Size(clampedW, clampedH),
                AutoScroll = needsScroll,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowIcon = false,
                ShowInTaskbar = false,
                BackColor = Theme.Surface,
                Font = Theme.Body
            };
        }

    }

    public class DialogHeader : Control
    {
        private readonly string _title;
        private readonly string _subtitle;

        public DialogHeader(string title, string subtitle)
        {
            _title = title;
            _subtitle = subtitle;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Height = 74;
            BackColor = Theme.Surface;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.Smooth(g);
            float s = g.DpiX / 96f;
            g.Clear(Theme.Surface);
            int px = Padding.Left;
            int py = Padding.Top;
            int pw = Math.Max(100, Width - Padding.Horizontal);
            TextRenderer.DrawText(g, _title, Theme.Heading, new Rectangle(px, py, pw, (int)Math.Round(32f * s)), Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _subtitle, Theme.Small, new Rectangle(px, py + (int)Math.Round(34f * s), pw, (int)Math.Round(36f * s)), Theme.Muted,
                TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }
}
