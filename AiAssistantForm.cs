#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Data.SqlClient;

namespace GospelLink
{
    // Theological AI Assistant & Catalog Intelligence.
    // Ported from the uploaded GospelLinkERP project (Form1.cs): same Groq model, same SQL Server queries,
    // same prompts, chat cards, sermon match, demand forecast and low-stock advisor.
    //
    // Needs:  Theme, CatalogCard and Chip from your Catalog file, and the NuGet package Microsoft.Data.SqlClient.
    // API key: set the GROQ_API_KEY environment variable (or use the "API Key" button on the page).
    //          Never hard-code the key in source code.
    public partial class AiAssistantForm : Form
    {
        // ===================== configuration =====================
        // Same connection string as the GospelLinkERP project. Swap in your DatabaseHelper's one if it differs.
        const string DbConnectionString = "Server=.\\SQLEXPRESS;Database=GospelLinkDB;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5;";
        const string Model = "openai/gpt-oss-120b";

        static readonly HttpClient Http = new HttpClient { BaseAddress = new Uri("https://api.groq.com/openai/"), Timeout = TimeSpan.FromSeconds(90) };
        static readonly Random Rng = new Random();
        static readonly JsonSerializerOptions CaseInsensitive = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        static string _sessionKey = "";
        static string ApiKey
        {
            get { return !string.IsNullOrWhiteSpace(_sessionKey) ? _sessionKey : (Environment.GetEnvironmentVariable("GROQ_API_KEY") ?? ""); }
        }

        const string CatalogSql = @"
        SELECT
            COALESCE(p.isbn, p.sku) AS Isbn,
            p.title AS Title,
            ISNULL(pub.publisher_name, 'Unknown Publisher') AS AuthorOrPublisher,
            ISNULL(c.name, '230 - General Theology') AS CategoryOrDewey,
            ISNULL(SUM(bi.quantity_on_hand), 0) AS TotalStock,
            ISNULL(STRING_AGG(CONCAT(b.branch_name, ' (', bi.quantity_on_hand, ')'), ', '), 'Out of Stock') AS BranchLocations,
            p.unit_price AS Price
        FROM products p
        LEFT JOIN categories c ON p.category_id = c.category_id
        LEFT JOIN publishers pub ON p.publisher_id = pub.publisher_id
        LEFT JOIN branch_inventory bi ON p.product_id = bi.product_id
        LEFT JOIN branches b ON bi.branch_id = b.branch_id
        GROUP BY p.isbn, p.sku, p.title, pub.publisher_name, c.name, p.unit_price;";

        const string ForecastSql = @"
        SELECT TOP 3
            p.title AS Title,
            df.predicted_demand AS PredictedUnits,
            ISNULL((SELECT SUM(bi.quantity_on_hand) FROM branch_inventory bi WHERE bi.product_id = p.product_id), 0) AS OnHand,
            ISNULL(df.confidence_score, 92.0) AS Confidence
        FROM demand_forecasts df
        INNER JOIN products p ON df.product_id = p.product_id
        ORDER BY df.predicted_demand DESC;";

        // ===================== models =====================
        public record CatalogBook(string Isbn, string Title, string Author, string Dewey, int Stock, string Location, decimal Price);

        public class AiProfile
        {
            public string Title { get; set; } = "Theological Intelligence & Merchandising Brief";
            public string Reference { get; set; } = "";
            public string ConfidenceScore { get; set; } = "97.5% Confidence Match";
            public List<string> Tags { get; set; } = new List<string>();
            public string DeweyDecimal { get; set; } = "Dewey: 230";
            public string Summary { get; set; } = "";
            public string PhysicalStock { get; set; } = "";
        }

        public class DemandForecastItem
        {
            public string Title { get; set; } = "";
            public int Predicted7DayUnits { get; set; }
            public int OnHandStock { get; set; }
            public int DaysOfCover { get; set; }
            public string SurgeBadge { get; set; } = "";
            public bool IsAtRisk { get; set; }
        }

        public class AiDemandForecastResponse { public List<AiForecastEntry> Forecasts { get; set; } = new List<AiForecastEntry>(); }
        public class AiForecastEntry
        {
            public string Title { get; set; } = "";
            public int Predicted7DayUnits { get; set; }
            public int SurgePct { get; set; }
        }

        public class OpenAiChatResponse
        {
            [JsonPropertyName("choices")] public List<OpenAiChoice> Choices { get; set; }
            [JsonPropertyName("usage")] public OpenAiUsage Usage { get; set; }
        }
        public class OpenAiChoice { [JsonPropertyName("message")] public OpenAiMessage Message { get; set; } }
        public class OpenAiMessage { [JsonPropertyName("content")] public string Content { get; set; } }
        public class OpenAiUsage { [JsonPropertyName("total_tokens")] public int TotalTokens { get; set; } }

        class ChatItem
        {
            public bool IsUser;
            public string Text = "";
            public int Seq;
            public AiProfile Profile;
        }

        // ===================== session state (static: survives page rebuilds / reopening) =====================
        static readonly List<CatalogBook> Catalog = SampleBooks();
        static bool _liveSql, _loadedOnce, _busy;
        static string _sqlNote = "";
        static DateTime _lastLoad = DateTime.MinValue;
        static List<DemandForecastItem> _forecasts = new List<DemandForecastItem>();
        static readonly Dictionary<string, AiProfile> ForecastCache = new Dictionary<string, AiProfile>(StringComparer.OrdinalIgnoreCase);
        static readonly List<ChatItem> Chat = new List<ChatItem>();
        static int _querySeq = 4090, _queries, _tokens;
        static double _lastLatency;

        static string _sermonSeries = "PULPIT SERIES: UNSHAKABLE HOPE";
        static string _sermonTitle = "\"The Steadfast Love of God\"";
        static string _sermonPassage = "Romans 8:28–39";
        static string _sermonPreacher = "Rev. Marcus Thorne";

        static readonly List<(string Series, string Title, string Passage, string Preacher)> SermonBank = new List<(string Series, string Title, string Passage, string Preacher)>
    {
        ("PULPIT SERIES: UNSHAKABLE HOPE", "\"The Steadfast Love of God\"", "Romans 8:28–39", "Rev. Marcus Thorne"),
        ("PULPIT SERIES: FOUNDATIONS OF GRACE", "\"Saved by Grace Through Faith\"", "Ephesians 2:1–10", "Pastor Daniel Reyes"),
        ("PULPIT SERIES: WALKING WITH CHRIST", "\"The Cost of True Discipleship\"", "Luke 9:23–27", "Rev. Samuel Cruz"),
        ("PULPIT SERIES: PSALMS OF COMFORT", "\"The Lord Is My Shepherd\"", "Psalm 23:1–6", "Pastor Caleb Mendoza"),
        ("PULPIT SERIES: COVENANT FAMILY", "\"Love That Builds the Home\"", "1 Corinthians 13:1–13", "Rev. Jonathan Lim"),
        ("PULPIT SERIES: LIGHT TO THE NATIONS", "\"Ambassadors of Reconciliation\"", "2 Corinthians 5:16–21", "Pastor Nathan Villanueva"),
    };

        // Used when SQL Server is not reachable, so the page still has something to show.
        static List<CatalogBook> SampleBooks()
        {
            return new List<CatalogBook>
        {
            new CatalogBook("9780664220297", "Institutes of the Christian Religion (2-Vol Battles Ed.)", "John Calvin", "230.42", 14, "Main Bookstore & Annex", 3850m),
            new CatalogBook("9781433552854", "ESV Study Bible (Classic Hardcover)", "Crossway", "220.52", 18, "Aisle 1A • Foyer Display", 2450m),
            new CatalogBook("9780310337508", "The Purpose Driven Life", "Zondervan", "248.4", 300, "Aisle 2A", 650m),
            new CatalogBook("9780830848614", "Knowing God (50th Anniv.)", "IVP Academic", "231.4", 4, "Aisle 3A", 820m),
            new CatalogBook("9780060652920", "Mere Christianity", "HarperOne", "239", 12, "Aisle 3C", 395m),
            new CatalogBook("9780684815008", "The Cost of Discipleship", "Touchstone", "241", 0, "Special order", 580m),
            new CatalogBook("9780828003667", "Steps to Christ", "Pacific Press", "248.4", 150, "Aisle 1D", 180m),
            new CatalogBook("9780310230137", "Historical Theology", "Zondervan Academic", "230.09", 3, "Aisle 4A", 1980m),
        };
        }

        // ===================== UI references =====================
        Panel _content;
        bool _builtDark;
        FlowLayoutPanel _feed;
        TextBox _prompt;
        Button _btnAnalyze;
        Label _ctxLabel, _sermonStatus, _sermonSeriesL, _sermonTitleL, _sermonMetaL, _lowBadge;
        readonly Label[] _kpiV = new Label[4];
        readonly Label[] _kpiS = new Label[4];
        Panel _forecastHost, _lowHost;
        System.Windows.Forms.Timer _resizeTimer;
        int _lastFeedW;

        // ===================== palette (on top of your Theme) =====================
        static Color Rose { get { return Theme.Dark ? Color.FromArgb(252, 129, 129) : Color.FromArgb(225, 29, 72); } }
        static Color RoseBg { get { return Theme.Dark ? Color.FromArgb(85, 45, 50) : Color.FromArgb(255, 228, 230); } }
        static Color Violet { get { return Theme.Dark ? Color.FromArgb(167, 139, 250) : Color.FromArgb(124, 58, 237); } }
        static Color DarkBubble { get { return Theme.Dark ? Color.FromArgb(37, 47, 79) : Color.FromArgb(20, 27, 45); } }
        static Color Edge { get { return Theme.Dark ? Color.FromArgb(99, 102, 241) : Color.FromArgb(165, 180, 252); } }

        public AiAssistantForm()
        {
            // Embeddable page, same pattern as the other modules.
            Text = "GospelLink - AI Assistant";
            FormBorderStyle = FormBorderStyle.None;
            TopLevel = false;
            Dock = DockStyle.Fill;
            Font = Theme.F(9);
            Tag = "KeepOriginalTheme";   // DashboardForm skips it; the page themes itself

            Build();

            _resizeTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _resizeTimer.Tick += (_, _) => { _resizeTimer.Stop(); RenderChat(); };
            Disposed += (_, _) => { if (_resizeTimer != null) _resizeTimer.Dispose(); };

            Load += async (_, _) => await InitialLoadAsync();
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

            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(24, 12, 24, 20) };

            var footer = new Label
            {
                Text = "© 2026 GospelLink ERP • Dedicated to Kingdom Stewardship and Evangelical Publishing Excellence",
                UseMnemonic = false,
                ForeColor = Theme.Muted,
                Font = Theme.F(8),
                Dock = DockStyle.Top,
                Height = 36,
                TextAlign = ContentAlignment.BottomLeft,
                BackColor = Color.Transparent
            };

            Control[] sections = { BuildTitleRow(), BuildKpis(), BuildMain(), footer };
            for (int i = sections.Length - 1; i >= 0; i--) _content.Controls.Add(sections[i]);
            Controls.Add(_content);

            RefreshKpi();
            RenderForecast();
            RenderLowStock();
            RenderChat();
            UpdateBusyUi();
            ResumeLayout(true);
        }

        // ===================== helpers =====================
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

        static int TextHeight(string text, Font font, int width)
        {
            return TextRenderer.MeasureText(text ?? "", font, new Size(Math.Max(20, width), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
        }

        /// <summary>Word-wrapped label with its height measured up front (so cards can be sized exactly).</summary>
        static Label Wrapped(string text, float size, Color color, FontStyle style, int x, int y, int width, Control parent)
        {
            Font f = Theme.F(size, style);
            var l = new Label
            {
                Text = text ?? "",
                UseMnemonic = false,
                AutoSize = false,
                Font = f,
                ForeColor = color,
                BackColor = Color.Transparent,
                Location = new Point(x, y),
                Size = new Size(width, TextHeight(text, f, width))
            };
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

        static void ClearChildren(Control parent)
        {
            while (parent.Controls.Count > 0)
            {
                Control old = parent.Controls[0];
                parent.Controls.RemoveAt(0);
                old.Dispose();
            }
        }

        static string Peso(decimal v) { return "₱" + v.ToString("N2"); }

        bool Alive(Control c) { return c != null && !c.IsDisposed && !IsDisposed; }

        // ===================== title row =====================
        Control BuildTitleRow()
        {
            var row = new Panel { Dock = DockStyle.Top, Height = 100, BackColor = Color.Transparent };
            var title = Lbl("Theological AI Assistant &\nCatalog Intelligence", 15.5f, Theme.Text, FontStyle.Bold, 0, 0, row);
            row.Controls.Add(new Chip("v2.4 Fine-Tuned", Theme.IndigoSoft, Theme.Indigo, 24) { Location = new Point(title.PreferredWidth + 14, 6) });
            Lbl("Semantic scripture search, ministry bundle generation, dead-stock clearance, and 7-day demand forecasting", 8.8f, Theme.Muted, FontStyle.Regular, 2, 66, row);

            var newSession = Btn("+  New AI Analysis Session", true, 210, 36);
            var status = Btn("⚡  AI Engine Status", false, 170, 36);
            var key = Btn("🔑  API Key", false, 110, 36);

            newSession.Click += (_, _) => { Chat.Clear(); RenderChat(); };
            status.Click += (_, _) => ShowStatus();
            key.Click += (_, _) => ShowKeyDialog();

            foreach (var b in new[] { newSession, status, key }) { b.Anchor = AnchorStyles.Top | AnchorStyles.Right; row.Controls.Add(b); }
            row.Resize += (_, _) =>
            {
                newSession.Location = new Point(row.Width - newSession.Width, 4);
                status.Location = new Point(newSession.Left - status.Width - 10, 4);
                key.Location = new Point(status.Left - key.Width - 10, 4);
            };
            return row;
        }

        // ===================== KPI row =====================
        Control BuildKpis()
        {
            var t = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, BackColor = Color.Transparent };
            for (int i = 0; i < 4; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            void Card(int col, string caption, string value, string sub, Color subColor, string glyph, Color iconBg, Color accent)
            {
                var c = new CatalogCard { Dock = DockStyle.Fill, Margin = new Padding(col == 0 ? 0 : 6, 0, col == 3 ? 0 : 6, 0) };
                var strip = new Panel { Height = 3, BackColor = accent, Location = new Point(14, 0) };
                c.Controls.Add(strip);

                Lbl(caption, 7.3f, Theme.Muted, FontStyle.Bold, 16, 16, c);

                var icon = new CatalogCard { Size = new Size(30, 30), Fill = iconBg, Stroke = Color.Transparent, Radius = 8 };
                Lbl(glyph, 9.5f, accent, FontStyle.Bold, 6, 4, icon);
                c.Controls.Add(icon);

                _kpiV[col] = Lbl(value, 17.5f, Theme.Text, FontStyle.Bold, 14, 36, c);
                _kpiS[col] = Lbl(sub, 7.8f, subColor, FontStyle.Bold, 16, 80, c);

                c.Resize += (_, _) =>
                {
                    strip.Width = Math.Max(20, c.Width - 28);
                    icon.Location = new Point(c.Width - icon.Width - 14, 14);
                };
                t.Controls.Add(c, col, 0);
            }

            Card(0, "AI ENGINE LATENCY", "Ready", "⚡ " + Model + " standby", Theme.Green, "⚡", Theme.GreenBg, Theme.Indigo);
            Card(1, "SESSION QUERIES RUN", "0", "Live analyses this session", Theme.Indigo, "💬", Theme.IndigoSoft, Theme.Green);
            Card(2, "TOKENS CONSUMED", "0", "~$0.0000 est. session API cost", Theme.Amber, "◈", Theme.AmberBg, Theme.Amber);
            Card(3, "SERMON CATALOG COVERAGE", "100%", "SQL titles indexed with Dewey", Theme.Muted, "📚", Theme.IndigoSoft, Violet);
            return Wrap(t, 132);
        }

        void RefreshKpi()
        {
            if (_kpiV[0] == null || _kpiV[0].IsDisposed) return;

            _kpiV[0].Text = _lastLatency > 0 ? _lastLatency.ToString("0.00") + "s" : "Ready";
            _kpiS[0].Text = _lastLatency > 0 ? "⚡ Groq LPU instant inference" : "⚡ " + Model + " standby";

            _kpiV[1].Text = _queries.ToString("N0");
            _kpiS[1].Text = _queries == 1 ? "1 theological match executed" : _queries + " live analyses this session";

            _kpiV[2].Text = _tokens.ToString("N0");
            _kpiS[2].Text = "~$" + ((_tokens / 1000000m) * 0.40m).ToString("0.0000") + " est. session API cost";

            int total = Catalog.Count;
            int indexed = Catalog.Count(b => !string.IsNullOrWhiteSpace(b.Dewey));
            int pct = total > 0 ? (int)Math.Round(indexed * 100.0 / total) : 100;
            _kpiV[3].Text = pct + "%";
            _kpiS[3].Text = indexed + " / " + total + (_liveSql ? " SQL titles indexed" : " sample titles indexed");

            if (_ctxLabel != null && !_ctxLabel.IsDisposed)
                _ctxLabel.Text = _liveSql
                    ? "Active Context: Live GospelLinkDB Catalog (" + Catalog.Count + " Titles) • Sunday Sermon Synced"
                    : "Active Context: Sample catalog (" + Catalog.Count + " Titles) — SQL Server not reachable • Sunday Sermon Synced";
        }

        // ===================== main area =====================
        Control BuildMain()
        {
            var t = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 67));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var left = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 8, 8, 8) };
            left.Controls.Add(BuildWorkbench());

            var right = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(8, 8, 0, 8) };
            // Dock=Top stacks in reverse add order: sermon on top, forecast in the middle, low stock last.
            right.Controls.Add(BuildLowStockCard());
            right.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Color.Transparent });
            right.Controls.Add(BuildForecastCard());
            right.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12, BackColor = Color.Transparent });
            right.Controls.Add(BuildSermonCard());

            t.Controls.Add(left, 0, 0);
            t.Controls.Add(right, 1, 0);
            return Wrap(t, 900);
        }

        // ---------- workbench (chat) ----------
        Control BuildWorkbench()
        {
            var card = new CatalogCard { Dock = DockStyle.Fill };

            Lbl("✨ Theological Query & Literature Intelligence Workbench", 10.5f, Theme.Text, FontStyle.Bold, 22, 18, card);
            _ctxLabel = Lbl("", 8, Theme.Muted, FontStyle.Regular, 24, 42, card);

            var tasks = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Color.Transparent };
            tasks.Controls.Add(new Label { Text = "⚡ Quick Tasks:", UseMnemonic = false, Font = Theme.F(8, FontStyle.Bold), ForeColor = Theme.Muted, BackColor = Color.Transparent, AutoSize = true, Margin = new Padding(0, 8, 6, 0) });

            var chips = new[]
            {
            ("📋 Audit Full SQL Inventory", "What books do we currently have in inventory? List all titles with their publisher, price, and exact branch stock."),
            ("🎁 Small-Group & Ministry Bundles", "Using only books in our live SQL inventory, build 3 recommended book bundles (New Believers, Youth Ministry, and Marriage/Family) with exact branch stock and bundle pricing."),
            ("💰 Dead-Stock & Clearance Advisor", "Identify slow-moving or overstocked titles in our live SQL inventory and recommend bundle discounts, foyer displays, or inter-branch transfers to clear shelf space."),
            ("📊 7-Day Restock & Surge Forecast", "Analyze our live SQL Server inventory, flag low-stock and out-of-stock titles, and forecast 7-day restock quantities across branches."),
        };
            foreach (var (label, prompt) in chips)
            {
                var chip = new Button
                {
                    Text = label,
                    UseMnemonic = false,
                    AutoSize = true,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Theme.IndigoSoft,
                    ForeColor = Theme.Indigo,
                    Font = Theme.F(7.8f, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(0, 3, 6, 4)
                };
                chip.FlatAppearance.BorderColor = Edge;
                string p = prompt;
                chip.Click += async (_, _) => await SendQueryAsync(p);
                tasks.Controls.Add(chip);
            }
            card.Controls.Add(tasks);

            // recessed chat well
            var well = new CatalogCard { Radius = 10, Fill = Theme.HeaderBg };
            _feed = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.HeaderBg,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(6, 8, 6, 8)
            };
            well.Padding = new Padding(8);
            well.Controls.Add(_feed);
            card.Controls.Add(well);
            _lastFeedW = 0;
            _feed.SizeChanged += (_, _) =>
            {
                int w = _feed.ClientSize.Width;
                if (Math.Abs(w - _lastFeedW) > 12 && _resizeTimer != null) { _resizeTimer.Stop(); _resizeTimer.Start(); }
            };

            // prompt bar
            var bar = new CatalogCard { Radius = 10, Stroke = Theme.Indigo };
            _prompt = new TextBox
            {
                PlaceholderText = "Ask TheologyLLM to audit stock, build ministry bundles, or forecast demand...",
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.F(10),
                Location = new Point(14, 14)
            };
            _prompt.KeyDown += async (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    await SubmitPromptAsync();
                }
            };
            _btnAnalyze = Btn("Analyze ➤", true, 118, 36);
            _btnAnalyze.Click += async (_, _) => await SubmitPromptAsync();
            bar.Controls.Add(_prompt);
            bar.Controls.Add(_btnAnalyze);
            card.Controls.Add(bar);

            card.Resize += (_, _) =>
            {
                int w = Math.Max(200, card.Width - 44);
                int th = tasks.GetPreferredSize(new Size(w, 0)).Height;
                tasks.SetBounds(22, 68, w, th);
                int wellTop = 68 + th + 6;
                well.SetBounds(22, wellTop, w, Math.Max(100, card.Height - wellTop - 82));
                bar.SetBounds(22, card.Height - 70, w, 52);
                _prompt.Width = Math.Max(100, bar.Width - 14 - 118 - 20);
                _prompt.Top = (bar.Height - _prompt.Height) / 2;
                _btnAnalyze.Location = new Point(bar.Width - _btnAnalyze.Width - 8, 8);
            };
            return card;
        }

        async Task SubmitPromptAsync()
        {
            if (_prompt == null) return;
            string q = _prompt.Text.Trim();
            if (q.Length == 0) return;
            _prompt.Clear();
            await SendQueryAsync(q);
        }

        void UpdateBusyUi()
        {
            if (!Alive(_btnAnalyze)) return;
            _btnAnalyze.Enabled = !_busy;
            _btnAnalyze.Text = _busy ? "Analyzing..." : "Analyze ➤";
        }

        // ---------- chat rendering ----------
        int FeedRowWidth()
        {
            return Math.Max(360, _feed.ClientSize.Width - _feed.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 4);
        }

        void RenderChat()
        {
            if (!Alive(_feed)) return;
            _lastFeedW = _feed.ClientSize.Width;

            _feed.SuspendLayout();
            ClearChildren(_feed);
            int w = FeedRowWidth();

            if (Chat.Count == 0)
                _feed.Controls.Add(MakeAiRow(WelcomeProfile(), w));

            foreach (ChatItem it in Chat)
                _feed.Controls.Add(it.IsUser ? MakeUserRow(it, w) : MakeAiRow(it.Profile, w));

            _feed.ResumeLayout(true);
            ScrollFeedToEnd();
        }

        void ScrollFeedToEnd()
        {
            if (Alive(_feed) && _feed.Controls.Count > 0)
                _feed.ScrollControlIntoView(_feed.Controls[_feed.Controls.Count - 1]);
        }

        void AddUserBubble(string text)
        {
            _querySeq++;
            var it = new ChatItem { IsUser = true, Text = text, Seq = _querySeq };
            Chat.Add(it);
            if (!Alive(_feed)) return;
            if (Chat.Count == 1) { RenderChat(); return; }   // replaces the welcome card
            _feed.Controls.Add(MakeUserRow(it, FeedRowWidth()));
            ScrollFeedToEnd();
        }

        void AddProfile(AiProfile p)
        {
            var it = new ChatItem { IsUser = false, Profile = p };
            Chat.Add(it);
            if (!Alive(_feed)) return;
            if (Chat.Count == 1) { RenderChat(); return; }
            _feed.Controls.Add(MakeAiRow(p, FeedRowWidth()));
            ScrollFeedToEnd();
        }

        Control MakeUserRow(ChatItem it, int rowWidth)
        {
            int avatar = 30, gap = 10;
            int bubbleW = rowWidth - avatar - gap - 16;
            var row = new Panel { Width = rowWidth, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 10) };

            var bubble = new CatalogCard { Width = bubbleW, Location = new Point(16, 0), Fill = DarkBubble, Stroke = Color.Transparent, Radius = 12 };
            Lbl("Administrator Session • Query #AI-" + it.Seq + "   •   Just now", 7.3f, Color.FromArgb(148, 163, 184), FontStyle.Regular, 14, 10, bubble);
            Label q = Wrapped(it.Text, 9f, Color.White, FontStyle.Bold, 14, 28, bubbleW - 28, bubble);
            bubble.Height = q.Bottom + 14;

            var badge = new CatalogCard { Size = new Size(avatar, avatar), Location = new Point(16 + bubbleW + gap, 4), Fill = Theme.IndigoSoft, Stroke = Theme.Indigo, Radius = 15 };
            var je = Lbl("JE", 8, Theme.Indigo, FontStyle.Bold, 0, 0, badge);
            je.Location = new Point((avatar - je.PreferredWidth) / 2, (avatar - je.PreferredHeight) / 2);

            row.Controls.Add(bubble);
            row.Controls.Add(badge);
            row.Height = Math.Max(bubble.Height, avatar + 6);
            return row;
        }

        Control MakeAiRow(AiProfile p, int rowWidth)
        {
            if (p == null) p = new AiProfile { Title = "No response", Summary = "The AI engine returned an empty answer." };

            int iconSize = 30, gap = 10;
            int cardW = rowWidth - iconSize - gap - 4;
            int inner = cardW - 32;
            var row = new Panel { Width = rowWidth, BackColor = Color.Transparent, Margin = new Padding(0, 4, 0, 12) };

            var icon = new CatalogCard { Size = new Size(iconSize, iconSize), Location = new Point(2, 4), Fill = Theme.Indigo, Stroke = Color.Transparent, Radius = 8 };
            Lbl("✨", 10, Color.White, FontStyle.Regular, 6, 5, icon);

            var card = new CatalogCard { Width = cardW, Location = new Point(iconSize + gap, 0) };

            int y = 16;
            Label title = Wrapped(p.Title, 10.5f, Theme.Text, FontStyle.Bold, 16, y, inner, card);
            y = title.Bottom + 2;

            if (!string.IsNullOrWhiteSpace(p.Reference))
            {
                Label reference = Wrapped(p.Reference, 8f, Theme.Muted, FontStyle.Regular, 16, y, inner, card);
                y = reference.Bottom + 6;
            }
            else y += 6;

            string score = p.ConfidenceScore ?? "";
            bool warn = score.StartsWith("⚠");
            card.Controls.Add(new Chip(score, warn ? Theme.AmberBg : Theme.GreenBg, warn ? Theme.Amber : Theme.Green, 22) { Location = new Point(16, y) });
            y += 22 + 10;

            var chips = new List<Chip>();
            if (p.Tags != null)
                foreach (string tag in p.Tags.Where(x => !string.IsNullOrWhiteSpace(x)))
                    chips.Add(new Chip(tag, Theme.IndigoSoft, Theme.Indigo, 22));
            if (!string.IsNullOrWhiteSpace(p.DeweyDecimal))
                chips.Add(new Chip(p.DeweyDecimal, Theme.Soft, Theme.Text, 22));

            if (chips.Count > 0)
            {
                int x = 16;
                Label tl = Lbl("Theological Tags:", 8, Theme.Muted, FontStyle.Bold, x, y + 3, card);
                x += tl.PreferredWidth + 8;
                foreach (Chip chip in chips)
                {
                    if (x + chip.Width > 16 + inner && x > 16) { x = 16; y += 28; }
                    chip.Location = new Point(x, y);
                    card.Controls.Add(chip);
                    x += chip.Width + 6;
                }
                y += 22 + 12;
            }

            Label summary = Wrapped(p.Summary, 9.2f, Theme.Text, FontStyle.Regular, 16, y, inner, card);
            y = summary.Bottom + 12;

            if (!string.IsNullOrWhiteSpace(p.PhysicalStock))
            {
                string stockText = "📦 Physical Stock & Action Plan:\n" + p.PhysicalStock;
                Font f = Theme.F(8.3f, FontStyle.Bold);
                var stock = new Label
                {
                    Text = stockText,
                    UseMnemonic = false,
                    AutoSize = false,
                    Font = f,
                    ForeColor = Theme.Green,
                    BackColor = Theme.GreenBg,
                    Padding = new Padding(10, 8, 10, 8),
                    Location = new Point(16, y),
                    Size = new Size(inner, TextHeight(stockText, f, inner - 20) + 16 + 4)
                };
                card.Controls.Add(stock);
                y = stock.Bottom + 4;
            }

            card.Height = y + 14;
            row.Controls.Add(icon);
            row.Controls.Add(card);
            row.Height = card.Height;
            return row;
        }

        AiProfile WelcomeProfile()
        {
            int low = Catalog.Count(b => b.Stock <= 5);
            return new AiProfile
            {
                Title = "TheologyLLM is ready",
                Reference = (_liveSql ? "Live GospelLinkDB catalog" : "Sample catalog (SQL Server not reachable)") + " • " + Catalog.Count + " titles",
                ConfidenceScore = "Ready",
                Tags = new List<string> { "Scripture search", "Ministry bundles", "Dead-stock advisor", "7-day forecast" },
                DeweyDecimal = "Dewey: 200–290",
                Summary = "Ask me to audit stock, build small-group or ministry bundles, clear slow-moving titles, or forecast demand around Sunday's sermon. Pick a quick task above or type your own question below.",
                PhysicalStock = Catalog.Count + " titles loaded • " + low + " low-stock alert" + (low == 1 ? "" : "s") + "."
            };
        }

        AiProfile NoteProfile(string title, string reference, string badge, string summary, string action)
        {
            return new AiProfile { Title = title, Reference = reference, ConfidenceScore = badge, Tags = new List<string>(), DeweyDecimal = "", Summary = summary, PhysicalStock = action };
        }

        // ===================== AI query (port of SendCleanAiQueryAsync) =====================
        async Task SendQueryAsync(string query, string cacheKey = null, bool skipUserBubble = false)
        {
            query = (query ?? "").Trim();
            if (query.Length == 0 || _busy) return;

            _busy = true;
            UpdateBusyUi();
            if (!skipUserBubble) AddUserBubble(query);

            var sw = Stopwatch.StartNew();
            try
            {
                if (string.IsNullOrWhiteSpace(ApiKey))
                {
                    AddProfile(NoteProfile("AI engine is not configured", "Missing Groq API key", "⚠ Action needed",
                        "TheologyLLM needs a Groq API key to answer.\n1. Create a key at console.groq.com.\n2. Click the \"API Key\" button at the top of this page and paste it (valid for this session), or set the GROQ_API_KEY environment variable and restart the app.",
                        "Tip: keep the key out of source code and version control."));
                    return;
                }

                await EnsureCatalogAsync(false);
                string inventoryContext = JsonSerializer.Serialize(Catalog);
                string sample = _liveSql ? "" : " (NOTE: SQL Server was unreachable, so this is the built-in sample catalog.)";

                var requestBody = new
                {
                    model = Model,
                    reasoning_effort = "low",
                    response_format = new { type = "json_object" },
                    messages = new[]
                    {
                    new
                    {
                        role = "system",
                        content = "You are TheologyLLM inside GospelLink, a Christian Bookstore ERP. Here is the COMPLETE live SQL Server inventory (" + Catalog.Count + " total titles)" + sample + ": " + inventoryContext + ". " +
                                  "When listing multiple books or bundles, format EACH item on its own separate line using newline characters (\\n) so they are easy to read apart—never combine multiple items into one paragraph. " +
                                  "Respond ONLY with a valid JSON object matching this exact schema: " +
                                  "{ " +
                                  "\"Title\": \"Theological Intelligence & Merchandising Brief\", " +
                                  "\"Reference\": \"Full Store Inventory (" + Catalog.Count + " Titles) or Specific Book Title\", " +
                                  "\"ConfidenceScore\": \"98.5% Live SQL Match\", " +
                                  "\"Tags\": [\"Tag1\", \"Tag2\", \"Tag3\"], " +
                                  "\"DeweyDecimal\": \"Dewey: 200-260\", " +
                                  "\"Summary\": \"Put each matching book, bundle, or recommendation on its own line with a number, e.g.:\\n1. Item Name — Price — Clear insight.\\n2. Next Item...\", " +
                                  "\"PhysicalStock\": \"Put each item's branch stock & action advice on its own line, e.g.:\\n• Book Title: 25 in stock (Victory Fort Book Table)\\n• Next Book: 0 (Special Order)\" " +
                                  "}"
                    },
                    new { role = "user", content = query }
                },
                    temperature = 0.3,
                    max_tokens = 2048
                };

                var (ok, raw) = await PostChatAsync(requestBody);
                sw.Stop();

                if (!ok)
                {
                    AddProfile(NoteProfile("AI engine error", "Groq API request failed", "⚠ Not completed",
                        "The request was not accepted by the AI service.", raw.Length > 600 ? raw.Substring(0, 600) + "…" : raw));
                    return;
                }

                OpenAiChatResponse result = JsonSerializer.Deserialize<OpenAiChatResponse>(raw);
                string content = (result != null && result.Choices != null && result.Choices.Count > 0 && result.Choices[0].Message != null)
                    ? result.Choices[0].Message.Content : "{}";

                _lastLatency = sw.Elapsed.TotalSeconds;
                _queries++;
                _tokens += result != null && result.Usage != null ? result.Usage.TotalTokens : 0;
                RefreshKpi();

                AiProfile profile;
                try
                {
                    profile = JsonSerializer.Deserialize<AiProfile>(content, CaseInsensitive);
                }
                catch (JsonException)
                {
                    profile = NoteProfile("Theological Intelligence & Merchandising Brief", "Unstructured answer", "⚠ Unformatted reply", content, "");
                }

                if (profile != null)
                {
                    if (!string.IsNullOrWhiteSpace(cacheKey)) ForecastCache[cacheKey] = profile;
                    AddProfile(profile);
                }
            }
            catch (Exception ex)
            {
                AddProfile(NoteProfile("AI connection error", "Could not reach the AI service", "⚠ Not completed", ex.Message,
                    "Check your internet connection and API key, then try again."));
            }
            finally
            {
                _busy = false;
                UpdateBusyUi();
            }
        }

        static async Task<(bool ok, string raw)> PostChatAsync(object body)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions"))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
                req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
                using (HttpResponseMessage resp = await Http.SendAsync(req))
                {
                    string raw = await resp.Content.ReadAsStringAsync();
                    return (resp.IsSuccessStatusCode, raw);
                }
            }
        }

        // ===================== SQL Server (port of LoadCatalogFromSqlServerAsync) =====================
        async Task InitialLoadAsync()
        {
            try
            {
                if (!_loadedOnce)
                {
                    _loadedOnce = true;
                    await EnsureCatalogAsync(true);
                }
                if (IsDisposed) return;
                RefreshKpi();
                RenderForecast();
                RenderLowStock();
                if (Chat.Count == 0) RenderChat();   // refresh the welcome card with the real catalog numbers
            }
            catch (Exception ex)
            {
                _sqlNote = ex.Message;
            }
        }

        static async Task EnsureCatalogAsync(bool force)
        {
            if (!force && (DateTime.UtcNow - _lastLoad).TotalSeconds < 30) return;
            _lastLoad = DateTime.UtcNow;
            await TryLoadCatalogAsync();
            await LoadForecastsAsync();
        }

        static async Task TryLoadCatalogAsync()
        {
            try
            {
                var books = new List<CatalogBook>();
                using (var conn = new SqlConnection(DbConnectionString))
                {
                    await conn.OpenAsync();
                    using (var cmd = new SqlCommand(CatalogSql, conn))
                    using (var reader = await cmd.ExecuteReaderAsync())
                    {
                        while (await reader.ReadAsync())
                        {
                            books.Add(new CatalogBook(
                                Convert.ToString(reader["Isbn"]) ?? "",
                                Convert.ToString(reader["Title"]) ?? "",
                                Convert.ToString(reader["AuthorOrPublisher"]) ?? "",
                                Convert.ToString(reader["CategoryOrDewey"]) ?? "230",
                                Convert.ToInt32(reader["TotalStock"]),
                                Convert.ToString(reader["BranchLocations"]) ?? "Main Branch",
                                Convert.ToDecimal(reader["Price"])));
                        }
                    }
                }

                if (books.Count > 0)
                {
                    Catalog.Clear();
                    Catalog.AddRange(books);
                    _liveSql = true;
                    _sqlNote = "";
                }
            }
            catch (Exception ex)
            {
                // keep whatever catalog we already have (live data from earlier, or the sample list)
                _sqlNote = ex.Message;
                if (_liveSql == false && Catalog.Count == 0) Catalog.AddRange(SampleBooks());
            }
        }

        static async Task LoadForecastsAsync()
        {
            var items = new List<DemandForecastItem>();
            try
            {
                using (var conn = new SqlConnection(DbConnectionString))
                {
                    await conn.OpenAsync();
                    using (var cmd = new SqlCommand(ForecastSql, conn))
                    using (var reader = await cmd.ExecuteReaderAsync())
                    {
                        while (await reader.ReadAsync())
                        {
                            string title = Convert.ToString(reader["Title"]) ?? "";
                            int pred = Convert.ToInt32(reader["PredictedUnits"]);
                            int stock = Convert.ToInt32(reader["OnHand"]);
                            int cover = stock <= 0 ? 0 : (pred > 0 ? Math.Max(1, (int)Math.Round(stock * 7.0 / pred)) : 14);
                            int surge = Math.Max(15, Math.Min(75, pred * 4 + 12));
                            items.Add(new DemandForecastItem
                            {
                                Title = title,
                                Predicted7DayUnits = pred,
                                OnHandStock = stock,
                                DaysOfCover = cover,
                                SurgeBadge = "+" + surge + "% Surge • " + pred + " units/wk",
                                IsAtRisk = stock < pred
                            });
                        }
                    }
                }
            }
            catch
            {
                // fall back to a velocity estimate from the catalog below
            }

            if (items.Count == 0 && Catalog.Count > 0)
            {
                int[] samples = { 48, 36, 29 };
                List<CatalogBook> top = Catalog.OrderBy(b => b.Stock).Take(3).ToList();
                for (int i = 0; i < top.Count; i++)
                {
                    CatalogBook b = top[i];
                    int pred = Math.Max(6, b.Stock + 6);
                    int cover = b.Stock <= 0 ? 0 : Math.Max(1, (int)Math.Round(b.Stock * 7.0 / pred));
                    items.Add(new DemandForecastItem
                    {
                        Title = b.Title,
                        Predicted7DayUnits = pred,
                        OnHandStock = b.Stock,
                        DaysOfCover = cover,
                        SurgeBadge = "+" + samples[i] + "% Surge • " + pred + " units/wk",
                        IsAtRisk = b.Stock < pred
                    });
                }
            }

            _forecasts = items;
        }

        // ===================== right column: sermon / forecast / low stock =====================
        Control BuildSermonCard()
        {
            var card = new CatalogCard { Dock = DockStyle.Top, Height = 156, Fill = Theme.Navy, Stroke = Color.Transparent, Radius = 12 };

            _sermonStatus = Lbl("●  Sunday Sermon AI Match", 8.5f, Color.FromArgb(52, 211, 153), FontStyle.Bold, 16, 14, card);

            var shuffle = new Button { Text = "🎲", Size = new Size(30, 26), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(30, 41, 59), ForeColor = Color.White, Font = Theme.F(8, FontStyle.Bold), Cursor = Cursors.Hand };
            shuffle.FlatAppearance.BorderSize = 0;
            shuffle.Click += async (_, _) => await RandomizeSermonAsync();

            var match = new Button { Text = "✎ Match Sermon", Size = new Size(116, 26), FlatStyle = FlatStyle.Flat, BackColor = Theme.Indigo, ForeColor = Color.White, Font = Theme.F(7.6f, FontStyle.Bold), Cursor = Cursors.Hand };
            match.FlatAppearance.BorderSize = 0;
            match.Click += async (_, _) => await PromptAndMatchSermonAsync();
            card.Controls.Add(shuffle);
            card.Controls.Add(match);

            _sermonSeriesL = Ellipsis(_sermonSeries, 7f, Color.FromArgb(148, 163, 184), FontStyle.Bold, 16, 44, card);
            _sermonTitleL = Ellipsis(_sermonTitle, 10.8f, Color.White, FontStyle.Bold, 16, 62, card);
            _sermonMetaL = new Label
            {
                Text = "📖 Passage: " + _sermonPassage + "\nPreacher: " + _sermonPreacher + "   |   Synced with Sanctuary",
                UseMnemonic = false,
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = Theme.F(7.8f),
                BackColor = Color.Transparent,
                AutoSize = false,
                Location = new Point(16, 94),
                Size = new Size(300, 40)
            };
            card.Controls.Add(_sermonMetaL);

            card.Resize += (_, _) =>
            {
                match.Location = new Point(card.Width - match.Width - 14, 11);
                shuffle.Location = new Point(match.Left - shuffle.Width - 6, 11);
                _sermonSeriesL.Width = Math.Max(40, card.Width - 32);
                _sermonTitleL.Width = Math.Max(40, card.Width - 32);
                _sermonMetaL.Width = Math.Max(40, card.Width - 32);
            };
            return card;
        }

        Control BuildForecastCard()
        {
            var card = new CatalogCard { Dock = DockStyle.Top, Height = 336 };
            Lbl("📊 AI DEMAND FORECAST (NEXT 7 DAYS):", 7.6f, Theme.Muted, FontStyle.Bold, 16, 14, card);

            _forecastHost = new Panel { Location = new Point(14, 40), Height = 240, BackColor = Color.Transparent };
            card.Controls.Add(_forecastHost);

            var run = new Button
            {
                Text = "✨ Run Full 7-Day AI Demand Forecast",
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.IndigoSoft,
                ForeColor = Theme.Indigo,
                Font = Theme.F(8.2f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Height = 34
            };
            run.FlatAppearance.BorderColor = Edge;
            run.Click += async (_, _) => await SendQueryAsync(
                "Analyze our live SQL inventory and predict 7-day demand surges driven by Sunday's sermon (" + _sermonPassage + ") and current branch stock levels.");
            card.Controls.Add(run);

            card.Resize += (_, _) =>
            {
                _forecastHost.Width = Math.Max(100, card.Width - 28);
                run.SetBounds(14, card.Height - 50, Math.Max(100, card.Width - 28), 34);
            };
            return card;
        }

        Control BuildLowStockCard()
        {
            var card = new CatalogCard { Dock = DockStyle.Top, Height = 340 };
            Lbl("⚠ Live Low-Stock & Restock Advisor", 9.5f, Theme.Text, FontStyle.Bold, 16, 14, card);
            _lowBadge = Lbl(" 0 Alerts ", 7.5f, Rose, FontStyle.Bold, 0, 16, card);
            _lowBadge.BackColor = RoseBg;
            var hint = Wrapped("Real-time SQL Server threshold monitor flagging titles with 5 or fewer copies across branches.", 7.6f, Theme.Muted, FontStyle.Regular, 16, 38, 300, card);

            _lowHost = new Panel { Location = new Point(14, 78), Height = 200, BackColor = Color.Transparent };
            card.Controls.Add(_lowHost);

            var restock = new Button
            {
                Text = "✨ Generate AI Restock Order Brief",
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.IndigoSoft,
                ForeColor = Theme.Indigo,
                Font = Theme.F(8.2f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            restock.FlatAppearance.BorderColor = Edge;
            restock.Click += async (_, _) => await SendQueryAsync(
                "Analyze all books in our SQL Server inventory with 5 or fewer copies in stock (including out-of-stock special order titles) and recommend priority restock quantities.");
            card.Controls.Add(restock);

            card.Resize += (_, _) =>
            {
                _lowBadge.Left = card.Width - _lowBadge.Width - 16;
                hint.Width = Math.Max(100, card.Width - 32);
                _lowHost.Width = Math.Max(100, card.Width - 28);
                restock.SetBounds(14, card.Height - 48, Math.Max(100, card.Width - 28), 32);
            };
            return card;
        }

        void RenderForecast()
        {
            if (!Alive(_forecastHost)) return;
            _forecastHost.SuspendLayout();
            ClearChildren(_forecastHost);

            List<DemandForecastItem> items = _forecasts.Take(3).ToList();
            if (items.Count == 0)
                Lbl("Loading forecast…", 8.5f, Theme.Muted, FontStyle.Regular, 4, 8, _forecastHost);

            // Dock=Top stacks in reverse add order, so add the last row first
            for (int i = items.Count - 1; i >= 0; i--)
            {
                _forecastHost.Controls.Add(ForecastRow(items[i]));
                if (i > 0) _forecastHost.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6, BackColor = Color.Transparent });
            }
            _forecastHost.ResumeLayout(true);
        }

        Control ForecastRow(DemandForecastItem it)
        {
            var row = new CatalogCard { Dock = DockStyle.Top, Height = 72, Radius = 8, Fill = Theme.HeaderBg };

            var cover = new CatalogCard { Size = new Size(42, 56), Location = new Point(8, 8), Fill = DarkBubble, Stroke = Color.Transparent, Radius = 6 };
            string shortCover = it.Title.Length > 12 ? it.Title.Substring(0, 12) + "…" : it.Title;
            cover.Controls.Add(new Label { Text = shortCover, UseMnemonic = false, ForeColor = Color.White, Font = Theme.F(6.5f, FontStyle.Bold), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.Transparent });
            row.Controls.Add(cover);

            string sub = it.OnHandStock <= 0 ? "Out of stock (0d cover)" : it.OnHandStock + " on hand • ~" + it.DaysOfCover + "d stock cover";
            Label title = Ellipsis(it.Title, 8.5f, Theme.Text, FontStyle.Bold, 58, 6, row);
            Label subL = Ellipsis(sub, 7.2f, Theme.Muted, FontStyle.Regular, 58, 26, row);
            row.Controls.Add(new Chip(it.SurgeBadge, it.IsAtRisk ? Theme.AmberBg : Theme.GreenBg, it.IsAtRisk ? Theme.Amber : Theme.Green, 20) { Location = new Point(58, 46) });

            var btn = new Button { Text = "✨ Forecast", Size = new Size(84, 24), FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Indigo, Font = Theme.F(7.3f, FontStyle.Bold), Cursor = Cursors.Hand };
            btn.FlatAppearance.BorderColor = Edge;
            btn.Click += async (_, _) => await InspectForecastAsync(it);
            row.Controls.Add(btn);

            row.Resize += (_, _) =>
            {
                btn.Location = new Point(row.Width - btn.Width - 8, 42);
                title.Width = Math.Max(40, row.Width - 66);
                subL.Width = Math.Max(40, row.Width - 66);
            };
            return row;
        }

        async Task InspectForecastAsync(DemandForecastItem item)
        {
            string cover = item.OnHandStock <= 0
                ? "0 days of stock cover (currently out of stock)"
                : item.DaysOfCover == 1 ? "1 day of stock cover" : item.DaysOfCover + " days of stock cover";

            string prompt = "Provide a 7-day AI demand forecast and restock recommendation for \"" + item.Title + "\" (Current stock: " + item.OnHandStock +
                            ", Predicted 7-day demand: " + item.Predicted7DayUnits + " units, " + cover + ", Sunday sermon context: " + _sermonPassage + ").";

            AiProfile cached;
            if (ForecastCache.TryGetValue(item.Title, out cached))
            {
                AddUserBubble(prompt);
                AddProfile(cached);      // zero-token cache, same as the original project
                return;
            }
            await SendQueryAsync(prompt, item.Title, false);
        }

        void RenderLowStock()
        {
            if (!Alive(_lowHost)) return;
            _lowHost.SuspendLayout();
            ClearChildren(_lowHost);

            List<CatalogBook> low = Catalog.Where(b => b.Stock <= 5).OrderBy(b => b.Stock).Take(3).ToList();
            int totalLow = Catalog.Count(b => b.Stock <= 5);
            if (Alive(_lowBadge))
            {
                _lowBadge.Text = " " + totalLow + " Alerts ";
                if (_lowBadge.Parent != null) _lowBadge.Left = _lowBadge.Parent.Width - _lowBadge.Width - 16;
            }

            if (low.Count == 0)
            {
                Lbl("✔ All catalog titles are sufficiently stocked (> 5 copies).", 8.5f, Theme.Green, FontStyle.Bold, 2, 12, _lowHost);
                _lowHost.ResumeLayout(true);
                return;
            }

            for (int i = low.Count - 1; i >= 0; i--)
            {
                _lowHost.Controls.Add(LowStockRow(low[i]));
                if (i > 0) _lowHost.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 4, BackColor = Color.Transparent });
            }
            _lowHost.ResumeLayout(true);
        }

        Control LowStockRow(CatalogBook book)
        {
            var row = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Color.Transparent };
            bool isOut = book.Stock == 0;
            Color status = isOut ? Rose : Theme.Amber;
            string statusText = isOut ? "0 Left • Special Order Only" : book.Stock + " Left • Re-Order Soon";

            Label title = Ellipsis(book.Title, 8.5f, Theme.Text, FontStyle.Bold, 2, 0, row);
            Label price = Lbl(Peso(book.Price), 8, Theme.Muted, FontStyle.Bold, 0, 0, row);
            Label meta = Ellipsis(book.Author + " • " + book.Location, 7.2f, Theme.Muted, FontStyle.Regular, 2, 19, row);

            var track = new Panel { Height = 6, BackColor = Theme.Border, Location = new Point(2, 40) };
            var fill = new Panel { Height = 6, BackColor = status, Dock = DockStyle.Left };
            track.Controls.Add(fill);
            row.Controls.Add(track);
            Lbl(statusText, 7.2f, status, FontStyle.Bold, 2, 47, row);

            row.Resize += (_, _) =>
            {
                price.Left = row.Width - price.Width - 2;
                title.Width = Math.Max(40, price.Left - 8);
                meta.Width = Math.Max(40, row.Width - 6);
                track.Width = Math.Max(40, row.Width - 6);
                fill.Width = isOut ? 14 : Math.Min(track.Width, (int)(track.Width * (book.Stock / 20.0)));
            };
            return row;
        }

        // ===================== sermon match (port) =====================
        void SetSermonStatus(string text, Color color)
        {
            if (Alive(_sermonStatus)) { _sermonStatus.Text = text; _sermonStatus.ForeColor = color; }
        }

        void RefreshSermonLabels(string tail)
        {
            if (Alive(_sermonSeriesL)) _sermonSeriesL.Text = _sermonSeries;
            if (Alive(_sermonTitleL)) _sermonTitleL.Text = _sermonTitle;
            if (Alive(_sermonMetaL)) _sermonMetaL.Text = "📖 Passage: " + _sermonPassage + "\nPreacher: " + _sermonPreacher + "   |   " + tail;
        }

        async Task RandomizeSermonAsync()
        {
            var candidates = SermonBank.Where(s => s.Title != _sermonTitle).ToList();
            var picked = candidates[Rng.Next(candidates.Count)];
            _sermonSeries = picked.Series;
            _sermonTitle = picked.Title;
            _sermonPassage = picked.Passage;
            _sermonPreacher = picked.Preacher;

            RefreshSermonLabels("Refreshing AI Match...");
            SetSermonStatus("●  Randomizing & Matching...", Theme.Amber);

            await EnsureCatalogAsync(true);
            RenderForecast();
            RenderLowStock();
            RefreshKpi();
            await RunSermonMatchAsync();
        }

        async Task PromptAndMatchSermonAsync()
        {
            using (var dlg = new Form
            {
                Text = "Update Sunday Sermon & Run AI Stock Match",
                ClientSize = new Size(440, 270),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.F(9)
            })
            {
                TextBox Field(string caption, string value, int y)
                {
                    dlg.Controls.Add(Lbl(caption, 9, Theme.Text, FontStyle.Bold, 20, y));
                    var t = new TextBox { Text = value, Location = new Point(20, y + 22), Width = 400, Font = Theme.F(9.5f), BackColor = Theme.Card, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
                    dlg.Controls.Add(t);
                    return t;
                }

                TextBox txtTitle = Field("Sermon Title / Topic:", _sermonTitle.Trim('"'), 16);
                TextBox txtPassage = Field("Scripture Passage (e.g., Psalm 23, Ephesians 2:8-10):", _sermonPassage, 72);
                TextBox txtPreacher = Field("Preacher / Speaker:", _sermonPreacher, 128);

                var run = Btn("✨ Match Inventory with AI", true, 220, 36);
                run.Location = new Point(200, 200);
                run.DialogResult = DialogResult.OK;
                dlg.Controls.Add(run);
                dlg.AcceptButton = run;

                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                _sermonTitle = "\"" + txtTitle.Text.Trim() + "\"";
                _sermonPassage = txtPassage.Text.Trim();
                _sermonPreacher = txtPreacher.Text.Trim();
            }

            RefreshSermonLabels("AI Matching...");
            SetSermonStatus("●  Matching Catalog...", Theme.Amber);
            await EnsureCatalogAsync(true);
            RenderLowStock();
            RefreshKpi();
            await RunSermonMatchAsync();
        }

        async Task RunSermonMatchAsync()
        {
            var sw = Stopwatch.StartNew();
            try
            {
                if (string.IsNullOrWhiteSpace(ApiKey))
                {
                    SetSermonStatus("●  Add an API key to run the AI match", Theme.Amber);
                    RefreshSermonLabels("Sample forecast shown");
                    return;
                }

                string inventoryContext = JsonSerializer.Serialize(Catalog.OrderBy(_ => Rng.Next()).ToList());
                var requestBody = new
                {
                    model = Model,
                    reasoning_effort = "low",
                    response_format = new { type = "json_object" },
                    messages = new[]
                    {
                    new
                    {
                        role = "system",
                        content = "You are TheologyLLM inside GospelLink. Based on this live SQL Server inventory: " + inventoryContext + " and the upcoming Sunday sermon, forecast the top 3 books expected to surge in demand over the next 7 days (realistic SurgePct between 15 and 65). " +
                                  "Respond ONLY with valid JSON: { \"Forecasts\": [ { \"Title\": \"Exact book title from SQL inventory\", \"Predicted7DayUnits\": 14, \"SurgePct\": 42 } ] }"
                    },
                    new
                    {
                        role = "user",
                        content = "Sermon Title: " + _sermonTitle + ", Scripture Passage: " + _sermonPassage + ", Preacher: " + _sermonPreacher + ", RandomSeed: " + Rng.Next(1000, 9999)
                    }
                },
                    temperature = 0.75,
                    max_tokens = 1024
                };

                var (ok, raw) = await PostChatAsync(requestBody);
                sw.Stop();
                if (!ok) return;

                OpenAiChatResponse result = JsonSerializer.Deserialize<OpenAiChatResponse>(raw);
                string content = (result != null && result.Choices != null && result.Choices.Count > 0 && result.Choices[0].Message != null)
                    ? result.Choices[0].Message.Content : "{}";

                _lastLatency = sw.Elapsed.TotalSeconds;
                _queries++;
                _tokens += result != null && result.Usage != null ? result.Usage.TotalTokens : 0;
                RefreshKpi();

                AiDemandForecastResponse forecast = JsonSerializer.Deserialize<AiDemandForecastResponse>(content, CaseInsensitive);
                if (forecast != null && forecast.Forecasts != null && forecast.Forecasts.Count > 0)
                {
                    var updated = new List<DemandForecastItem>();
                    foreach (AiForecastEntry f in forecast.Forecasts)
                    {
                        CatalogBook book = Catalog.FirstOrDefault(b => b.Title.Equals(f.Title, StringComparison.OrdinalIgnoreCase));
                        int stock = book != null ? book.Stock : 0;
                        int pred = Math.Max(4, f.Predicted7DayUnits);
                        int surge = Math.Max(15, Math.Min(75, f.SurgePct));
                        int cover = stock <= 0 ? 0 : Math.Max(1, (int)Math.Round(stock * 7.0 / pred));
                        updated.Add(new DemandForecastItem
                        {
                            Title = book != null ? book.Title : f.Title,
                            Predicted7DayUnits = pred,
                            OnHandStock = stock,
                            DaysOfCover = cover,
                            SurgeBadge = "+" + surge + "% Surge • " + pred + " units/wk",
                            IsAtRisk = stock < pred
                        });
                    }
                    _forecasts = updated;
                    RenderForecast();
                }
            }
            catch
            {
                // keep the SQL-based fallback forecast list if the AI is offline
            }
            finally
            {
                SetSermonStatus("●  Sunday Sermon AI Match", Color.FromArgb(52, 211, 153));
                RefreshSermonLabels("Synced with Sanctuary");
            }
        }

        // ===================== engine status + API key =====================
        void ShowStatus()
        {
            MessageBox.Show(
                "Active Model: " + Model + " (Groq API)\n" +
                "API key: " + (string.IsNullOrWhiteSpace(ApiKey) ? "NOT SET" : "configured") + "\n" +
                "Last Response Speed: " + (_lastLatency > 0 ? _lastLatency.ToString("0.00") + "s" : "Standby") + "\n" +
                "Session Queries Executed: " + _queries + "\n" +
                "Session Tokens Used: " + _tokens.ToString("N0") + "\n" +
                "Catalog Titles: " + Catalog.Count + (_liveSql ? " (live SQL Server)" : " (sample data)") + "\n" +
                (_liveSql || _sqlNote == "" ? "" : "\nSQL note: " + _sqlNote),
                "AI Engine Status", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void ShowKeyDialog()
        {
            using (var dlg = new Form
            {
                Text = "Groq API Key",
                ClientSize = new Size(440, 170),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                BackColor = Theme.Card,
                ForeColor = Theme.Text,
                Font = Theme.F(9)
            })
            {
                dlg.Controls.Add(Lbl("Paste your Groq API key (kept in memory for this session only):", 9, Theme.Text, FontStyle.Bold, 20, 16));
                var txt = new TextBox { Location = new Point(20, 44), Width = 400, Font = Theme.F(9.5f), UseSystemPasswordChar = true, BackColor = Theme.Card, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
                dlg.Controls.Add(txt);
                dlg.Controls.Add(Lbl("To keep it permanently, set the GROQ_API_KEY environment variable.", 8, Theme.Muted, FontStyle.Regular, 20, 80));

                var save = Btn("Save", true, 110, 34); save.Location = new Point(310, 116); save.DialogResult = DialogResult.OK;
                var cancel = Btn("Cancel", false, 90, 34); cancel.Location = new Point(212, 116); cancel.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(save); dlg.Controls.Add(cancel);
                dlg.AcceptButton = save; dlg.CancelButton = cancel;

                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(txt.Text))
                {
                    _sessionKey = txt.Text.Trim();
                    MessageBox.Show("API key saved for this session.", "GospelLink AI", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }
    }
}