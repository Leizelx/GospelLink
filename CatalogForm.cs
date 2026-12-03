using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GospelLink
{
    public partial class CatalogForm : Form
    {
        Panel _content;

        public CatalogForm()
        {
            // Embeddable page: same pattern as InventoryForm (no own sidebar / top bar).
            Text = "GospelLink - Catalog";
            FormBorderStyle = FormBorderStyle.None;
            TopLevel = false;
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;
            Font = Theme.F(9);
            Tag = "KeepOriginalTheme"; // DashboardForm.ApplyThemeToControls skips this page; it themes itself below

            Build();
        }

        /// <summary>Called by DashboardForm when the user switches Light / Dark.</summary>
        public void ApplyTheme(bool dark)
        {
            if (Theme.Dark == dark && _content != null) return;
            Theme.Dark = dark;
            Build();
        }

        void Build()
        {
            SuspendLayout();
            BackColor = Theme.Bg;

            if (_content != null)
            {
                Controls.Remove(_content);
                _content.Dispose();
            }

            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(24, 12, 24, 24) };
            Control[] sections = { BuildTitleRow(), BuildStats(), BuildFilters(), BuildMiddle(), BuildRegister() };
            for (int i = sections.Length - 1; i >= 0; i--) _content.Controls.Add(sections[i]);
            Controls.Add(_content);

            ResumeLayout(true);
        }

        // ---------- helpers ----------
        static Label Lbl(string text, float size, Color color, FontStyle style = FontStyle.Regular, int x = 0, int y = 0, Control parent = null)
        {
            var l = new Label { Text = text, UseMnemonic = false, AutoSize = true, Font = Theme.F(size, style), ForeColor = color, BackColor = Color.Transparent, Location = new Point(x, y) };
            parent?.Controls.Add(l);
            return l;
        }

        static Button Btn(string text, bool primary, int w, int h = 38)
        {
            var b = new Button
            {
                Text = text,
                UseMnemonic = false,
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = Theme.F(9, FontStyle.Bold),
                BackColor = primary ? Theme.Indigo : Theme.Card,
                ForeColor = primary ? Color.White : Theme.Text
            };
            b.FlatAppearance.BorderColor = primary ? Theme.Indigo : Theme.Border;
            return b;
        }

        static Panel Wrap(Control inner, int height, Padding? pad = null)
        {
            var p = new Panel { Dock = DockStyle.Top, Height = height, Padding = pad ?? new Padding(0, 8, 0, 8), BackColor = Color.Transparent };
            inner.Dock = DockStyle.Fill;
            p.Controls.Add(inner);
            return p;
        }

        static TextBox Search(string placeholder, int w)
        {
            var t = new TextBox { PlaceholderText = placeholder, Width = w, BorderStyle = BorderStyle.None, Font = Theme.F(9.5f), ForeColor = Theme.Text, BackColor = Theme.Card };
            return t;
        }

        static ComboBox Combo(int w, params string[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = w, FlatStyle = FlatStyle.Flat, Font = Theme.F(9), BackColor = Theme.Card, ForeColor = Theme.Text };
            c.Items.AddRange(items);
            c.SelectedIndex = 0;
            return c;
        }

        // ---------- title row ----------
        Control BuildTitleRow()
        {
            var row = new Panel { Dock = DockStyle.Top, Height = 120, BackColor = Color.Transparent };
            Lbl("CATALOG STEWARDSHIP  •  Updated 5 mins ago", 7.5f, Theme.Indigo, FontStyle.Bold, 0, 4, row);
            Lbl("Book & Literature Catalog", 20, Theme.Text, FontStyle.Bold, 0, 22, row);
            Lbl("Manage theological titles, ISBN metadata, publisher details, editions, and\ncover media", 9, Theme.Muted, FontStyle.Regular, 0, 66, row);

            var grid = Btn("Grid", true, 70, 32);
            var table = Btn("Table", false, 70, 32);
            var import = Btn("Import MARC21 / ISBN", false, 190);
            var add = Btn("+  Add New Title", true, 160);
            foreach (var b in new[] { grid, table, import, add }) { b.Anchor = AnchorStyles.Top | AnchorStyles.Right; row.Controls.Add(b); }
            row.Resize += (_, _) =>
            {
                add.Location = new Point(row.Width - add.Width, 62);
                import.Location = new Point(row.Width - import.Width, 8);
                table.Location = new Point(import.Left - table.Width - 12, 11);
                grid.Location = new Point(table.Left - grid.Width, 11);
            };
            return row;
        }

        // ---------- stat cards ----------
        Control BuildStats()
        {
            var t = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, BackColor = Color.Transparent };
            for (int i = 0; i < 4; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            void Card(int col, string label, string value, string unit, string foot, Color footColor)
            {
                var c = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(col == 0 ? 0 : 8, 0, col == 3 ? 0 : 8, 0) };
                Lbl(label, 7.5f, Theme.Muted, FontStyle.Bold, 20, 20, c);
                var v = Lbl(value, 24, Theme.Text, FontStyle.Bold, 18, 42, c);
                Lbl(unit, 8, Theme.Muted, FontStyle.Regular, v.PreferredWidth + 22, 66, c);
                Lbl(foot, 8, footColor, FontStyle.Regular, 20, 96, c);
                t.Controls.Add(c, col, 0);
            }
            Card(0, "TOTAL TITLES", "2,500", "unique titles", "▲ +12.4% catalog expansion YoY", Theme.Green);
            Card(1, "PUBLISHERS", "64", "registered", "Crossway, Zondervan, Baker, IV...", Theme.Muted);
            Card(2, "DIGITAL & AUDIO", "340", "formats synced", "●  82 ePub  •  258 Audiobooks", Theme.Indigo);
            Card(3, "NEW RELEASES", "28", "titles", "Current Liturgical Season", Theme.Indigo);
            return Wrap(t, 148);
        }

        // ---------- filters ----------
        Control BuildFilters()
        {
            var card = new CatalogCard();
            var search = new CatalogCard { Size = new Size(220, 36), Location = new Point(16, 14), Radius = 8 };
            var tb = Search("Filter by title, author, or ISBN...", 190);
            tb.Location = new Point(10, 9);
            search.Controls.Add(tb);
            card.Controls.Add(search);

            int x = 250;
            foreach (var c in new[] { Combo(130, "Bibles & Manuscripts", "Devotional", "Theology"),
                                  Combo(120, "Publisher: All", "Crossway", "Zondervan"),
                                  Combo(120, "Language: English", "Filipino", "Spanish"),
                                  Combo(150, "Sort: Newest Added", "Title A-Z", "Price") })
            {
                c.Location = new Point(x, 17); x += c.Width + 10; card.Controls.Add(c);
            }

            Lbl("ACTIVE FILTERS:", 7.5f, Theme.Muted, FontStyle.Bold, 16, 70, card);
            var f1 = new Chip("Category: Bibles  ✕", Theme.IndigoSoft, Theme.Indigo, 26) { Location = new Point(120, 66) };
            var f2 = new Chip("In Stock Only  ✕", Theme.IndigoSoft, Theme.Indigo, 26) { Location = new Point(f1.Right + 8, 66) };
            card.Controls.AddRange(new Control[] { f1, f2 });
            Lbl("Reset Filters", 8, Theme.Indigo, FontStyle.Regular, f2.Right + 14, 72, card);
            var count = Lbl("Showing 1 - 6 of 2,500 titles", 8, Theme.Muted, FontStyle.Regular, 0, 72, card);
            count.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            card.Resize += (_, _) => count.Left = card.Width - count.Width - 16;
            return Wrap(card, 120);
        }

        // ---------- book grid + preview ----------
        Control BuildMiddle()
        {
            var t = new TableLayoutPanel { ColumnCount = 2, BackColor = Color.Transparent };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));

            var books = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
            books.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            books.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            books.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            books.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            books.Margin = new Padding(0);

            books.Controls.Add(BookCard("Crossway Books", "ESV Study Bible (Classic)", "Various Authors & Wayne Grudem", "978-1433502415", "2021 Standard • 2,752 pp", "Hardcover", "In Stock", "₱2,450.00", "500 units whse", Color.FromArgb(70, 50, 40), "Systematic", "Reformation", "Maps"), 0, 0);
            books.Controls.Add(BookCard("Zondervan", "The Purpose Driven Life", "Rick Warren", "978-0310337508", "10th Anniv. • 368 pp", "Paperback", "In Stock", "₱650.00", "300 units whse", Color.FromArgb(150, 110, 70), "Devotional", "Christian Living", "Discipleship"), 1, 0);
            books.Controls.Add(BookCard("Intervarsity Press", "Knowing God (50th Anniv.)", "J.I. Packer", "978-0830848614", "Commemorative • 352 pp", "Paperback", "Re-print Run", "₱820.00", "85 units whse", Color.FromArgb(40, 70, 140), "Theology Proper", "Puritan"), 0, 1);
            books.Controls.Add(BookCard("Zondervan Academic", "Historical Theology", "Gregg R. Allison", "978-0310230137", "1st Edition • 784 pp", "Hardcover", "In Stock", "₱1,980.00", "120 units whse", Color.FromArgb(90, 80, 60), "Patristics", "Ecclesiology"), 1, 1);

            t.Controls.Add(books, 0, 0);
            t.Controls.Add(BuildPreview(), 1, 0);
            return Wrap(t, 580);
        }

        CatalogCard BookCard(string pub, string title, string author, string isbn, string edition, string format,
            string stock, string price, string units, Color cover, params string[] tags)
        {
            var c = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 14, 8) };

            // Cover placeholder - swap for a PictureBox + Image.FromFile(...) with real cover art.
            var cv = new CatalogCard { Size = new Size(76, 108), Location = new Point(16, 16), Fill = cover, Stroke = Color.Transparent, Radius = 6 };
            Lbl(format, 6.5f, Color.White, FontStyle.Bold, 6, 4, cv);
            c.Controls.Add(cv);

            Lbl(pub.ToUpper(), 7.5f, Theme.Indigo, FontStyle.Bold, 106, 16, c);
            var stockChip = new Chip(stock, Theme.IndigoSoft, Theme.Indigo) { Anchor = AnchorStyles.Top | AnchorStyles.Right };
            c.Controls.Add(stockChip);
            c.Resize += (_, _) => stockChip.Location = new Point(c.Width - stockChip.Width - 14, 14);

            Lbl(title, 11.5f, Theme.Text, FontStyle.Bold, 106, 36, c);
            Lbl(author, 8.5f, Theme.Muted, FontStyle.Regular, 106, 62, c);
            Lbl("ISBN-13:  " + isbn, 8, Theme.Muted, FontStyle.Regular, 106, 84, c);
            Lbl("Edition:  " + edition, 8, Theme.Muted, FontStyle.Regular, 106, 104, c);

            var flow = new FlowLayoutPanel { Location = new Point(16, 138), Size = new Size(380, 30), BackColor = Color.Transparent, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            foreach (var tg in tags) flow.Controls.Add(new Chip(tg, Theme.Soft, Theme.Muted));
            c.Controls.Add(flow);

            var line = new Panel { Height = 1, BackColor = Theme.Border, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            var p = Lbl(price, 13, Theme.Text, FontStyle.Bold, 16, 0, c);
            var u = Lbl(units, 8, Theme.Muted, FontStyle.Regular, 0, 0, c);
            var details = Btn("Details", false, 70, 28);
            details.Font = Theme.F(8.5f, FontStyle.Bold); details.ForeColor = Theme.Indigo; details.BackColor = Theme.IndigoSoft;
            details.FlatAppearance.BorderColor = Theme.IndigoSoft;
            c.Controls.AddRange(new Control[] { line, details });
            c.Resize += (_, _) =>
            {
                line.SetBounds(16, c.Height - 56, c.Width - 32, 1);
                p.Top = c.Height - 40; u.Location = new Point(p.Right + 6, c.Height - 33);
                details.Location = new Point(c.Width - details.Width - 16, c.Height - 42);
            };
            return c;
        }

        Control BuildPreview()
        {
            var p = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 8) };
            Lbl("Title Taxonomy\nPreview", 10.5f, Theme.Text, FontStyle.Bold, 44, 18, p);
            Lbl("SKU: BK-001-ESV", 7.5f, Theme.Muted, FontStyle.Regular, 160, 20, p);

            var cv = new CatalogCard { Size = new Size(64, 92), Location = new Point(18, 72), Fill = Color.FromArgb(50, 40, 35), Stroke = Color.Transparent, Radius = 5 };
            p.Controls.Add(cv);
            Lbl("SELECTED ITEM", 7, Theme.Indigo, FontStyle.Bold, 96, 74, p);
            Lbl("Holy Bible (ESV\nClassic Edition)", 11, Theme.Text, FontStyle.Bold, 96, 92, p);
            Lbl("Crossway Imprint • Various Translators", 7.5f, Theme.Muted, FontStyle.Regular, 96, 130, p);
            Lbl("ISBN-13:  978-1433502415", 7.5f, Theme.Muted, FontStyle.Regular, 96, 150, p);

            Lbl("THEOLOGICAL TAXONOMY", 7.5f, Theme.Muted, FontStyle.Bold, 18, 190, p);
            var tags = new FlowLayoutPanel { Location = new Point(18, 210), Size = new Size(300, 80), BackColor = Color.Transparent };
            foreach (var s in new[] { "Soteriology", "Reformation", "Pastoral Ministry", "Canon & Manuscripts", "+ Add Tag" })
                tags.Controls.Add(new Chip(s, Theme.IndigoSoft, Theme.Indigo, 24));
            p.Controls.Add(tags);

            Lbl("WAREHOUSE DISTRIBUTION", 7.5f, Theme.Muted, FontStyle.Bold, 18, 298, p);
            Lbl("Real-time sync", 7.5f, Theme.Indigo, FontStyle.Bold, 230, 298, p);
            var wh = new[] { ("Manila Central Hub", "320 copies"), ("Cebu Regional Depot", "110 copies"), ("Davao Outreach Branch", "70 copies") };
            for (int i = 0; i < wh.Length; i++)
            {
                Lbl("●  " + wh[i].Item1, 8.5f, Theme.Text, FontStyle.Regular, 22, 324 + i * 22, p);
                Lbl(wh[i].Item2, 8.5f, Theme.Text, FontStyle.Bold, 230, 324 + i * 22, p);
            }

            Lbl("FORMAT AVAILABILITY", 7.5f, Theme.Muted, FontStyle.Bold, 18, 400, p);
            var fm = new[] { ("Hardcover", "₱2,450"), ("Genuine Leather", "₱4,200"), ("eBook ePub", "₱790") };
            for (int i = 0; i < fm.Length; i++)
            {
                var b = new CatalogCard { Size = new Size(92, 62), Location = new Point(18 + i * 100, 420), Radius = 8 };
                Lbl(fm[i].Item1, 7, Theme.Muted, FontStyle.Regular, 8, 10, b);
                Lbl(fm[i].Item2, 10, i == 0 ? Theme.Indigo : Theme.Text, FontStyle.Bold, 8, 32, b);
                p.Controls.Add(b);
            }

            var edit = Btn("Edit Metadata", true, 190); edit.Location = new Point(18, 500);
            var qr = Btn("QR", false, 40); qr.Location = new Point(216, 500);
            var share = Btn("⤴", false, 40); share.Location = new Point(262, 500);
            p.Controls.AddRange(new Control[] { edit, qr, share });
            return p;
        }

        // ---------- register ----------
        Control BuildRegister()
        {
            var card = new CatalogCard { Padding = new Padding(1) };

            var head = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Color.Transparent };
            Lbl("Full ISBN Metadata & Inventory Register", 11.5f, Theme.Text, FontStyle.Bold, 18, 14, head);
            Lbl("Standard 48px inventory data rows with live stock count across active distribution channels", 8.5f, Theme.Muted, FontStyle.Regular, 18, 44, head);
            var export = Btn("Export CSV", false, 110, 32); var cols = Btn("Columns", false, 100, 32);
            head.Controls.AddRange(new Control[] { export, cols });
            head.Resize += (_, _) => { export.Location = new Point(head.Width - export.Width - 18, 22); cols.Location = new Point(export.Left - cols.Width - 8, 22); };

            var g = new DataGridView
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackgroundColor = Theme.Card,
                AllowUserToAddRows = false,
                RowHeadersVisible = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Theme.Border,
                EnableHeadersVisualStyles = false,
                ColumnHeadersHeight = 44,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                Font = Theme.F(9)
            };
            g.RowTemplate.Height = 48;
            g.ColumnHeadersDefaultCellStyle.BackColor = Theme.HeaderBg;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.F(7.5f, FontStyle.Bold);
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.HeaderBg;
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.BackColor = Theme.Card;
            g.DefaultCellStyle.SelectionBackColor = Theme.IndigoSoft;
            g.DefaultCellStyle.SelectionForeColor = Theme.Text;

            g.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "", FillWeight = 4 });
            foreach (var (h, w) in new[] { ("ITEM ID", 8), ("TITLE & IMPRINT", 26), ("AUTHOR", 14), ("PUBLISHER", 14), ("CATEGORY", 12), ("UNITS", 8), ("RETAIL PRICE", 12), ("STATUS", 10) })
                g.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, FillWeight = w });
            g.Columns[6].DefaultCellStyle.Alignment = g.Columns[7].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

            g.Rows.Add(false, "BK-001", "Holy Bible (ESV Classic Edition)", "Various Authors", "Crossway", "Bibles", "500", "₱2,450.00", "In Stock");
            g.Rows.Add(false, "BK-002", "The Purpose Driven Life", "Rick Warren", "Zondervan", "Devotional", "300", "₱650.00", "In Stock");
            g.Rows.Add(false, "BK-003", "Steps to Christ", "Ellen G. White", "Review & Herald", "Christian Living", "150", "₱180.00", "In Stock");
            g.Rows.Add(false, "BK-004", "Institutes of the Christian Religion", "John Calvin", "Westminster John Knox", "Theology", "42", "₱3,850.00", "Low Stock");

            g.CellFormatting += (_, e) =>
            {
                if (e.ColumnIndex != 8 || e.Value == null) return;
                bool low = e.Value.ToString() == "Low Stock";
                e.CellStyle.ForeColor = low ? Theme.Amber : Theme.Green;
                e.CellStyle.BackColor = low ? Theme.AmberBg : Theme.GreenBg;
                e.CellStyle.SelectionBackColor = e.CellStyle.BackColor;
                e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
            };

            var foot = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = Theme.Card };
            Lbl("Showing rows per page: 10", 8, Theme.Muted, FontStyle.Regular, 18, 14, foot);
            var pager = Lbl("‹   1   2   3  ...  125   ›", 8.5f, Theme.Indigo, FontStyle.Bold, 0, 14, foot);
            foot.Resize += (_, _) => pager.Left = foot.Width - pager.Width - 18;

            card.Controls.Add(g);
            card.Controls.Add(foot);
            card.Controls.Add(head);
            return Wrap(card, 420);
        }
    }

    // ================= Shared controls =================

    static class Theme
    {
        public static bool Dark;   // set by DashboardForm (light / dark switch)

        public static Color Navy => Color.FromArgb(17, 24, 60);
        public static Color NavyHover => Color.FromArgb(30, 38, 85);
        public static Color Indigo => Color.FromArgb(79, 70, 229);
        public static Color IndigoSoft => Dark ? Color.FromArgb(52, 49, 120) : Color.FromArgb(238, 240, 255);
        public static Color Bg => Dark ? Color.FromArgb(25, 27, 43) : Color.FromArgb(244, 246, 251);
        public static Color Card => Dark ? Color.FromArgb(36, 39, 58) : Color.White;
        public static Color Soft => Dark ? Color.FromArgb(50, 54, 76) : Color.FromArgb(243, 244, 248);
        public static Color HeaderBg => Dark ? Color.FromArgb(46, 49, 70) : Color.FromArgb(249, 250, 252);
        public static Color Border => Dark ? Color.FromArgb(58, 62, 83) : Color.FromArgb(228, 231, 240);
        public static Color Text => Dark ? Color.FromArgb(238, 240, 248) : Color.FromArgb(17, 24, 39);
        public static Color Muted => Dark ? Color.FromArgb(170, 176, 195) : Color.FromArgb(107, 114, 128);
        public static Color GreenBg => Dark ? Color.FromArgb(35, 75, 65) : Color.FromArgb(220, 252, 231);
        public static Color Green => Dark ? Color.FromArgb(74, 222, 128) : Color.FromArgb(22, 101, 52);
        public static Color AmberBg => Dark ? Color.FromArgb(85, 70, 40) : Color.FromArgb(254, 243, 199);
        public static Color Amber => Dark ? Color.FromArgb(255, 205, 100) : Color.FromArgb(146, 64, 14);

        public static Font F(float size, FontStyle s = FontStyle.Regular) => new("Segoe UI", size, s);
    }

    /// <summary>Card with rounded corners and a 1px border.</summary>
    class CatalogCard : Panel
    {
        public int Radius = 12;
        public Color Fill = Theme.Card;
        public Color Stroke = Theme.Border;

        public CatalogCard()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Round(new Rectangle(0, 0, Width - 1, Height - 1), Radius);
            using var b = new SolidBrush(Fill);
            using var pen = new Pen(Stroke);
            e.Graphics.FillPath(b, path);
            if (Stroke != Color.Transparent) e.Graphics.DrawPath(pen, path);
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>Small pill-shaped tag / badge.</summary>
    class Chip : Control
    {
        readonly Color _fill, _fore;

        public Chip(string text, Color fill, Color fore, int height = 22)
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
            Text = text; _fill = fill; _fore = fore;
            Font = Theme.F(8, FontStyle.Regular);
            Margin = new Padding(0, 0, 6, 6);
            Size = new Size(TextRenderer.MeasureText(text, Font).Width + 18, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = CatalogCard.Round(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2 - 2);
            using var b = new SolidBrush(_fill);
            e.Graphics.FillPath(b, path);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, _fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}