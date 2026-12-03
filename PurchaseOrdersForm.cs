using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace GospelLink
{
    // UI only for now: sample data lives in this file. Needs Theme, CatalogCard and Chip from your Catalog file.
    public partial class PurchaseOrdersForm : Form
    {
        const string AllSuppliers = "All Suppliers (All Publishers)";
        const int PageSize = 5;

        Panel _content;
        bool _builtDark, _dirty;
        DataGridView _grid;
        Label _filterCount;
        Label _showing;
        FlowLayoutPanel _pager;
        Panel _foot;
        string _supplier = AllSuppliers, _status = "All Statuses", _range = "All time";
        int _page = 1;
        List<Po> _rows = new List<Po>();   // orders shown (same order as grid rows)
        Font _bold;

        // ---------- sample data (UI only for now) ----------
        const decimal ApprovalThreshold = 50000m;   // orders above this amount wait for approval

        class Po
        {
            public string Number = "", Supplier = "", SupplierEmail = "", Sku = "", ProductTitle = "";
            public string Terms = "Net 30", Status = "", Manifest = "", Destination = "Manila Central Hub";
            public int Units;
            public decimal TotalCost;
            public DateTime Created, Expected;
            public DateTime? Received;

            public string ExpectedNote
            {
                get
                {
                    if (Status == "Received") return "Fulfilled";
                    if (Status == "Pending Approval") return "Awaiting approval";
                    int days = (Expected.Date - DateTime.Today).Days;
                    if (days < 0) return "Overdue by " + (-days) + (days == -1 ? " day" : " days");
                    if (days == 0) return "Arriving today";
                    if (days == 1) return "Arriving tomorrow";
                    return "In " + days + " days";
                }
            }

            public bool IsLate
            {
                get
                {
                    if (Status == "Received") return Received.HasValue && Received.Value.Date > Expected.Date;
                    return Status != "Pending Approval" && Expected.Date < DateTime.Today;
                }
            }
        }

        static Po MakePo(int num, string supplier, string email, string title, int units, decimal cost, string terms,
            string status, int createdDaysAgo, int expectedInDays, string manifest, string destination)
        {
            DateTime today = DateTime.Today;
            return new Po
            {
                Number = "PO-" + today.Year + "-" + num.ToString("000"),
                Supplier = supplier,
                SupplierEmail = email,
                ProductTitle = title,
                Units = units,
                TotalCost = cost,
                Terms = terms,
                Status = status,
                Created = today.AddDays(-createdDaysAgo),
                Expected = today.AddDays(expectedInDays),
                Received = status == "Received" ? today.AddDays(expectedInDays) : (DateTime?)null,
                Manifest = manifest,
                Destination = destination
            };
        }

        // newest first
        static readonly List<Po> Pos = new List<Po>
    {
        MakePo(89, "Crossway Books Inc.", "orders@crossway.org", "The Cost of Discipleship", 150, 60000m, "Net 30", "Pending Approval", 1, 14, "#TR-9950", "Manila Central Hub"),
        MakePo(88, "Zondervan / HarperCollins Christian", "supply@harpercollins.com", "Knowing God", 150, 52500m, "Net 30", "Pending Approval", 2, 12, "#TR-9947", "Manila Central Hub"),
        MakePo(87, "Crossway Books Inc.", "orders@crossway.org", "ESV Study Bible & Devotional Bibles", 120, 78000m, "Net 30", "Shipped", 5, 4, "#TR-9941", "Manila Port Customs"),
        MakePo(86, "Zondervan / HarperCollins Christian", "supply@harpercollins.com", "NIV Reference & Journaling Sets", 85, 45500m, "Prepaid", "Shipped", 7, 1, "#TR-9938", "Quezon City Hub"),
        MakePo(85, "Baker Publishing Group", "dist@bakerpublishinggroup.com", "Commentary Series & Academic Texts", 40, 24200m, "Net 60", "Confirmed", 8, 9, "#TR-9920", "Grand Rapids Depot"),
        MakePo(84, "InterVarsity Press", "ivporders@ivpress.com", "Knowing God (50th Anniv.)", 60, 31800m, "Net 30", "Received", 12, -4, "#TR-9905", "Manila Central Hub"),
        MakePo(83, "Christian Art Media", "distribution@christianart.co.za", "Gift Bibles", 200, 112000m, "Net 45", "Received", 15, -9, "#TR-9889", "Manila Central Hub"),
        MakePo(82, "Review & Herald", "orders@reviewandherald.com", "Steps to Christ", 30, 3600m, "Prepaid", "Received", 20, -14, "#TR-9871", "Manila Central Hub"),
    };

        public PurchaseOrdersForm()
        {
            // Embeddable page, same pattern as the other modules.
            Text = "GospelLink - Purchase Orders";
            FormBorderStyle = FormBorderStyle.None;
            TopLevel = false;
            Dock = DockStyle.Fill;
            Font = Theme.F(9);
            Tag = "KeepOriginalTheme";   // DashboardForm skips it; the page themes itself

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
            Control[] sections = { BuildTitleRow(), BuildKpis(), BuildPipeline(), BuildFilters(), BuildTable(), BuildBottom() };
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

        /// <summary>One-line label that ends with "..." instead of overflowing. Set Width from a Resize handler.</summary>
        static Label Ellipsis(string text, float size, Color color, FontStyle style, int x, int y, Control parent)
        {
            var l = new Label { Text = text, UseMnemonic = false, AutoEllipsis = true, AutoSize = false, Font = Theme.F(size, style), ForeColor = color, BackColor = Color.Transparent, Location = new Point(x, y), Size = new Size(100, (int)(size * 2.1f) + 4) };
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

        static ComboBox Combo(int w, params string[] items)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = w, FlatStyle = FlatStyle.Flat, Font = Theme.F(9), BackColor = Theme.Card, ForeColor = Theme.Text };
            c.Items.AddRange(items);
            c.SelectedIndex = 0;
            return c;
        }

        static string Money(decimal v) { return "₱" + v.ToString("N0"); }

        static void Soon(string what)
        {
            MessageBox.Show(what + " will be connected in the next development phase.", "GospelLink Purchase Orders",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>Thin progress bar (track + fill) that follows the parent's width.</summary>
        static void AddBar(Control parent, double ratio, Color color, int y, int margin)
        {
            var track = new Panel { Height = 6, BackColor = Theme.Border, Location = new Point(margin, y) };
            var fill = new Panel { Height = 6, BackColor = color, Dock = DockStyle.Left };
            track.Controls.Add(fill);
            parent.Controls.Add(track);
            parent.Resize += (_, _) =>
            {
                track.Width = Math.Max(20, parent.Width - margin * 2);
                fill.Width = (int)(track.Width * ratio);
            };
        }

        // ---------- title row ----------
        Control BuildTitleRow()
        {
            var row = new Panel { Dock = DockStyle.Top, Height = 150, BackColor = Color.Transparent };
            var crumb = Lbl("PROCUREMENT OPERATIONS", 7.5f, Theme.Indigo, FontStyle.Bold, 0, 6, row);
            Lbl("•  Q4 Fulfillment Manifest", 7.5f, Theme.Muted, FontStyle.Regular, crumb.PreferredWidth + 8, 6, row);
            Lbl("Purchase Orders & Supplier\nProcurement", 20, Theme.Text, FontStyle.Bold, 0, 28, row);
            Lbl("Manage publisher orders, restocking manifests, vendor invoices, and\ninbound shipments.", 9, Theme.Muted, FontStyle.Regular, 0, 104, row);

            var manage = Btn("Manage Suppliers", false, 150, 38);
            var export = Btn("Export Orders", false, 130, 38);
            var create = Btn("+  Create Purchase Order", true, 210, 38);
            manage.Click += (_, _) => Soon("Supplier management");
            export.Click += (_, _) => Soon("Exporting purchase orders");
            create.Click += (_, _) => Soon("Creating purchase orders");

            foreach (var b in new[] { manage, export, create }) { b.Anchor = AnchorStyles.Top | AnchorStyles.Right; row.Controls.Add(b); }
            row.Resize += (_, _) =>
            {
                create.Location = new Point(row.Width - create.Width, 24);
                export.Location = new Point(create.Left - export.Width - 10, 24);
                manage.Location = new Point(export.Left - manage.Width - 10, 24);
            };
            return row;
        }

        // ---------- KPI cards (calculated from the sample list) ----------
        Control BuildKpis()
        {
            List<Po> all = Pos;
            List<Po> active = all.Where(p => p.Status != "Received").ToList();
            int shipped = all.Count(p => p.Status == "Shipped");
            int arriving = all.Count(p => p.Status == "Shipped" && (p.Expected.Date - DateTime.Today).Days <= 7);
            int awaiting = all.Count(p => p.Status == "Pending Approval");
            decimal spend = all.Where(p => (DateTime.Today - p.Created.Date).TotalDays <= 30).Sum(p => p.TotalCost);

            var t = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, BackColor = Color.Transparent };
            for (int i = 0; i < 4; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            void Card(int col, string caption, string glyph, string value, string note)
            {
                var c = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(col == 0 ? 0 : 8, 0, col == 3 ? 0 : 8, 0) };
                Lbl(caption, 8, Theme.Muted, FontStyle.Regular, 22, 24, c);

                var icon = new CatalogCard { Size = new Size(34, 34), Fill = Theme.IndigoSoft, Stroke = Color.Transparent, Radius = 8 };
                Lbl(glyph, 11, Theme.Indigo, FontStyle.Bold, 8, 6, icon);
                c.Controls.Add(icon);
                c.Resize += (_, _) => icon.Location = new Point(c.Width - icon.Width - 18, 16);

                Lbl(value, 22, Theme.Text, FontStyle.Bold, 20, 56, c);
                Lbl(note, 8.5f, Theme.Muted, FontStyle.Regular, 22, 110, c);
                t.Controls.Add(c, col, 0);
            }

            Card(0, "Active Orders", "▤", active.Count + " POs", "↻  in progress  •  across " + active.Select(p => p.Supplier).Distinct().Count() + " publishers");
            Card(1, "Pending Delivery", "⛟", shipped + (shipped == 1 ? " Shipment" : " Shipments"), "◷  " + arriving + " arriving this week");
            Card(2, "Awaiting Approval", "✓", awaiting + (awaiting == 1 ? " Order" : " Orders"), "!  Review  •  over " + Money(ApprovalThreshold) + " threshold");
            Card(3, "Total Monthly Spend", "₱", Money(spend), "last 30 days  •  publisher restock");
            return Wrap(t, 168);
        }

        // ---------- live inbound pipeline ----------
        Control BuildPipeline()
        {
            var card = new CatalogCard();
            Lbl("✈  Live Inbound Restock Pipeline", 12, Theme.Text, FontStyle.Bold, 24, 22, card);
            var sync = Lbl("●  Syncing with freight logistics", 8, Theme.Muted, FontStyle.Regular, 0, 28, card);

            List<Po> inbound = Pos
                .Where(p => p.Status == "Confirmed" || p.Status == "Shipped")
                .OrderBy(p => p.Expected).Take(3).ToList();

            var row = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent, Location = new Point(24, 68), Height = 136 };
            for (int i = 0; i < 3; i++) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            for (int i = 0; i < inbound.Count; i++) row.Controls.Add(PipelineItem(inbound[i], i), i, 0);
            card.Controls.Add(row);

            if (inbound.Count == 0)
                Lbl("No inbound shipments right now. Confirmed and shipped purchase orders appear here.", 9, Theme.Muted, FontStyle.Regular, 24, 90, card);

            card.Resize += (_, _) =>
            {
                sync.Left = card.Width - sync.Width - 24;
                row.Width = Math.Max(100, card.Width - 48);
            };
            return Wrap(card, 232);
        }

        CatalogCard PipelineItem(Po po, int index)
        {
            bool shipped = po.Status == "Shipped";
            var c = new CatalogCard { Dock = DockStyle.Fill, Radius = 10, Fill = Theme.HeaderBg, Margin = new Padding(index == 0 ? 0 : 6, 0, index == 2 ? 0 : 6, 0) };

            var title = Ellipsis(po.Supplier + " (" + po.Number + ")", 8.5f, Theme.Text, FontStyle.Bold, 14, 14, c);
            var chip = new Chip(shipped ? "In Transit" : "Confirmed", shipped ? Theme.IndigoSoft : Theme.Soft, shipped ? Theme.Indigo : Theme.Muted, 22);
            c.Controls.Add(chip);
            var desc = Ellipsis(po.Units + " copies  " + po.ProductTitle, 8.5f, Theme.Muted, FontStyle.Regular, 14, 46, c);
            Lbl(po.Destination, 8, Theme.Muted, FontStyle.Regular, 14, 82, c);
            var eta = Lbl("ETA: " + po.Expected.ToString("MMM dd, yyyy") + (po.Expected.Date == DateTime.Today.AddDays(1) ? " (Tomorrow)" : ""), 8, Theme.Text, FontStyle.Bold, 0, 82, c);

            double ratio;
            if (!shipped) ratio = 0.2;
            else
            {
                double total = Math.Max(1, (po.Expected.Date - po.Created.Date).TotalDays);
                double done = (DateTime.Today - po.Created.Date).TotalDays;
                ratio = Math.Max(0.3, Math.Min(0.95, done / total));
            }
            Color barColor = !shipped ? Theme.Muted : (po.Expected.Date <= DateTime.Today.AddDays(1) ? Theme.Green : Theme.Indigo);
            AddBar(c, ratio, barColor, 108, 14);

            c.Resize += (_, _) =>
            {
                chip.Location = new Point(c.Width - chip.Width - 12, 12);
                title.Width = Math.Max(40, chip.Left - 20);
                desc.Width = Math.Max(40, c.Width - 28);
                eta.Left = c.Width - eta.Width - 14;
            };
            return c;
        }

        // ---------- filter bar ----------
        Control BuildFilters()
        {
            var card = new CatalogCard();

            var suppliers = new List<string> { AllSuppliers };
            suppliers.AddRange(Pos.Select(p => p.Supplier).Distinct().OrderBy(s => s));
            if (!suppliers.Contains(_supplier)) _supplier = AllSuppliers;

            var cmbSupplier = Combo(260, suppliers.ToArray());
            var cmbStatus = Combo(150, "All Statuses", "Pending Approval", "Confirmed", "Shipped", "Received");
            var cmbRange = Combo(150, "All time", "Last 30 days", "Last 90 days");
            cmbSupplier.Location = new Point(16, 21);
            cmbStatus.Location = new Point(cmbSupplier.Right + 12, 21);
            cmbRange.Location = new Point(cmbStatus.Right + 12, 21);

            cmbSupplier.SelectedItem = _supplier;
            cmbStatus.SelectedItem = _status;
            cmbRange.SelectedItem = _range;
            cmbSupplier.SelectedIndexChanged += (_, _) => { _supplier = cmbSupplier.SelectedItem.ToString(); _page = 1; FillGrid(); };
            cmbStatus.SelectedIndexChanged += (_, _) => { _status = cmbStatus.SelectedItem.ToString(); _page = 1; FillGrid(); };
            cmbRange.SelectedIndexChanged += (_, _) => { _range = cmbRange.SelectedItem.ToString(); _page = 1; FillGrid(); };

            var reset = Btn("↻  Reset", false, 90, 32);
            reset.Location = new Point(cmbRange.Right + 12, 18);
            reset.Click += (_, _) => { cmbSupplier.SelectedIndex = 0; cmbStatus.SelectedIndex = 0; cmbRange.SelectedIndex = 0; };

            _filterCount = Lbl("", 8, Theme.Muted, FontStyle.Regular, 0, 27, card);
            card.Controls.AddRange(new Control[] { cmbSupplier, cmbStatus, cmbRange, reset });
            card.Resize += (_, _) => _filterCount.Left = card.Width - _filterCount.Width - 20;
            return Wrap(card, 92);
        }

        IEnumerable<Po> Filtered()
        {
            IEnumerable<Po> q = Pos;
            if (_supplier != AllSuppliers) q = q.Where(p => p.Supplier == _supplier);
            if (_status != "All Statuses") q = q.Where(p => p.Status == _status);
            if (_range == "Last 30 days") q = q.Where(p => (DateTime.Today - p.Created.Date).TotalDays <= 30);
            else if (_range == "Last 90 days") q = q.Where(p => (DateTime.Today - p.Created.Date).TotalDays <= 90);
            return q;
        }

        // ---------- purchase order table ----------
        Control BuildTable()
        {
            var card = new CatalogCard { Padding = new Padding(1) };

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
            _grid.RowTemplate.Height = 56;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.HeaderBg;
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.HeaderBg;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Muted;
            _grid.ColumnHeadersDefaultCellStyle.Font = Theme.F(7.5f, FontStyle.Bold);
            _grid.DefaultCellStyle.BackColor = Theme.Card;
            _grid.DefaultCellStyle.ForeColor = Theme.Text;
            _grid.DefaultCellStyle.SelectionBackColor = Theme.IndigoSoft;
            _grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            _grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;

            foreach (var (h, w) in new[] { ("PO NUMBER", 12), ("SUPPLIER NAME", 22), ("DATE CREATED", 11), ("EXPECTED DELIVERY", 14), ("TOTAL UNITS", 8), ("TOTAL COST", 11), ("TERMS", 8), ("STATUS", 12) })
                _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, FillWeight = w, SortMode = DataGridViewColumnSortMode.NotSortable });
            _grid.Columns.Add(new DataGridViewButtonColumn { HeaderText = "ACTION", FillWeight = 13, FlatStyle = FlatStyle.Flat, SortMode = DataGridViewColumnSortMode.NotSortable });
            _grid.Columns[5].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns[5].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;

            _grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= _rows.Count) return;
                Po po = _rows[e.RowIndex];

                switch (e.ColumnIndex)
                {
                    case 0:
                        e.CellStyle.ForeColor = Theme.Indigo;
                        e.CellStyle.Font = _bold;
                        break;
                    case 3:
                        if (po.IsLate) e.CellStyle.ForeColor = Theme.Amber;
                        break;
                    case 5:
                        e.CellStyle.Font = _bold;
                        break;
                    case 7:
                        {
                            Color fore = Theme.Indigo, back = Theme.IndigoSoft;
                            if (po.Status == "Pending Approval") { fore = Theme.Amber; back = Theme.AmberBg; }
                            else if (po.Status == "Received") { fore = Theme.Green; back = Theme.GreenBg; }
                            e.CellStyle.ForeColor = fore; e.CellStyle.BackColor = back;
                            e.CellStyle.SelectionForeColor = fore; e.CellStyle.SelectionBackColor = back;
                            e.CellStyle.Font = _bold;
                            break;
                        }
                    case 8:
                        {
                            bool done = po.Status == "Received";
                            Color fore = done ? Theme.Muted : Theme.Indigo, back = done ? Theme.HeaderBg : Theme.IndigoSoft;
                            e.CellStyle.ForeColor = fore; e.CellStyle.BackColor = back;
                            e.CellStyle.SelectionForeColor = fore; e.CellStyle.SelectionBackColor = back;
                            break;
                        }
                }
            };

            // Action buttons (approve / ship / receive) are connected later.
            _grid.CellContentClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < _rows.Count && e.ColumnIndex == 8 && _rows[e.RowIndex].Status != "Received")
                    Soon("This action");
            };

            _foot = new Panel { Dock = DockStyle.Bottom, Height = 66, BackColor = Theme.Card };
            _showing = Lbl("", 8.5f, Theme.Muted, FontStyle.Regular, 24, 24, _foot);
            _pager = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
            _foot.Controls.Add(_pager);
            _foot.Resize += (_, _) => _pager.Location = new Point(_foot.Width - _pager.PreferredSize.Width - 24, 16);

            card.Controls.Add(_grid);
            card.Controls.Add(_foot);
            return Wrap(card, 420);
        }

        static string ActionText(Po po)
        {
            switch (po.Status)
            {
                case "Pending Approval": return "Approve";
                case "Confirmed": return "Mark Shipped";
                case "Shipped": return "Receive Stock";
                default: return "✓  Done";
            }
        }

        void FillGrid()
        {
            if (_grid == null || _showing == null) return;

            List<Po> filtered = Filtered().ToList();
            int pages = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)PageSize));
            _page = Math.Max(1, Math.Min(_page, pages));
            _rows = filtered.Skip((_page - 1) * PageSize).Take(PageSize).ToList();

            _grid.Rows.Clear();
            foreach (Po po in _rows)
                _grid.Rows.Add(po.Number + "\nManifest " + po.Manifest,
                               po.Supplier + "\n" + po.SupplierEmail,
                               po.Created.ToString("MMM dd, yyyy"),
                               po.Expected.ToString("MMM dd, yyyy") + "\n" + po.ExpectedNote,
                               po.Units + " units",
                               Money(po.TotalCost),
                               po.Terms,
                               po.Status,
                               ActionText(po));
            _grid.ClearSelection();

            int first = filtered.Count == 0 ? 0 : (_page - 1) * PageSize + 1;
            int last = (_page - 1) * PageSize + _rows.Count;
            _showing.Text = "Showing " + first + " to " + last + " of " + filtered.Count + " purchase orders";
            if (_filterCount != null)
            {
                _filterCount.Text = "Showing " + filtered.Count + " of " + Pos.Count + " purchase orders";
                if (_filterCount.Parent != null) _filterCount.Left = _filterCount.Parent.Width - _filterCount.Width - 20;
            }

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

        // ---------- dock log + vendor health ----------
        Control BuildBottom()
        {
            var t = new TableLayoutPanel { ColumnCount = 2, BackColor = Color.Transparent };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            t.Controls.Add(BuildDockLog(), 0, 0);
            t.Controls.Add(BuildVendorHealth(), 1, 0);
            return Wrap(t, 290);
        }

        Control BuildDockLog()
        {
            var card = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(0, 8, 8, 8) };
            Lbl("Warehouse Inbound Dock Log", 12, Theme.Text, FontStyle.Bold, 24, 22, card);
            Lbl("Direct barcode scanning & carton reconciliation", 8.5f, Theme.Muted, FontStyle.Regular, 24, 48, card);

            var scan = Btn("⌗  Scan Cartons", false, 140, 34);
            scan.BackColor = Theme.IndigoSoft; scan.ForeColor = Theme.Indigo;
            scan.FlatAppearance.BorderColor = Theme.IndigoSoft;
            scan.Click += (_, _) => Soon("Barcode carton scanning");
            card.Controls.Add(scan);

            // Next shipment to arrive, or the latest delivery if nothing is in transit.
            Po entry = Pos.Where(p => p.Status == "Shipped").OrderBy(p => p.Expected).FirstOrDefault()
                                  ?? Pos.Where(p => p.Status == "Received").OrderByDescending(p => p.Received).FirstOrDefault();

            if (entry == null)
            {
                Lbl("No shipments logged yet.", 9, Theme.Muted, FontStyle.Regular, 24, 100, card);
            }
            else
            {
                bool inbound = entry.Status == "Shipped";
                var item = new CatalogCard { Radius = 10, Fill = Theme.HeaderBg, Location = new Point(20, 90), Height = 78 };
                var icon = new CatalogCard { Size = new Size(40, 40), Location = new Point(14, 19), Fill = Theme.IndigoSoft, Stroke = Color.Transparent, Radius = 8 };
                Lbl("▣", 12, Theme.Indigo, FontStyle.Bold, 11, 9, icon);
                item.Controls.Add(icon);

                var title = Ellipsis(entry.Supplier + " (" + entry.ProductTitle + ")", 9, Theme.Text, FontStyle.Bold, 68, 16, item);
                var sub = Ellipsis("Manifest " + entry.Manifest + " " + (inbound ? "expected at " : "received at ") + entry.Destination, 8, Theme.Muted, FontStyle.Regular, 68, 42, item);
                var chip = new Chip(inbound ? "Pre-inspected" : "Received", Theme.GreenBg, Theme.Green, 22);
                var weight = Lbl("Weight: " + (entry.Units * 0.5m).ToString("N1") + " kg", 8, Theme.Muted, FontStyle.Regular, 0, 46, item);
                item.Controls.Add(chip);

                item.Resize += (_, _) =>
                {
                    chip.Location = new Point(item.Width - chip.Width - 14, 14);
                    weight.Left = item.Width - weight.Width - 14;
                    title.Width = Math.Max(40, chip.Left - 78);
                    sub.Width = Math.Max(40, weight.Left - 78);
                };
                card.Controls.Add(item);
                card.Resize += (_, _) => item.Width = Math.Max(100, card.Width - 40);
            }

            card.Resize += (_, _) => scan.Location = new Point(card.Width - scan.Width - 24, 20);
            return card;
        }

        Control BuildVendorHealth()
        {
            var card = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(8, 8, 0, 8) };
            Lbl("Vendor Procurement Health", 12, Theme.Text, FontStyle.Bold, 24, 22, card);
            var shield = Lbl("✔", 12, Theme.Green, FontStyle.Bold, 0, 22, card);

            List<Po> all = Pos;
            int Compliance(IEnumerable<Po> list)
            {
                List<Po> l = list.ToList();
                return l.Count == 0 ? 100 : (int)Math.Round(100.0 * l.Count(p => !p.IsLate) / l.Count);
            }

            Lbl(Compliance(all) + "% on-time delivery compliance across\nall Christian publishers.", 8.5f, Theme.Muted, FontStyle.Regular, 24, 54, card);

            int y = 108;
            foreach (var grp in all.GroupBy(p => p.Supplier).OrderByDescending(g => g.Count()).Take(2))
            {
                int pct = Compliance(grp);
                Lbl(grp.Key, 8.5f, Theme.Text, FontStyle.Regular, 24, y, card);
                var pctLbl = Lbl(pct + "% compliant", 8.5f, pct >= 95 ? Theme.Indigo : Theme.Amber, FontStyle.Bold, 0, y, card);
                AddBar(card, pct / 100.0, pct >= 95 ? Theme.Indigo : Theme.Amber, y + 22, 24);
                card.Resize += (_, _) => pctLbl.Left = card.Width - pctLbl.Width - 24;
                y += 50;
            }

            double lead = all.Count == 0 ? 0 : all.Average(p => (p.Expected.Date - p.Created.Date).TotalDays);
            var foot = Lbl("Average replenishment lead:  " + lead.ToString("N1") + " days", 8.5f, Theme.Muted, FontStyle.Regular, 24, 0, card);
            card.Resize += (_, _) =>
            {
                shield.Left = card.Width - shield.Width - 24;
                foot.Top = card.Height - 40;
            };
            return card;
        }
    }
}