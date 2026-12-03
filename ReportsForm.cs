using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace GospelLink
{
    // UI only for now: sample data lives in this file. Needs Theme, CatalogCard and Chip from your Catalog file.
    public partial class ReportsForm : Form
    {
        Panel _content;
        bool _builtDark;
        Font _bold;

        public ReportsForm()
        {
            // Embeddable page, same pattern as the other modules.
            Text = "GospelLink - Reports";
            FormBorderStyle = FormBorderStyle.None;
            TopLevel = false;
            Dock = DockStyle.Fill;
            Font = Theme.F(9);
            Tag = "KeepOriginalTheme";   // DashboardForm skips it; the page themes itself

            Build();
        }

        /// <summary>Called by DashboardForm when the user switches Light / Dark.</summary>
        public void ApplyTheme(bool dark)
        {
            if (_content != null && _builtDark == dark) return;
            Theme.Dark = dark;
            Build();
        }

        void Build()
        {
            SuspendLayout();
            _builtDark = Theme.Dark;
            BackColor = Theme.Bg;

            if (_content != null)
            {
                Controls.Remove(_content);
                _content.Dispose();
            }

            _bold = Theme.F(9, FontStyle.Bold);
            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(24, 12, 24, 24) };
            Control[] sections = { BuildTitleRow(), BuildKpis(), BuildTrendRow(), BuildLiteratureRow(), BuildSyncBar() };
            for (int i = sections.Length - 1; i >= 0; i--) _content.Controls.Add(sections[i]);
            Controls.Add(_content);
            ResumeLayout(true);
        }

        // ---------- helpers ----------
        static Label Lbl(string text, float size, Color color, FontStyle style = FontStyle.Regular, int x = 0, int y = 0, Control parent = null)
        {
            var l = new Label { Text = text, UseMnemonic = false, AutoSize = true, Font = Theme.F(size, style), ForeColor = color, BackColor = Color.Transparent, Location = new Point(x, y) };
            if (parent != null) parent.Controls.Add(l);
            return l;
        }

        /// <summary>One-line label that ends with "..." instead of overflowing. Set Width from a Resize handler.</summary>
        static Label Ellipsis(string text, float size, Color color, FontStyle style, int x, int y, Control parent)
        {
            var l = new Label { Text = text, UseMnemonic = false, AutoEllipsis = true, AutoSize = false, Font = Theme.F(size, style), ForeColor = color, BackColor = Color.Transparent, Location = new Point(x, y), Size = new Size(100, (int)(size * 2.1f) + 4) };
            parent.Controls.Add(l);
            return l;
        }

        /// <summary>Word-wrapped label (fixed size). Set Width from a Resize handler.</summary>
        static Label Para(string text, float size, Color color, int x, int y, int height, Control parent)
        {
            var l = new Label { Text = text, UseMnemonic = false, AutoSize = false, Font = Theme.F(size), ForeColor = color, BackColor = Color.Transparent, Location = new Point(x, y), Size = new Size(100, height) };
            parent.Controls.Add(l);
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

        static Panel Wrap(Control inner, int height)
        {
            var p = new Panel { Dock = DockStyle.Top, Height = height, Padding = new Padding(0, 8, 0, 8), BackColor = Color.Transparent };
            inner.Dock = DockStyle.Fill;
            p.Controls.Add(inner);
            return p;
        }

        /// <summary>Two cards side by side (left/right percentages).</summary>
        static Panel Split(Control left, Control right, int leftPct, int height)
        {
            var t = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, leftPct));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100 - leftPct));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.Dock = DockStyle.Fill; left.Margin = new Padding(0, 8, 8, 8);
            right.Dock = DockStyle.Fill; right.Margin = new Padding(8, 8, 0, 8);
            t.Controls.Add(left, 0, 0);
            t.Controls.Add(right, 1, 0);
            t.Dock = DockStyle.Top;
            t.Height = height;
            return Wrap(t, height);
        }

        /// <summary>Thin separator line that follows the parent's width.</summary>
        static void AddRule(Control parent, int x, Func<int> y)
        {
            var line = new Panel { Height = 1, BackColor = Theme.Border };
            parent.Controls.Add(line);
            parent.Resize += (_, _) => line.SetBounds(x, y(), Math.Max(20, parent.Width - 2 * x), 1);
        }

        /// <summary>Clickable text link.</summary>
        static Label Link(string text, float size, int y, Control parent, Action onClick)
        {
            var l = Lbl(text, size, Theme.Indigo, FontStyle.Bold, 0, y, parent);
            l.Cursor = Cursors.Hand;
            l.Click += (_, _) => onClick();
            return l;
        }

        static string Money(decimal v) { return "₱" + v.ToString("N0"); }

        static void Soon(string what)
        {
            MessageBox.Show(what + " will be connected in the next development phase.", "GospelLink Reports",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        static Color Rose { get { return Theme.Dark ? Color.FromArgb(252, 129, 129) : Color.FromArgb(185, 28, 28); } }
        static Color RoseBg { get { return Theme.Dark ? Color.FromArgb(85, 45, 50) : Color.FromArgb(254, 226, 226); } }

        // ---------- title row ----------
        Control BuildTitleRow()
        {
            var row = new Panel { Dock = DockStyle.Top, Height = 150, BackColor = Color.Transparent };
            var crumb = Lbl("EXECUTIVE ACCOUNTING", 7.5f, Theme.Muted, FontStyle.Regular, 0, 6, row);
            Lbl("•  Q4 AUDIT CYCLE", 7.5f, Theme.Indigo, FontStyle.Bold, crumb.PreferredWidth + 8, 6, row);
            Lbl("Analytics & Financial Reports", 20, Theme.Text, FontStyle.Bold, 0, 28, row);
            Lbl("Comprehensive revenue analytics, inventory turnover, ministry subsidy\ntracking, and literature trends.", 9, Theme.Muted, FontStyle.Regular, 0, 76, row);

            DateTime end = DateTime.Today, start = end.AddDays(-29);
            var range = Btn("▣   " + start.ToString("MMM dd") + " - " + end.ToString("MMM dd, yyyy") + "   (30 Days)   ▾", false, 340, 38);
            var schedule = Btn("✉   Schedule Email", false, 170, 38);
            var export = Btn("⇩   Export Report (PDF / XLSX)", true, 270, 38);
            range.Click += (_, _) => Soon("Changing the reporting period");
            schedule.Click += (_, _) => Soon("Scheduled report emails");
            export.Click += (_, _) => Soon("Exporting the report");

            foreach (var b in new[] { range, schedule, export }) { b.Anchor = AnchorStyles.Top | AnchorStyles.Right; row.Controls.Add(b); }
            row.Resize += (_, _) =>
            {
                schedule.Location = new Point(row.Width - schedule.Width, 20);
                range.Location = new Point(schedule.Left - range.Width - 10, 20);
                export.Location = new Point(row.Width - export.Width, 68);
            };
            return row;
        }

        // ---------- KPI cards ----------
        Control BuildKpis()
        {
            var t = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, BackColor = Color.Transparent };
            for (int i = 0; i < 4; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            void Card(int col, string caption, string glyph, string value, string badge, bool soft, string note)
            {
                var c = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(col == 0 ? 0 : 8, 0, col == 3 ? 0 : 8, 0) };
                Lbl(caption, 7.5f, Theme.Muted, FontStyle.Regular, 22, 26, c);

                var icon = new CatalogCard { Size = new Size(34, 34), Fill = Theme.IndigoSoft, Stroke = Color.Transparent, Radius = 8 };
                Lbl(glyph, 11, Theme.Indigo, FontStyle.Bold, 8, 6, icon);
                c.Controls.Add(icon);
                c.Resize += (_, _) => icon.Location = new Point(c.Width - icon.Width - 18, 18);

                Lbl(value, 26, Theme.Text, FontStyle.Bold, 20, 58, c);

                var chip = soft ? new Chip(badge, Theme.IndigoSoft, Theme.Indigo, 22) : new Chip(badge, Theme.GreenBg, Theme.Green, 22);
                chip.Location = new Point(22, 118);
                c.Controls.Add(chip);
                Lbl(note, 8, Theme.Muted, FontStyle.Regular, chip.Right + 6, 121, c);
                t.Controls.Add(c, col, 0);
            }

            Card(0, "GROSS REVENUE", "₱", "₱482,650", "↗ +18.4%", false, "vs prior 30-day window");
            Card(1, "NET PROFIT MARGIN", "⌂", "28.5%", "✓ Healthy", false, "After publisher royalty costs");
            Card(2, "UNITS CIRCULATED", "▤", "1,840", "↗ +11.2%", false, "Bibles & theology volumes");
            Card(3, "MINISTRY SUBSIDY FUND", "♥", "₱42,100", "✓ Distributed", true, "Grant-aided prison & youth missions");
            return Wrap(t, 184);
        }

        // ---------- revenue trajectory + category distribution ----------
        Control BuildTrendRow()
        {
            return Split(BuildTrajectory(), BuildCategories(), 64, 530);
        }

        Control BuildTrajectory()
        {
            var card = new CatalogCard();
            Lbl("Revenue & Sales Trajectory", 12, Theme.Text, FontStyle.Bold, 24, 22, card);
            var sub = Para("Daily sales volume with Sunday peaks and national pastor conference surges", 8.5f, Theme.Muted, 24, 50, 34, card);

            var legend = new Panel { Height = 24, BackColor = Color.Transparent };
            int lx = 0;
            foreach (var (text, color) in new[] { ("Direct Sales", ReportsChart.LineColor), ("Church Orders", ReportsChart.SoftColor) })
            {
                Lbl("●", 9, color, FontStyle.Regular, lx, 2, legend);
                var t = Lbl(text, 8.5f, Theme.Text, FontStyle.Regular, lx + 16, 3, legend);
                lx += t.PreferredWidth + 34;
            }
            legend.Width = lx;
            card.Controls.Add(legend);

            var chart = new ReportsChart();
            card.Controls.Add(chart);

            var insight = new CatalogCard { Radius = 8, Fill = Theme.IndigoSoft, Stroke = Color.Transparent };
            Lbl("↗", 12, Theme.Indigo, FontStyle.Bold, 16, 18, insight);
            var text2 = Para("Sunday Peak Velocity: Church bulk purchases drive 44% of weekly volume.", 8.5f, Theme.Text, 42, 12, 40, insight);
            var hourly = Link("View Hourly Breakout  ›", 8.5f, 22, insight, () => Soon("The hourly breakout"));
            card.Controls.Add(insight);
            insight.Resize += (_, _) =>
            {
                hourly.Left = insight.Width - hourly.Width - 18;
                text2.Width = Math.Max(60, hourly.Left - 54);
            };

            card.Resize += (_, _) =>
            {
                sub.Width = Math.Max(100, card.Width - 48 - legend.Width - 16);
                legend.Location = new Point(card.Width - legend.Width - 24, 24);
                chart.SetBounds(24, 100, Math.Max(100, card.Width - 48), Math.Max(80, card.Height - 100 - 104));
                insight.SetBounds(24, card.Height - 84, Math.Max(100, card.Width - 48), 64);
            };
            return card;
        }

        Control BuildCategories()
        {
            var card = new CatalogCard();
            Lbl("Category Distribution", 12, Theme.Text, FontStyle.Bold, 24, 22, card);
            Lbl("Sales share by literature genre", 8.5f, Theme.Muted, FontStyle.Regular, 24, 50, card);
            var dots = Lbl("⋮", 14, Theme.Muted, FontStyle.Bold, 0, 20, card);
            dots.Cursor = Cursors.Hand;
            dots.Click += (_, _) => Soon("Chart options");
            AddRule(card, 24, () => 82);

            var cats = new[]
            {
            ("Bibles & Study Editions", 38, 183400m),
            ("Devotionals & Guides", 24, 115830m),
            ("Academic & Pastoral Theology", 20, 96530m),
            ("Christian Living & Discipleship", 12, 57920m),
            ("Youth & Children's Ministry", 6, 28970m),
        };

            var segments = new SegmentBar { Parts = cats.Select(c => (double)c.Item2).ToArray(), Colors = Enumerable.Range(0, cats.Length).Select(CatColor).ToArray() };
            card.Controls.Add(segments);

            var pctLbls = new Label[cats.Length];
            var tracks = new Panel[cats.Length];
            var fills = new Panel[cats.Length];
            for (int i = 0; i < cats.Length; i++)
            {
                int y = 126 + i * 46;
                var swatch = new CatalogCard { Size = new Size(12, 12), Location = new Point(24, y + 4), Fill = CatColor(i), Stroke = Color.Transparent, Radius = 3 };
                card.Controls.Add(swatch);
                Lbl(cats[i].Item1, 9, Theme.Text, FontStyle.Regular, 46, y, card);
                pctLbls[i] = Lbl(cats[i].Item2 + "%  (" + Money(cats[i].Item3) + ")", 9, Theme.Muted, FontStyle.Regular, 0, y, card);

                tracks[i] = new Panel { Height = 5, BackColor = Theme.IndigoSoft, Location = new Point(24, y + 26) };
                fills[i] = new Panel { Height = 5, BackColor = CatColor(i), Dock = DockStyle.Left };
                tracks[i].Controls.Add(fills[i]);
                card.Controls.Add(tracks[i]);
            }

            AddRule(card, 24, () => card.Height - 66);
            Lbl("Total Units Cataloged: 5 Active Disciplines", 8, Theme.Muted, FontStyle.Regular, 24, 0, card).Name = "footLeft";
            var reclassify = Link("Reclassify Genres", 8, 0, card, () => Soon("Reclassifying genres"));

            card.Resize += (_, _) =>
            {
                dots.Left = card.Width - dots.Width - 22;
                segments.SetBounds(24, 98, Math.Max(100, card.Width - 48), 14);
                for (int i = 0; i < cats.Length; i++)
                {
                    pctLbls[i].Left = card.Width - pctLbls[i].Width - 24;
                    tracks[i].Width = Math.Max(40, card.Width - 48);
                    fills[i].Width = (int)(tracks[i].Width * cats[i].Item2 / 100.0);
                }
                foreach (Control c in card.Controls)
                    if (c.Name == "footLeft") c.Top = card.Height - 46;
                reclassify.Location = new Point(card.Width - reclassify.Width - 24, card.Height - 46);
            };
            return card;
        }

        static Color CatColor(int i)
        {
            Color[] light =
            {
            Color.FromArgb(49, 46, 200), Color.FromArgb(99, 93, 232), Color.FromArgb(12, 74, 110),
            Color.FromArgb(196, 198, 234), Color.FromArgb(203, 205, 222)
        };
            Color[] dark =
            {
            Color.FromArgb(99, 102, 241), Color.FromArgb(139, 92, 246), Color.FromArgb(45, 170, 200),
            Color.FromArgb(100, 112, 170), Color.FromArgb(78, 86, 118)
        };
            return (Theme.Dark ? dark : light)[i % 5];
        }

        // ---------- top literature + turnover alerts ----------
        Control BuildLiteratureRow()
        {
            return Split(BuildTopLiterature(), BuildTurnover(), 56, 590);
        }

        Control BuildTopLiterature()
        {
            var card = new CatalogCard { Padding = new Padding(1) };

            var head = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = Color.Transparent };
            var icon = new CatalogCard { Size = new Size(36, 36), Location = new Point(24, 22), Fill = Theme.IndigoSoft, Stroke = Color.Transparent, Radius = 8 };
            Lbl("♛", 11, Theme.Indigo, FontStyle.Bold, 9, 7, icon);
            head.Controls.Add(icon);
            Lbl("Top Performing Literature", 12, Theme.Text, FontStyle.Bold, 70, 18, head);
            Lbl("Q4 Bestsellers & ministry replenishment rankings", 8.5f, Theme.Muted, FontStyle.Regular, 70, 44, head);
            var view = Link("View Full Catalog  →", 9, 26, head, () => Soon("The full catalog"));
            head.Resize += (_, _) => view.Left = head.Width - view.Width - 24;

            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackgroundColor = Theme.Card,
                AllowUserToAddRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Theme.Border,
                EnableHeadersVisualStyles = false,
                ColumnHeadersHeight = 46,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                Font = Theme.F(9),
                ScrollBars = ScrollBars.None
            };
            grid.RowTemplate.Height = 74;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.HeaderBg;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.HeaderBg;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted;
            grid.ColumnHeadersDefaultCellStyle.Font = Theme.F(7.5f, FontStyle.Bold);
            grid.DefaultCellStyle.BackColor = Theme.Card;
            grid.DefaultCellStyle.ForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Theme.IndigoSoft;
            grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;

            foreach (var (h, w) in new[] { ("TITLE & PUBLISHER", 40), ("AUTHOR", 16), ("SOLD COPIES", 12), ("REVENUE", 16), ("STATUS", 16) })
                grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, FillWeight = w, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns[0].DefaultCellStyle.Padding = new Padding(52, 0, 0, 0);
            grid.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            grid.Columns[2].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            grid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            grid.Columns[3].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;

            grid.Rows.Add("Holy Bible (ESV Classic Edition)\nCrossway • Leather Imprint", "Various", "240", "₱204,000", "In Stock");
            grid.Rows.Add("The Purpose Driven Life\nZondervan • Hardcover", "Rick Warren", "185", "₱83,250", "In Stock");
            grid.Rows.Add("Knowing God\nIVP Books • Anniversary Edition", "J.I. Packer", "95", "₱49,400", "Low Stock");
            grid.Rows.Add("Mere Christianity\nHarperOne • Paperback", "C.S. Lewis", "82", "₱32,390", "In Stock");
            grid.ClearSelection();

            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0) return;
                if (e.ColumnIndex == 3) e.CellStyle.Font = _bold;
                else if (e.ColumnIndex == 4)
                {
                    bool low = Convert.ToString(e.Value) == "Low Stock";
                    e.CellStyle.ForeColor = low ? Theme.Amber : Theme.Indigo;
                    e.CellStyle.BackColor = low ? Theme.AmberBg : Theme.IndigoSoft;
                    e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
                    e.CellStyle.SelectionBackColor = e.CellStyle.BackColor;
                    e.CellStyle.Font = _bold;
                }
            };

            // small book icon at the start of each title cell
            grid.CellPainting += (_, e) =>
            {
                if (e.ColumnIndex != 0 || e.RowIndex < 0) return;
                e.Paint(e.CellBounds, DataGridViewPaintParts.All);
                var r = new Rectangle(e.CellBounds.X + 12, e.CellBounds.Y + (e.CellBounds.Height - 32) / 2, 32, 32);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = CatalogCard.Round(r, 8))
                using (var br = new SolidBrush(Theme.IndigoSoft))
                    e.Graphics.FillPath(br, path);
                TextRenderer.DrawText(e.Graphics, "▯", Theme.F(11, FontStyle.Bold), r, Theme.Indigo,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                e.Handled = true;
            };

            var foot = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Theme.Card };
            Lbl("Aggregated from POS Terminal #1 & Online Seminary Bookstore", 8, Theme.Muted, FontStyle.Regular, 24, 22, foot);
            var total = Lbl("Total Titles Active: 412", 8, Theme.Indigo, FontStyle.Bold, 0, 22, foot);
            foot.Resize += (_, _) => total.Left = foot.Width - total.Width - 24;

            card.Controls.Add(grid);
            card.Controls.Add(foot);
            card.Controls.Add(head);
            return card;
        }

        Control BuildTurnover()
        {
            var card = new CatalogCard();
            Lbl("⚠", 18, Rose, FontStyle.Regular, 22, 26, card);
            Lbl("Turnover & Aging Stock\nAlerts", 12, Theme.Text, FontStyle.Bold, 54, 18, card);
            var actions = new Chip("3 Action Items", RoseBg, Rose, 26);
            card.Controls.Add(actions);
            Lbl("Fast movers vs sluggish theological works", 8.5f, Theme.Muted, FontStyle.Regular, 54, 68, card);
            AddRule(card, 24, () => 104);

            // two metric boxes
            var boxL = new CatalogCard { Radius = 8, Height = 88, Location = new Point(24, 120) };
            Lbl("Inventory Turnover Rate", 8, Theme.Muted, FontStyle.Regular, 14, 10, boxL);
            var v1 = Lbl("4.2x", 20, Theme.Text, FontStyle.Bold, 12, 26, boxL);
            Lbl("(Healthy)", 8, Theme.Indigo, FontStyle.Regular, v1.PreferredWidth + 14, 40, boxL);
            Lbl("Target: 3.8x / annum", 8, Theme.Muted, FontStyle.Regular, 14, 64, boxL);

            var boxR = new CatalogCard { Radius = 8, Height = 88 };
            Lbl("Dead Stock Ratio", 8, Theme.Muted, FontStyle.Regular, 14, 10, boxR);
            var v2 = Lbl("6.8%", 20, Rose, FontStyle.Bold, 12, 26, boxR);
            Lbl("(Alert)", 8, Rose, FontStyle.Regular, v2.PreferredWidth + 14, 40, boxR);
            Lbl("Threshold: < 5.0%", 8, Theme.Muted, FontStyle.Regular, 14, 64, boxR);
            card.Controls.Add(boxL);
            card.Controls.Add(boxR);

            // alert rows
            var a1 = AlertRow("Systematic Theology (Hardcover Vol III)", "48 units unsold > 120 days • Capital locked: ₱38,400", "Discount", false, out Action<int> l1);
            var a2 = AlertRow("Ancient Hebrew Lexicon for Pastors", "22 units unsold > 90 days • Capital locked: ₱26,400", "Bundle", false, out Action<int> l2);
            var a3 = AlertRow("ESV Study Bible (Indexed Black)", "Only 14 left in stock • Run-rate exhausts in 5 days", "Re-order", true, out Action<int> l3);
            a1.Location = new Point(24, 224); a1.Height = 76;
            a2.Location = new Point(24, 310); a2.Height = 76;
            a3.Location = new Point(24, 396); a3.Height = 80;
            card.Controls.Add(a1); card.Controls.Add(a2); card.Controls.Add(a3);

            AddRule(card, 24, () => card.Height - 62);
            var auto = Para("Automated by GospelLink Supply Chain Engine", 8, Theme.Muted, 24, 0, 34, card);
            var wizard = Link("Run Liquidation\nWizard", 8, 0, card, () => Soon("The liquidation wizard"));

            card.Resize += (_, _) =>
            {
                actions.Location = new Point(card.Width - actions.Width - 22, 22);
                int w = Math.Max(100, card.Width - 48);
                int bw = (w - 12) / 2;
                boxL.Width = bw;
                boxR.SetBounds(24 + bw + 12, 120, bw, 88);
                foreach (Control a in new Control[] { a1, a2, a3 }) a.Width = w;
                l1(w); l2(w); l3(w);
                auto.SetBounds(24, card.Height - 52, Math.Max(60, card.Width - 48 - 120), 34);
                wizard.Location = new Point(card.Width - wizard.Width - 24, card.Height - 52);
            };
            return card;
        }

        /// <summary>One alert row: title, detail line and an action chip/button on the right.</summary>
        CatalogCard AlertRow(string title, string detail, string action, bool urgent, out Action<int> layout)
        {
            var row = new CatalogCard { Radius = 8 };
            if (urgent) { row.Fill = Theme.IndigoSoft; row.Stroke = Theme.Indigo; }

            var t = Ellipsis(title, 8.5f, urgent ? Theme.Indigo : Theme.Text, FontStyle.Bold, 14, 10, row);
            var d = Para(detail, 7.8f, Theme.Muted, 14, 30, 36, row);

            Control act;
            if (urgent)
            {
                var b = Btn(action, true, 74, 40);
                b.Font = Theme.F(8, FontStyle.Bold);
                b.Click += (_, _) => Soon("Re-ordering");
                act = b;
            }
            else
            {
                act = new Chip(action, Theme.IndigoSoft, Theme.Indigo, 24);
            }
            row.Controls.Add(act);

            layout = w =>
            {
                act.Location = new Point(w - act.Width - 12, (row.Height - act.Height) / 2);
                t.Width = Math.Max(40, act.Left - 24);
                d.Width = Math.Max(40, act.Left - 24);
            };
            return row;
        }

        // ---------- sync bar ----------
        Control BuildSyncBar()
        {
            var card = new CatalogCard();
            var icon = new CatalogCard { Size = new Size(58, 58), Location = new Point(24, 22), Fill = Theme.Navy, Stroke = Color.Transparent, Radius = 14 };
            var glyph = Lbl("⟳", 20, Color.White, FontStyle.Bold, 0, 0, icon);
            glyph.Location = new Point((58 - glyph.PreferredWidth) / 2, (58 - glyph.PreferredHeight) / 2);
            card.Controls.Add(icon);

            var title = Lbl("Distributor ISBN & Warehouse Multi-Node Sync", 12, Theme.Text, FontStyle.Bold, 100, 20, card);
            card.Controls.Add(new Chip("Active & Synced", Theme.GreenBg, Theme.Green, 22) { Location = new Point(100 + title.PreferredWidth + 12, 22) });
            var sub = Para("Cross-verified with Manila Central Hub, Cebu Regional Depot, and Davao Mission Bookstore nodes.", 8.5f, Theme.Muted, 100, 50, 36, card);

            var audit = Btn("Audit Discrepancies", false, 180, 40);
            var force = Btn("⇆  Force Global Sync", true, 190, 40);
            audit.Click += (_, _) => Soon("The discrepancy audit");
            force.Click += (_, _) => Soon("The global sync");
            card.Controls.Add(audit);
            card.Controls.Add(force);

            card.Resize += (_, _) =>
            {
                force.Location = new Point(card.Width - force.Width - 24, 30);
                audit.Location = new Point(force.Left - audit.Width - 12, 30);
                sub.Width = Math.Max(100, audit.Left - 100 - 20);
            };
            return Wrap(card, 124);
        }
    }

    /// <summary>Segmented horizontal bar (category distribution).</summary>
    class SegmentBar : Control
    {
        public double[] Parts = new double[0];
        public Color[] Colors = new Color[0];

        public SegmentBar()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            double total = Parts.Sum();
            if (total <= 0 || Width < 10) return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var clip = CatalogCard.Round(new Rectangle(0, 0, Width - 1, Height - 1), Math.Max(2, Height / 2 - 1)))
            {
                g.SetClip(clip);
                double x = 0;
                for (int i = 0; i < Parts.Length; i++)
                {
                    double w = Width * Parts[i] / total;
                    using (var br = new SolidBrush(Colors[i % Colors.Length]))
                        g.FillRectangle(br, (float)x, 0, (float)w + 1, Height);
                    x += w;
                    if (i < Parts.Length - 1)
                        using (var gap = new Pen(Theme.Card, 2f))
                            g.DrawLine(gap, (float)x, 0, (float)x, Height);
                }
                g.ResetClip();
            }
        }
    }

    /// <summary>Smooth revenue trajectory chart (direct sales + dotted church-orders trend) - theme aware.</summary>
    class ReportsChart : Control
    {
        public static Color LineColor { get { return Theme.Dark ? Color.FromArgb(129, 140, 248) : Color.FromArgb(49, 46, 200); } }
        public static Color SoftColor { get { return Theme.Dark ? Color.FromArgb(120, 132, 190) : Color.FromArgb(190, 196, 235); } }

        static readonly float[] Sales = { 0.10f, 0.30f, 0.50f, 0.20f, 0.02f, 0.35f, 0.62f, 0.40f, 0.28f, 0.70f, 1.00f, 0.62f };
        static readonly float[] Trend = { 0.08f, 0.12f, 0.17f, 0.22f, 0.27f, 0.31f, 0.35f, 0.39f, 0.43f, 0.47f, 0.52f, 0.56f };

        public ReportsChart()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent;
        }

        // evenly spaced date labels ending with "Today" (the 30-day window)
        static string[] XLabels()
        {
            DateTime start = DateTime.Today.AddDays(-29);
            var labels = new string[6];
            for (int i = 0; i < 5; i++)
            {
                DateTime d = start.AddDays(i * 6);
                labels[i] = d.ToString("MMM dd") + (d.DayOfWeek == DayOfWeek.Sunday ? " (Sun)" : "");
            }
            labels[5] = "Today";
            return labels;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var plot = new Rectangle(8, 8, Width - 18, Height - 34 - 8);
            if (plot.Width < 40 || plot.Height < 40) return;

            using (var gridPen = new Pen(Theme.Border))
                for (int i = 0; i <= 4; i++)
                {
                    int y = plot.Top + i * plot.Height / 4;
                    g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                }

            PointF[] Pts(float[] v)
            {
                var p = new PointF[v.Length];
                for (int i = 0; i < v.Length; i++)
                    p[i] = new PointF(plot.Left + plot.Width * i / (float)(v.Length - 1), plot.Bottom - v[i] * plot.Height);
                return p;
            }

            PointF[] sales = Pts(Sales), trend = Pts(Trend);

            using (var path = new GraphicsPath())
            {
                path.AddCurve(sales, 0.45f);
                path.AddLine(sales[sales.Length - 1], new PointF(plot.Right, plot.Bottom));
                path.AddLine(new PointF(plot.Right, plot.Bottom), new PointF(plot.Left, plot.Bottom));
                path.CloseFigure();
                using (var br = new LinearGradientBrush(plot, Color.FromArgb(Theme.Dark ? 80 : 60, LineColor), Color.FromArgb(0, LineColor), 90f))
                    g.FillPath(br, path);
            }

            using (var pen = new Pen(SoftColor, 2f) { DashStyle = DashStyle.Dot })
                g.DrawCurve(pen, trend, 0.3f);
            using (var pen = new Pen(LineColor, 2.5f))
                g.DrawCurve(pen, sales, 0.45f);

            using (var ring = new Pen(LineColor, 2f))
            using (var fill = new SolidBrush(Theme.Card))
                foreach (int i in new[] { 2, 6, 9, 10, 11 })
                {
                    g.FillEllipse(fill, sales[i].X - 4, sales[i].Y - 4, 8, 8);
                    g.DrawEllipse(ring, sales[i].X - 4, sales[i].Y - 4, 8, 8);
                }

            string[] labels = XLabels();
            using (var f = Theme.F(8))
                for (int i = 0; i < labels.Length; i++)
                {
                    Size size = TextRenderer.MeasureText(labels[i], f);
                    int cx = plot.Left + plot.Width * i / (labels.Length - 1);
                    int x = i == 0 ? plot.Left : i == labels.Length - 1 ? plot.Right - size.Width : cx - size.Width / 2;
                    TextRenderer.DrawText(g, labels[i], f, new Point(x, plot.Bottom + 12), Theme.Muted, TextFormatFlags.NoPrefix);
                }
        }
    }
}