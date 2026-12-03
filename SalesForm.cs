using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace GospelLink
{
    // Self-contained: only needs Theme, CatalogCard and Chip from your Catalog/CatalogForm file.
    public partial class SalesForm : Form
    {
        Panel _content;
        bool _builtDark, _dirty;
        DataGridView _grid;
        Label _showing;
        FlowLayoutPanel _pager;
        Panel _foot;
        string _channel = "All Channels";
        int _page = 1;
        const int PageSize = 5;
        List<Sale> _rows = new List<Sale>();   // orders currently shown (same order as grid rows)
        Font _bold;

        // ---------- sales data (kept inside this page) ----------
        const decimal OpeningBalance = 5000m;          // register drawer opening cash
        const decimal MinistryDiscountRate = 0.10m;    // Church Bulk orders get a ministry discount

        class Book
        {
            public string Sku = "", Title = "";
            public decimal Price;
            public int Stock;
        }

        class Sale
        {
            public string Id = "", Customer = "", Channel = "", Sku = "", ProductTitle = "", Payment = "", Status = "";
            public DateTime Date;
            public int Quantity;
            public decimal Total, Discount;

            public string ItemsText
            {
                get { return Quantity + (Quantity == 1 ? " item" : " items") + " (" + ProductTitle + ")"; }
            }

            public string TimeText
            {
                get
                {
                    string t = Date.ToString("hh:mm tt");
                    if (Date.Date == DateTime.Today) return "Today, " + t;
                    if (Date.Date == DateTime.Today.AddDays(-1)) return "Yesterday, " + t;
                    return Date.ToString("MMM dd") + ", " + t;
                }
            }
        }

        // static, so the data survives when the page is rebuilt or reopened
        static readonly List<Book> Books = new List<Book>
    {
        new Book { Sku = "BK-001", Title = "Holy Bible (ESV Classic Edition)", Price = 850, Stock = 500 },
        new Book { Sku = "BK-002", Title = "The Purpose Driven Life", Price = 450, Stock = 300 },
        new Book { Sku = "BK-003", Title = "Steps to Christ", Price = 180, Stock = 150 },
        new Book { Sku = "BK-004", Title = "Mere Christianity", Price = 395, Stock = 12 },
        new Book { Sku = "BK-005", Title = "Knowing God", Price = 520, Stock = 4 },
        new Book { Sku = "BK-006", Title = "The Cost of Discipleship", Price = 580, Stock = 0 },
    };

        static readonly List<Sale> Sales = SeedSales();   // newest first

        static List<Sale> SeedSales()
        {
            DateTime d = DateTime.Today;
            return new List<Sale>
        {
            NewSale("ORD-8492", d.AddHours(11).AddMinutes(42), "Pastor Marcus Bell (Grace Chapel)", "Counter", "BK-001", 4, "Cash"),
            NewSale("ORD-8491", d.AddHours(11).AddMinutes(15), "Maria Santos", "Webstore", "BK-002", 2, "GCash"),
            NewSale("ORD-8490", d.AddHours(10).AddMinutes(30), "Dr. Julian Thorne", "Counter", "BK-005", 1, "Credit Card"),
            NewSale("ORD-8489", d.AddHours(9).AddMinutes(15), "Faith Academy Library", "Church Bulk", "BK-001", 12, "Invoice Net 30"),
            NewSale("ORD-8488", d.AddDays(-1).AddHours(16).AddMinutes(50), "David Kim", "Counter", "BK-003", 1, "Cash"),
        };
        }

        static Sale NewSale(string id, DateTime date, string customer, string channel, string sku, int qty, string payment)
        {
            Book b = Books.First(x => x.Sku == sku);
            decimal gross = b.Price * qty;
            decimal discount = channel == "Church Bulk" ? Math.Round(gross * MinistryDiscountRate, 2) : 0m;
            return new Sale
            {
                Id = id,
                Date = date,
                Customer = customer,
                Channel = channel,
                Sku = b.Sku,
                ProductTitle = b.Title,
                Quantity = qty,
                Payment = payment,
                Total = gross - discount,
                Discount = discount,
                Status = payment == "Invoice Net 30" ? "Pending" : "Paid"
            };
        }

        static IEnumerable<Sale> TodayOrders() { return Sales.Where(o => o.Date.Date == DateTime.Today); }

        static decimal CashInTill
        {
            get { return OpeningBalance + TodayOrders().Where(o => o.Payment == "Cash").Sum(o => o.Total); }
        }

        static string NextOrderId()
        {
            int max = 8000;
            foreach (Sale o in Sales)
            {
                int n;
                if (o.Id.StartsWith("ORD-") && int.TryParse(o.Id.Substring(4), out n) && n > max) max = n;
            }
            return "ORD-" + (max + 1);
        }

        /// <summary>Records a sale and deducts the stock. Returns an error message, or null on success.</summary>
        string RecordSale(string customer, string channel, Book b, int qty, string payment)
        {
            if (b == null) return "Please choose a book.";
            if (qty <= 0) return "Quantity must be at least 1.";
            if (b.Stock < qty) return "Only " + b.Stock + " copies of \"" + b.Title + "\" are available.";

            b.Stock -= qty;
            Sales.Insert(0, NewSale(NextOrderId(), DateTime.Now, customer, channel, b.Sku, qty, payment));

            _dirty = true;
            if (IsHandleCreated) BeginInvoke(new Action(RefreshIfDirty));
            return null;
        }

        public SalesForm()
        {
            // Embeddable page, same pattern as InventoryForm / CatalogForm.
            Text = "GospelLink - Sales";
            FormBorderStyle = FormBorderStyle.None;
            TopLevel = false;
            Dock = DockStyle.Fill;
            Font = Theme.F(9);
            Tag = "KeepOriginalTheme"; // DashboardForm.ApplyThemeToControls skips it; the page themes itself

            Build();

            VisibleChanged += (_, _) => { if (Visible && _dirty) RefreshIfDirty(); };
        }

        /// <summary>Called by DashboardForm when the user switches Light / Dark.</summary>
        public void ApplyTheme(bool dark)
        {
            if (_content != null && _builtDark == dark) return;
            Theme.Dark = dark;
            Build();
        }

        void RefreshIfDirty()
        {
            if (!_dirty || IsDisposed) return;
            Point pos = _content != null ? _content.AutoScrollPosition : Point.Empty;
            Build();
            _content.AutoScrollPosition = new Point(-pos.X, -pos.Y);
        }

        void Build()
        {
            SuspendLayout();
            _builtDark = Theme.Dark;
            _dirty = false;
            BackColor = Theme.Bg;

            if (_content != null)
            {
                Controls.Remove(_content);
                _content.Dispose();
            }

            _bold = Theme.F(9, FontStyle.Bold);
            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(24, 12, 24, 24) };
            Control[] sections = { BuildTitleRow(), BuildKpis(), BuildMiddle(), BuildTransactions() };
            for (int i = sections.Length - 1; i >= 0; i--) _content.Controls.Add(sections[i]);
            Controls.Add(_content);

            FillGrid();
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

        static Panel Wrap(Control inner, int height)
        {
            var p = new Panel { Dock = DockStyle.Top, Height = height, Padding = new Padding(0, 8, 0, 8), BackColor = Color.Transparent };
            inner.Dock = DockStyle.Fill;
            p.Controls.Add(inner);
            return p;
        }

        static ComboBox Combo(int w, params string[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = w, FlatStyle = FlatStyle.Flat, Font = Theme.F(9), BackColor = Theme.Card, ForeColor = Theme.Text };
            c.Items.AddRange(items);
            c.SelectedIndex = 0;
            return c;
        }

        static void Soon(string what)
        {
            MessageBox.Show(what + " will be connected in the next development phase.", "GospelLink Sales",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---------- title row ----------
        Control BuildTitleRow()
        {
            var row = new Panel { Dock = DockStyle.Top, Height = 120, BackColor = Color.Transparent };
            Lbl("Sales & Point of Sale (POS)", 20, Theme.Text, FontStyle.Bold, 0, 14, row);
            Lbl("Monitor transactions, cashier register sessions, ministry orders, and\ndaily revenue.", 9, Theme.Muted, FontStyle.Regular, 0, 58, row);

            var download = Btn("Download Sales Report", false, 190, 36);
            var openPos = Btn("Open POS Register", false, 170, 36);
            openPos.ForeColor = Theme.Indigo;
            openPos.FlatAppearance.BorderColor = Theme.Indigo;
            var newSale = Btn("+  New Manual Sale", true, 190, 38);

            download.Click += (_, _) => ExportCsv();
            openPos.Click += (_, _) => Soon("The POS register");
            newSale.Click += (_, _) => ShowNewSaleDialog();

            foreach (var b in new[] { download, openPos, newSale }) { b.Anchor = AnchorStyles.Top | AnchorStyles.Right; row.Controls.Add(b); }
            row.Resize += (_, _) =>
            {
                openPos.Location = new Point(row.Width - openPos.Width, 10);
                download.Location = new Point(openPos.Left - download.Width - 12, 10);
                newSale.Location = new Point(row.Width - newSale.Width, 62);
            };
            return row;
        }

        // ---------- KPI cards (calculated from the sales list) ----------
        Control BuildKpis()
        {
            List<Sale> today = TodayOrders().ToList();
            decimal revenue = today.Sum(o => o.Total);
            int count = today.Count;
            decimal avg = count == 0 ? 0m : revenue / count;
            decimal discount = today.Sum(o => o.Discount);
            int pending = today.Count(o => o.Status == "Pending");

            var t = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, BackColor = Color.Transparent };
            for (int i = 0; i < 4; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            void Card(int col, string caption, string glyph, string value, string note)
            {
                var c = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(col == 0 ? 0 : 8, 0, col == 3 ? 0 : 8, 0) };
                Lbl(caption, 7.5f, Theme.Muted, FontStyle.Bold, 22, 24, c);

                var icon = new CatalogCard { Size = new Size(36, 36), Fill = Theme.IndigoSoft, Stroke = Color.Transparent, Radius = 8 };
                Lbl(glyph, 11, Theme.Indigo, FontStyle.Bold, 9, 7, icon);
                c.Controls.Add(icon);
                c.Resize += (_, _) => icon.Location = new Point(c.Width - icon.Width - 18, 16);

                Lbl(value, 24, Theme.Text, FontStyle.Bold, 20, 52, c);
                Lbl(note, 8.5f, Theme.Muted, FontStyle.Regular, 22, 108, c);
                t.Controls.Add(c, col, 0);
            }

            Card(0, "TODAY'S REVENUE", "₱", "₱" + revenue.ToString("N0"), "across " + count + (count == 1 ? " invoice" : " invoices") + " today");
            Card(1, "TOTAL INVOICES", "▤", count.ToString("N0"), "◷  " + pending + " pending payment");
            Card(2, "AVG. ORDER VALUE", "∿", "₱" + avg.ToString("N2"), "per invoice today");
            Card(3, "MINISTRY DISCOUNT", "♥", "₱" + discount.ToString("N0"), "Pastoral & Church volume grants");
            return Wrap(t, 168);
        }

        // ---------- chart + register station ----------
        Control BuildMiddle()
        {
            var t = new TableLayoutPanel { ColumnCount = 2, BackColor = Color.Transparent };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            t.Controls.Add(BuildPerformance(), 0, 0);
            t.Controls.Add(BuildStation(), 1, 0);
            return Wrap(t, 540);
        }

        Control BuildPerformance()
        {
            var card = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 8, 8) };
            Lbl("Channel Performance & Hourly Volume", 12.5f, Theme.Text, FontStyle.Bold, 24, 22, card);
            Lbl("Breakdown between Physical Counter, Church Bulk Ministry,\nand Online Webstore", 8.5f, Theme.Muted, FontStyle.Regular, 24, 52, card);

            var legend = new Panel { Height = 24, BackColor = Color.Transparent };
            int lx = 0;
            foreach (var (text, color) in new[] { ("Counter POS", SalesChart.CounterColor), ("Church Bulk", SalesChart.BulkColor), ("Webstore", SalesChart.WebColor) })
            {
                Lbl("●", 9, color, FontStyle.Regular, lx, 2, legend);
                var t = Lbl(text, 8.5f, Theme.Text, FontStyle.Regular, lx + 16, 3, legend);
                lx += t.PreferredWidth + 36;
            }
            legend.Width = lx;
            card.Controls.Add(legend);

            var chart = new SalesChart();
            card.Controls.Add(chart);

            // Channel shares computed from today's orders.
            List<Sale> today = TodayOrders().ToList();
            decimal total = today.Sum(o => o.Total);
            var stats = new[]
            {
            ("Counter POS Share", today.Where(o => o.Channel == "Counter").Sum(o => o.Total)),
            ("Bulk / Seminaries", today.Where(o => o.Channel == "Church Bulk").Sum(o => o.Total)),
            ("Direct Webstore", today.Where(o => o.Channel == "Webstore").Sum(o => o.Total)),
        };
            var cap = new Label[3]; var amt = new Label[3]; var pct = new Label[3];
            for (int i = 0; i < 3; i++)
            {
                string p = total == 0 ? "(0%)" : "(" + Math.Round(stats[i].Item2 / total * 100, 0) + "%)";
                cap[i] = Lbl(stats[i].Item1, 8.5f, Theme.Muted, FontStyle.Regular, 0, 0, card);
                amt[i] = Lbl("₱" + stats[i].Item2.ToString("N0"), 13, Theme.Text, FontStyle.Bold, 0, 0, card);
                pct[i] = Lbl(p, 8, Theme.Green, FontStyle.Bold, 0, 0, card);
            }

            card.Resize += (_, _) =>
            {
                legend.Location = new Point(card.Width - legend.Width - 24, 24);
                chart.SetBounds(24, 104, Math.Max(50, card.Width - 48), Math.Max(50, card.Height - 104 - 96));
                int colW = chart.Width / 3;
                for (int i = 0; i < 3; i++)
                {
                    int x = 24 + i * colW;
                    cap[i].Location = new Point(x, card.Height - 76);
                    amt[i].Location = new Point(x, card.Height - 56);
                    pct[i].Location = new Point(x + amt[i].PreferredWidth + 6, card.Height - 50);
                }
            };
            return card;
        }

        Control BuildStation()
        {
            var card = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(8, 8, 0, 8) };
            Lbl("ACTIVE POS\nSTATION", 7.5f, Theme.Muted, FontStyle.Bold, 22, 24, card);
            var reg = new Chip("●  Register #01 Open", Theme.IndigoSoft, Theme.Indigo, 30);
            card.Controls.Add(reg);

            var drawer = new CatalogCard { Radius = 10, Fill = Theme.HeaderBg, Location = new Point(20, 80), Height = 140 };
            Lbl("Drawer Cash Opening Balance", 8.5f, Theme.Muted, FontStyle.Regular, 16, 16, drawer);
            Lbl("₱" + OpeningBalance.ToString("N2"), 20, Theme.Text, FontStyle.Bold, 14, 40, drawer);
            var line = new Panel { Height = 1, BackColor = Theme.Border, Location = new Point(16, 94) };
            drawer.Controls.Add(line);
            Lbl("Cash in Till", 9, Theme.Muted, FontStyle.Regular, 16, 108, drawer);
            var till = Lbl("₱" + CashInTill.ToString("N2"), 9.5f, Theme.Text, FontStyle.Bold, 0, 107, drawer);
            drawer.Resize += (_, _) => { line.Width = Math.Max(10, drawer.Width - 32); till.Left = drawer.Width - till.Width - 16; };
            card.Controls.Add(drawer);

            var goal = new CatalogCard { Radius = 10, Fill = Theme.Navy, Stroke = Color.Transparent, Location = new Point(20, 240), Height = 150 };
            Lbl("MINISTRY OUTREACH GOAL", 7.5f, Color.FromArgb(220, 224, 245), FontStyle.Bold, 18, 18, goal);
            var quote = new Label
            {
                Text = "\"Spread the Word, One Book at a Time.\"",
                UseMnemonic = false,
                AutoSize = false,
                Font = Theme.F(12.5f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Location = new Point(18, 44),
                Height = 64
            };
            goal.Controls.Add(quote);
            Lbl("Philippians 4:13  •  Scripture Supply", 8, Color.FromArgb(190, 196, 225), FontStyle.Regular, 18, 118, goal);
            goal.Resize += (_, _) => quote.Width = Math.Max(50, goal.Width - 36);
            card.Controls.Add(goal);

            var reconcile = Btn("Reconcile & Close Register Session", false, 100, 42);
            reconcile.Click += (_, _) =>
            {
                decimal cash = TodayOrders().Where(o => o.Payment == "Cash").Sum(o => o.Total);
                MessageBox.Show(
                    "Opening balance:   ₱" + OpeningBalance.ToString("N2") +
                    "\nCash sales today:   ₱" + cash.ToString("N2") +
                    "\n\nExpected cash in till:   ₱" + (OpeningBalance + cash).ToString("N2"),
                    "Register #01 - Reconciliation", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            card.Controls.Add(reconcile);

            card.Resize += (_, _) =>
            {
                reg.Location = new Point(card.Width - reg.Width - 22, 22);
                drawer.Width = Math.Max(50, card.Width - 40);
                goal.Width = Math.Max(50, card.Width - 40);
                reconcile.SetBounds(20, card.Height - 62, Math.Max(50, card.Width - 40), 42);
            };
            return card;
        }

        // ---------- recent transactions ----------
        Control BuildTransactions()
        {
            var card = new CatalogCard { Padding = new Padding(1) };

            var head = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Color.Transparent };
            Lbl("Recent Sales Transactions", 12.5f, Theme.Text, FontStyle.Bold, 24, 18, head);
            Lbl("Real-time ledger of store receipts, church ministry invoices, and digital orders", 8.5f, Theme.Muted, FontStyle.Regular, 24, 48, head);

            var combo = Combo(150, "All Channels", "Counter", "Webstore", "Church Bulk");
            combo.SelectedItem = _channel;
            combo.SelectedIndexChanged += (_, _) => { _channel = combo.SelectedItem.ToString(); _page = 1; FillGrid(); };
            var filter = Btn("Filter", false, 90, 32);
            filter.Click += (_, _) => Soon("Advanced filters");
            head.Controls.Add(combo);
            head.Controls.Add(filter);
            head.Resize += (_, _) =>
            {
                filter.Location = new Point(head.Width - filter.Width - 24, 22);
                combo.Location = new Point(filter.Left - combo.Width - 10, 25);
            };

            _grid = new DataGridView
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
                ColumnHeadersHeight = 44,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                Font = Theme.F(9)
            };
            _grid.RowTemplate.Height = 52;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.HeaderBg;
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.HeaderBg;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted;
            _grid.ColumnHeadersDefaultCellStyle.Font = Theme.F(7.5f, FontStyle.Bold);
            _grid.DefaultCellStyle.BackColor = Theme.Card;
            _grid.DefaultCellStyle.ForeColor = Theme.Text;
            _grid.DefaultCellStyle.SelectionBackColor = Theme.IndigoSoft;
            _grid.DefaultCellStyle.SelectionForeColor = Theme.Text;

            foreach (var (h, w) in new[] { ("ORDER ID", 11), ("TIMESTAMP", 15), ("CUSTOMER / PARISH MEMBER", 23), ("CHANNEL", 11), ("ITEMS PURCHASED", 22), ("PAYMENT METHOD", 12), ("TOTAL AMOUNT", 12), ("STATUS", 10) })
                _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, FillWeight = w, SortMode = DataGridViewColumnSortMode.NotSortable });
            _grid.Columns[6].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns[6].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;

            _grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0) return;
                string status = Convert.ToString(_grid.Rows[e.RowIndex].Cells[7].Value);

                if (status == "Pending")   // faint highlight for the whole row
                    e.CellStyle.BackColor = Theme.Dark ? Color.FromArgb(46, 44, 52) : Color.FromArgb(255, 252, 240);

                if (e.ColumnIndex == 0)
                {
                    e.CellStyle.ForeColor = Theme.Indigo;
                    e.CellStyle.Font = _bold;
                }
                else if (e.ColumnIndex == 3)
                {
                    e.CellStyle.ForeColor = Theme.Indigo;
                    e.CellStyle.BackColor = Theme.IndigoSoft;
                    e.CellStyle.SelectionBackColor = Theme.IndigoSoft;
                    e.CellStyle.SelectionForeColor = Theme.Indigo;
                }
                else if (e.ColumnIndex == 6)
                {
                    e.CellStyle.Font = _bold;
                }
                else if (e.ColumnIndex == 7)
                {
                    bool pending = status == "Pending";
                    e.CellStyle.ForeColor = pending ? Theme.Amber : Theme.Green;
                    e.CellStyle.BackColor = pending ? Theme.AmberBg : Theme.GreenBg;
                    e.CellStyle.SelectionBackColor = e.CellStyle.BackColor;
                    e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
                    e.CellStyle.Font = _bold;
                }
            };

            _foot = new Panel { Dock = DockStyle.Bottom, Height = 66, BackColor = Theme.Card };
            _showing = Lbl("", 8.5f, Theme.Muted, FontStyle.Regular, 24, 24, _foot);
            _pager = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
            _foot.Controls.Add(_pager);
            _foot.Resize += (_, _) => _pager.Location = new Point(_foot.Width - _pager.PreferredSize.Width - 24, 16);

            card.Controls.Add(_grid);
            card.Controls.Add(_foot);
            card.Controls.Add(head);
            return Wrap(card, 480);
        }

        void FillGrid()
        {
            if (_grid == null || _showing == null) return;

            var filtered = Sales.Where(o => _channel == "All Channels" || o.Channel == _channel).ToList();
            int pages = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)PageSize));
            _page = Math.Max(1, Math.Min(_page, pages));
            _rows = filtered.Skip((_page - 1) * PageSize).Take(PageSize).ToList();

            _grid.Rows.Clear();
            foreach (Sale s in _rows)
                _grid.Rows.Add(s.Id, s.TimeText, s.Customer, s.Channel, s.ItemsText, s.Payment, "₱" + s.Total.ToString("N2"), s.Status);
            _grid.ClearSelection();

            int first = filtered.Count == 0 ? 0 : (_page - 1) * PageSize + 1;
            int last = (_page - 1) * PageSize + _rows.Count;
            _showing.Text = "Showing " + first + "-" + last + " of " + filtered.Count +
                            (_channel == "All Channels" ? " transactions" : " " + _channel + " transactions");

            RebuildPager(pages);
        }

        void RebuildPager(int pages)
        {
            if (_pager == null) return;
            _pager.SuspendLayout();
            while (_pager.Controls.Count > 0)
            {
                Control old = _pager.Controls[0];
                _pager.Controls.RemoveAt(0);
                old.Dispose();
            }

            void Add(string text, bool active, int w, bool enabled, int target)
            {
                var b = Btn(text, active, w, 32);
                b.Margin = new Padding(0, 0, 6, 0);
                if (!active) b.ForeColor = enabled ? Theme.Text : Theme.Muted;
                b.Enabled = enabled;
                b.Click += (_, _) => BeginInvoke(new Action(() => { _page = target; FillGrid(); }));
                _pager.Controls.Add(b);
            }

            Add("‹ Previous", false, 96, _page > 1, _page - 1);
            var nums = new SortedSet<int>(new[] { 1, _page - 1, _page, _page + 1, pages }.Where(n => n >= 1 && n <= pages));
            int prev = 0;
            foreach (int n in nums)
            {
                if (n - prev > 1)
                    _pager.Controls.Add(new Label { Text = "…", AutoSize = true, ForeColor = Theme.Muted, BackColor = Color.Transparent, Margin = new Padding(4, 8, 10, 0) });
                Add(n.ToString(), n == _page, 34, true, n);
                prev = n;
            }
            Add("Next ›", false, 80, _page < pages, _page + 1);

            _pager.ResumeLayout(true);
            if (_foot != null) _pager.Location = new Point(_foot.Width - _pager.PreferredSize.Width - 24, 16);
        }

        // ---------- New Manual Sale (deducts stock in Inventory) ----------
        void ShowNewSaleDialog()
        {
            List<Book> products = Books.Where(p => p.Stock > 0).ToList();
            if (products.Count == 0)
            {
                MessageBox.Show("No books are currently in stock. Add stock in Inventory first.", "New Manual Sale",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dlg = new Form())
            {
                dlg.Text = "New Manual Sale";
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.Font = Theme.F(9);
                dlg.BackColor = Theme.Card;
                dlg.ForeColor = Theme.Text;
                dlg.Controls.Add(Lbl("Record a Manual Sale", 15, Theme.Text, FontStyle.Bold, 22, 16));

                int y = 62;

                void Caption(string text) { dlg.Controls.Add(Lbl(text, 8, Theme.Muted, FontStyle.Bold, 24, y)); }

                ComboBox AddCombo(string caption, string[] items)
                {
                    Caption(caption);
                    var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(24, y + 20), Size = new Size(392, 27), Font = Theme.F(9), FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Text };
                    c.Items.AddRange(items);
                    c.SelectedIndex = 0;
                    dlg.Controls.Add(c);
                    y += 58;
                    return c;
                }

                Caption("CUSTOMER / PARISH MEMBER");
                var txtCustomer = new TextBox { Location = new Point(24, y + 20), Size = new Size(392, 27), Font = Theme.F(9), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Card, ForeColor = Theme.Text };
                dlg.Controls.Add(txtCustomer);
                y += 58;

                ComboBox cmbChannel = AddCombo("CHANNEL", new[] { "Counter", "Webstore", "Church Bulk" });
                ComboBox cmbProduct = AddCombo("BOOK", products.Select(p => p.Sku + "  —  " + p.Title + "  (" + p.Stock + " available)").ToArray());

                Caption("QUANTITY");
                var numQty = new NumericUpDown { Location = new Point(24, y + 20), Size = new Size(392, 27), Minimum = 1, Maximum = 9999, Value = 1, Font = Theme.F(9), BackColor = Theme.Card, ForeColor = Theme.Text };
                dlg.Controls.Add(numQty);
                y += 58;

                ComboBox cmbPayment = AddCombo("PAYMENT METHOD", new[] { "Cash", "GCash", "Credit Card", "Invoice Net 30" });

                var lblTotal = Lbl("", 11, Theme.Text, FontStyle.Bold, 24, y);
                dlg.Controls.Add(lblTotal);
                y += 40;

                Action update = () =>
                {
                    Book p = products[Math.Max(0, cmbProduct.SelectedIndex)];
                    decimal gross = p.Price * numQty.Value;
                    decimal disc = cmbChannel.Text == "Church Bulk" ? Math.Round(gross * MinistryDiscountRate, 2) : 0m;
                    lblTotal.Text = "Total:  ₱" + (gross - disc).ToString("N2") +
                                    (disc > 0 ? "   (incl. ₱" + disc.ToString("N2") + " ministry discount)" : "");
                };
                cmbProduct.SelectedIndexChanged += (_, _) => update();
                cmbChannel.SelectedIndexChanged += (_, _) => update();
                numQty.ValueChanged += (_, _) => update();
                update();

                var save = Btn("Record Sale", true, 165, 38);
                save.Location = new Point(251, y);
                var cancel = Btn("Cancel", false, 90, 38);
                cancel.Location = new Point(153, y);
                cancel.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(save);
                dlg.Controls.Add(cancel);
                dlg.ClientSize = new Size(440, y + 62);
                dlg.AcceptButton = save;
                dlg.CancelButton = cancel;

                save.Click += (_, _) =>
                {
                    string customer = txtCustomer.Text.Trim();
                    if (customer == "")
                    {
                        MessageBox.Show("Please enter the customer name.", "Missing Information", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        txtCustomer.Focus();
                        return;
                    }

                    Book product = products[cmbProduct.SelectedIndex];
                    string error = RecordSale(customer, cmbChannel.Text, product, (int)numQty.Value, cmbPayment.Text);
                    if (error != null)
                    {
                        MessageBox.Show(error, "Cannot Record Sale", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                };

                dlg.ShowDialog(this);
            }
        }

        // ---------- CSV export (Download Sales Report) ----------
        void ExportCsv()
        {
            using (var dlg = new SaveFileDialog { Filter = "CSV file (*.csv)|*.csv", FileName = "GospelLink_Sales.csv", Title = "Download Sales Report" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (var w = new StreamWriter(dlg.FileName))
                    {
                        w.WriteLine("Order ID,Timestamp,Customer,Channel,Items,Payment,Discount,Total,Status");
                        foreach (Sale s in Sales)
                            w.WriteLine(string.Join(",", Csv(s.Id), Csv(s.TimeText), Csv(s.Customer), Csv(s.Channel), Csv(s.ItemsText), Csv(s.Payment), s.Discount.ToString("0.00"), s.Total.ToString("0.00"), Csv(s.Status)));
                    }
                    MessageBox.Show("Sales report saved.", "GospelLink Sales", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Unable to save the report: " + ex.Message, "GospelLink Sales", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        static string Csv(string v) { return "\"" + (v ?? "").Replace("\"", "\"\"") + "\""; }
    }

    /// <summary>Smooth three-series line chart (Counter / Church Bulk / Webstore) - theme aware.</summary>
    class SalesChart : Control
    {
        public static Color CounterColor { get { return Theme.Indigo; } }
        public static Color BulkColor { get { return Theme.Dark ? Color.FromArgb(45, 170, 200) : Color.FromArgb(14, 116, 144); } }
        public static Color WebColor { get { return Theme.Dark ? Color.FromArgb(140, 140, 220) : Color.FromArgb(165, 165, 230); } }

        static readonly string[] XLabels = { "08:00 AM", "10:00 AM", "12:00 PM", "02:00 PM", "04:00 PM", "06:00 PM (Peak)" };
        static readonly float[] Counter = { 0.28f, 0.38f, 0.55f, 0.68f, 0.80f, 0.97f };
        static readonly float[] Bulk = { 0.20f, 0.30f, 0.55f, 0.60f, 0.22f, 0.66f };
        static readonly float[] Web = { 0.12f, 0.18f, 0.25f, 0.30f, 0.35f, 0.42f };

        public SalesChart()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var plot = new Rectangle(0, 8, Width - 1, Height - 30 - 8);
            if (plot.Width < 20 || plot.Height < 20) return;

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

            PointF[] web = Pts(Web), bulk = Pts(Bulk), counter = Pts(Counter);

            using (var pen = new Pen(WebColor, 2f) { DashStyle = DashStyle.Dot })
                g.DrawCurve(pen, web, 0.4f);

            using (var path = new GraphicsPath())
            {
                path.AddCurve(counter, 0.4f);
                path.AddLine(counter[counter.Length - 1], new PointF(plot.Right, plot.Bottom));
                path.AddLine(new PointF(plot.Right, plot.Bottom), new PointF(plot.Left, plot.Bottom));
                path.CloseFigure();
                using (var br = new LinearGradientBrush(plot, Color.FromArgb(Theme.Dark ? 90 : 70, CounterColor), Color.FromArgb(0, CounterColor), 90f))
                    g.FillPath(br, path);
            }

            using (var pen = new Pen(BulkColor, 2.5f)) g.DrawCurve(pen, bulk, 0.4f);
            using (var pen = new Pen(CounterColor, 2.5f)) g.DrawCurve(pen, counter, 0.4f);

            using (var dot = new SolidBrush(CounterColor))
            using (var ring = new Pen(Theme.Card, 2f))
                foreach (int i in new[] { 2, 4, 5 })
                {
                    g.FillEllipse(dot, counter[i].X - 5, counter[i].Y - 5, 10, 10);
                    g.DrawEllipse(ring, counter[i].X - 5, counter[i].Y - 5, 10, 10);
                }

            using (var f = Theme.F(8))
                for (int i = 0; i < XLabels.Length; i++)
                {
                    Size size = TextRenderer.MeasureText(XLabels[i], f);
                    int cx = plot.Left + plot.Width * i / (XLabels.Length - 1);
                    int x = i == 0 ? plot.Left : i == XLabels.Length - 1 ? plot.Right - size.Width : cx - size.Width / 2;
                    TextRenderer.DrawText(g, XLabels[i], f, new Point(x, plot.Bottom + 10), Theme.Muted, TextFormatFlags.NoPrefix);
                }
        }
    }
}