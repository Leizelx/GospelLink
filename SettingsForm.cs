using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace GospelLink
{
    // UI only for now: sample data lives in this file. Needs Theme, CatalogCard and Chip from your Catalog file.
    public partial class SettingsForm : Form
    {
        static readonly string[] Tabs = { "Profile", "Account", "Notifications", "Appearance" };

        // switches keep their state while the app runs (static survives page rebuilds / reopening)
        static readonly Dictionary<string, bool> Prefs = new Dictionary<string, bool>
    {
        { "2fa", true }, { "loginAlerts", true }, { "autoSignOut", false },
        { "lowStock", true }, { "poApproval", true }, { "newCustomer", false }, { "dailySummary", true },
        { "compact", false }
    };

        static string _device, _ip;

        // ---------- profile photo (shared with the top-bar avatar in DashboardForm) ----------
        static Image _photo;
        static bool _photoLoaded;

        /// <summary>Raised after the profile photo is changed or removed.</summary>
        public static event Action PhotoChanged;

        static string PhotoPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GospelLink", "profile-photo.png"); }
        }

        /// <summary>The current profile photo (square), or null when none is set. It is remembered between runs.</summary>
        public static Image Photo
        {
            get
            {
                if (!_photoLoaded)
                {
                    _photoLoaded = true;
                    try
                    {
                        if (File.Exists(PhotoPath))
                            using (var fs = File.OpenRead(PhotoPath))
                            using (var img = Image.FromStream(fs))
                                _photo = SquareCrop(img, 256);
                    }
                    catch { _photo = null; }
                }
                return _photo;
            }
        }

        /// <summary>Loads an image file, crops it to a square, saves it and tells everyone (settings page + top bar).</summary>
        public static bool SetPhotoFromFile(string path)
        {
            try
            {
                Bitmap square;
                using (var fs = File.OpenRead(path))
                using (var img = Image.FromStream(fs))
                    square = SquareCrop(img, 256);

                Directory.CreateDirectory(Path.GetDirectoryName(PhotoPath));
                square.Save(PhotoPath, ImageFormat.Png);
                _photoLoaded = true;
                _photo = square;
                RaisePhotoChanged();
                return true;
            }
            catch { return false; }
        }

        public static void ClearPhoto()
        {
            try { if (File.Exists(PhotoPath)) File.Delete(PhotoPath); } catch { }
            _photo = null;
            _photoLoaded = true;
            RaisePhotoChanged();
        }

        static void RaisePhotoChanged()
        {
            Action handler = PhotoChanged;
            if (handler != null) handler();
        }

        /// <summary>Center-crops to a square and scales to size x size.</summary>
        public static Bitmap SquareCrop(Image src, int size)
        {
            int side = Math.Min(src.Width, src.Height);
            var from = new Rectangle((src.Width - side) / 2, (src.Height - side) / 2, side, side);
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, size, size), from, GraphicsUnit.Pixel);
            }
            return bmp;
        }

        // ---------- staff list (sample data) ----------
        class StaffMember
        {
            public string Name = "", Email = "", Role = "", Scope = "";
            public bool Active = true, Locked;   // Locked = the signed-in administrator (cannot be removed)
        }

        static readonly List<StaffMember> Staff = new List<StaffMember>
    {
        new StaffMember { Name = "John Eric", Email = "john.eric@gracecommunity.ph", Role = "Administrator", Scope = "Full System Access & Financials", Locked = true },
        new StaffMember { Name = "Eleanor Vance", Email = "eleanor.vance@glo-sanctuary.org", Role = "Head Librarian", Scope = "Catalog & Inventory Manager" },
        new StaffMember { Name = "Pastor Marcus Bell", Email = "marcus.bell@gracecommunity.ph", Role = "Ministry Lead", Scope = "View & Checkout Clearance" },
    };

        Panel _content, _tabStrip, _bodyHost;
        bool _builtDark;
        string _tab = Tabs[0];

        /// <summary>Raised when the user picks Light / Dark on the Appearance tab (DashboardForm switches the whole app).</summary>
        public event Action<bool> ThemeChosen;

        public SettingsForm()
        {
            // Embeddable page, same pattern as the other modules.
            Text = "GospelLink - Profile & Settings";
            FormBorderStyle = FormBorderStyle.None;
            TopLevel = false;
            Dock = DockStyle.Fill;
            Font = Theme.F(9);
            Tag = "KeepOriginalTheme";   // DashboardForm skips it; the page themes itself

            Build();

            PhotoChanged += OnPhotoChanged;
            Disposed += (_, _) => PhotoChanged -= OnPhotoChanged;
        }

        void OnPhotoChanged()
        {
            if (!IsDisposed && IsHandleCreated) BeginInvoke(new Action(RenderBody));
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

            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(24, 12, 24, 24) };
            _bodyHost = new Panel { Dock = DockStyle.Top, Height = 560, BackColor = Color.Transparent };
            Control[] sections = { BuildHeader(), _bodyHost };
            for (int i = sections.Length - 1; i >= 0; i--) _content.Controls.Add(sections[i]);
            Controls.Add(_content);

            RenderTabs();
            RenderBody();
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

        /// <summary>Two cards side by side (50 / 50).</summary>
        static Panel Split(Control left, Control right, int height)
        {
            var t = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.Dock = DockStyle.Fill; left.Margin = new Padding(0, 8, 8, 8);
            right.Dock = DockStyle.Fill; right.Margin = new Padding(8, 8, 0, 8);
            t.Controls.Add(left, 0, 0);
            t.Controls.Add(right, 1, 0);
            return Wrap(t, height);
        }

        /// <summary>Thin separator line that follows the parent's width.</summary>
        static void AddRule(Control parent, int x, Func<int> y)
        {
            var line = new Panel { Height = 1, BackColor = Theme.Border };
            parent.Controls.Add(line);
            parent.Resize += (_, _) => line.SetBounds(x, y(), Math.Max(20, parent.Width - 2 * x), 1);
        }

        static Label Link(string text, float size, Color color, int y, Control parent, Action onClick)
        {
            var l = Lbl(text, size, color, FontStyle.Bold, 0, y, parent);
            l.Cursor = Cursors.Hand;
            l.Click += (_, _) => onClick();
            return l;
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

        static void Soon(string what)
        {
            MessageBox.Show(what + " will be connected in the next development phase.", "GospelLink Settings",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        static Color Rose { get { return Theme.Dark ? Color.FromArgb(252, 129, 129) : Color.FromArgb(185, 28, 28); } }
        internal static Color Edge { get { return Theme.Dark ? Color.FromArgb(99, 102, 241) : Color.FromArgb(196, 201, 245); } }

        static string DeviceInfo()
        {
            if (_device == null)
            {
                try { _device = Environment.MachineName + " (" + System.Runtime.InteropServices.RuntimeInformation.OSDescription + ")"; }
                catch { _device = "This device"; }
            }
            return _device;
        }

        static string LocalIp()
        {
            if (_ip == null)
            {
                _ip = "192.168.1.140";
                try
                {
                    foreach (var a in System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName()).AddressList)
                        if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) { _ip = a.ToString(); break; }
                }
                catch { }
            }
            return _ip + " (Manila, PH)";
        }

        // ---------- header: breadcrumb, title, tabs ----------
        Control BuildHeader()
        {
            var head = new Panel { Dock = DockStyle.Top, Height = 150, BackColor = Color.Transparent };
            var crumb = Lbl("Administration", 8, Theme.Text, FontStyle.Regular, 0, 6, head);
            var slash = Lbl("/", 8, Theme.Muted, FontStyle.Regular, crumb.PreferredWidth + 8, 6, head);
            Lbl("Settings", 8, Theme.Indigo, FontStyle.Bold, slash.Left + slash.PreferredWidth + 8, 6, head);
            Lbl("Profile & Settings", 20, Theme.Text, FontStyle.Bold, 0, 28, head);

            _tabStrip = new Panel { BackColor = Color.Transparent, Location = new Point(0, 96), Height = 48 };
            _tabStrip.Resize += (_, _) =>
            {
                foreach (Control c in _tabStrip.Controls)
                    if (c.Name == "rule") c.SetBounds(0, 45, _tabStrip.Width, 1);
            };
            head.Controls.Add(_tabStrip);
            head.Resize += (_, _) => _tabStrip.Width = Math.Max(100, head.Width);
            return head;
        }

        void RenderTabs()
        {
            if (_tabStrip == null) return;
            _tabStrip.SuspendLayout();
            ClearChildren(_tabStrip);

            var rule = new Panel { Name = "rule", Height = 1, BackColor = Theme.Border };
            _tabStrip.Controls.Add(rule);
            rule.SetBounds(0, 45, Math.Max(100, _tabStrip.Width), 1);

            int x = 0;
            foreach (string tab in Tabs)
            {
                bool active = tab == _tab;
                var lbl = new Label
                {
                    Text = tab,
                    UseMnemonic = false,
                    AutoSize = true,
                    Font = Theme.F(10, active ? FontStyle.Bold : FontStyle.Regular),
                    ForeColor = active ? Theme.Indigo : Theme.Text,
                    BackColor = Color.Transparent,
                    Cursor = Cursors.Hand,
                    Location = new Point(x, 12)
                };
                _tabStrip.Controls.Add(lbl);
                int right = x + lbl.PreferredWidth;

                string picked = tab;
                EventHandler pick = (_, _) => BeginInvoke(new Action(() => { _tab = picked; RenderTabs(); RenderBody(); }));
                lbl.Click += pick;

                if (tab == "Notifications")
                {
                    var badge = new Chip("2", Theme.IndigoSoft, Theme.Indigo, 20) { Location = new Point(right + 8, 13), Cursor = Cursors.Hand };
                    badge.Click += pick;
                    _tabStrip.Controls.Add(badge);
                    right = badge.Right;
                }

                if (active)
                {
                    var underline = new Panel { Height = 2, BackColor = Theme.Indigo, Location = new Point(x, 44), Width = right - x };
                    _tabStrip.Controls.Add(underline);
                    underline.BringToFront();
                }
                x = right + 30;
            }
            _tabStrip.ResumeLayout(true);
        }

        void RenderBody()
        {
            if (_bodyHost == null) return;
            _bodyHost.SuspendLayout();
            ClearChildren(_bodyHost);

            Control[] parts;
            switch (_tab)
            {
                case "Account":
                    parts = new Control[]
                    {
                    Wrap(BuildPrefsCard("Account Security", "Protect your administrator account.", new[]
                    {
                        new[] { "2fa", "Two-factor authentication", "Require a verification code when signing in from a new device." },
                        new[] { "loginAlerts", "Login alerts", "Email me when a new device signs in to this account." },
                        new[] { "autoSignOut", "Auto sign-out", "Sign out automatically after 30 minutes of inactivity." },
                    }), 340)
                    };
                    break;

                case "Notifications":
                    parts = new Control[]
                    {
                    Wrap(BuildPrefsCard("Notification Preferences", "Choose which alerts reach your bell and inbox.", new[]
                    {
                        new[] { "lowStock", "Low-stock alerts", "Notify me when a title drops to 5 copies or fewer." },
                        new[] { "poApproval", "Purchase order approvals", "Notify me when a purchase order is waiting for approval." },
                        new[] { "newCustomer", "New customer registrations", "Notify me when a new patron or ministry account is created." },
                        new[] { "dailySummary", "Daily sales summary", "Email a summary of the day's sales every evening." },
                    }), 420)
                    };
                    break;

                case "Appearance":
                    parts = new Control[] { Wrap(BuildAppearanceCard(), 400) };
                    break;

                default:
                    parts = new Control[] { Wrap(BuildProfileCard(), 286), Split(BuildMinistryCard(), BuildSessionCard(), 290), Wrap(BuildStaffCard(), 132 + Staff.Count * 64 + 24 + 16) };
                    break;
            }

            int h = 0;
            foreach (Control p in parts) h += p.Height;
            _bodyHost.Height = h + 8;
            for (int i = parts.Length - 1; i >= 0; i--) _bodyHost.Controls.Add(parts[i]);
            _bodyHost.ResumeLayout(true);
        }

        // ================= Profile tab =================
        Control BuildProfileCard()
        {
            var card = new CatalogCard();

            // avatar (shows the chosen photo, falls back to initials) with camera badge
            var avatar = new CirclePhoto { Size = new Size(88, 88), Location = new Point(28, 26), Initials = "JE", Photo = Photo, Cursor = Cursors.Hand };
            avatar.Click += (_, _) => ChangePhoto();
            card.Controls.Add(avatar);
            var cam = new CatalogCard { Size = new Size(26, 26), Location = new Point(92, 88), Radius = 13, Fill = Theme.Indigo, Stroke = Theme.Card, Cursor = Cursors.Hand };
            var camGlyph = Lbl("◉", 8, Color.White, FontStyle.Bold, 0, 0, cam);
            camGlyph.Location = new Point((26 - camGlyph.PreferredWidth) / 2, (26 - camGlyph.PreferredHeight) / 2);
            camGlyph.Click += (_, _) => ChangePhoto();
            cam.Click += (_, _) => ChangePhoto();
            card.Controls.Add(cam);
            cam.BringToFront();

            var changeLink = Link("Change Photo", 8.5f, Theme.Indigo, 126, card, ChangePhoto);
            changeLink.Location = new Point(28 + (88 - changeLink.PreferredWidth) / 2, 126);
            if (Photo != null)
            {
                var removeLink = Link("Remove photo", 8, Theme.Muted, 146, card, () => ClearPhoto());
                removeLink.Location = new Point(28 + (88 - removeLink.PreferredWidth) / 2, 148);
            }

            // details
            const int labelX = 160, valueX = 320;
            Lbl("Name:", 9.5f, Theme.Muted, FontStyle.Regular, labelX, 30, card);
            Lbl("John Eric Delacruz", 9.5f, Theme.Text, FontStyle.Bold, valueX, 30, card);

            Lbl("Email:", 9.5f, Theme.Muted, FontStyle.Regular, labelX, 66, card);
            var email = Lbl("johneric@gmail.com", 9.5f, Theme.Text, FontStyle.Bold, valueX, 66, card);
            Lbl("✔", 9.5f, Theme.Green, FontStyle.Bold, email.Right + 6, 66, card);

            Lbl("Role:", 9.5f, Theme.Muted, FontStyle.Regular, labelX, 102, card);
            card.Controls.Add(new Chip("Administrator", Theme.IndigoSoft, Theme.Indigo, 22) { Location = new Point(valueX, 100) });

            Lbl("Member Since:", 9.5f, Theme.Muted, FontStyle.Regular, labelX, 138, card);
            Lbl("October 2026", 9.5f, Theme.Text, FontStyle.Bold, valueX, 138, card);

            var edit = Btn("✎   Edit Profile", true, 160, 48);
            edit.Click += (_, _) => Soon("Editing your profile");
            card.Controls.Add(edit);

            AddRule(card, 28, () => 176);

            // change password
            var lockIcon = new CatalogCard { Size = new Size(48, 48), Location = new Point(28, 204), Radius = 10, Fill = Theme.IndigoSoft, Stroke = Color.Transparent };
            var lockGlyph = Lbl("🔒", 13, Theme.Indigo, FontStyle.Regular, 0, 0, lockIcon);
            lockGlyph.Location = new Point((48 - lockGlyph.PreferredWidth) / 2, (48 - lockGlyph.PreferredHeight) / 2);
            card.Controls.Add(lockIcon);
            Lbl("Change Password", 12.5f, Theme.Text, FontStyle.Bold, 92, 202, card);
            Lbl("Update your password for better security.", 9.5f, Theme.Muted, FontStyle.Regular, 92, 230, card);

            var pwd = Btn("⚿   Change Password", true, 210, 48);
            pwd.Click += (_, _) => Soon("Changing your password");
            card.Controls.Add(pwd);

            card.Resize += (_, _) =>
            {
                edit.Location = new Point(card.Width - edit.Width - 28, 68);
                pwd.Location = new Point(card.Width - pwd.Width - 28, 204);
            };
            return card;
        }

        Control BuildMinistryCard()
        {
            var card = new CatalogCard();
            var icon = new CatalogCard { Size = new Size(42, 42), Location = new Point(22, 22), Radius = 10, Fill = Theme.GreenBg, Stroke = Color.Transparent };
            var g = Lbl("⛪", 13, Theme.Green, FontStyle.Regular, 0, 0, icon);
            g.Location = new Point((42 - g.PreferredWidth) / 2, (42 - g.PreferredHeight) / 2);
            card.Controls.Add(icon);

            Lbl("Ministry Department", 12.5f, Theme.Text, FontStyle.Bold, 76, 20, card);
            Lbl("Default inventory channel", 8, Theme.Muted, FontStyle.Bold, 76, 44, card);
            var desc = Para("Your profile is assigned to oversight of theological literature, scripture distribution, and devotional print runs.", 8.8f, Theme.Muted, 22, 80, 40, card);

            var box = new CatalogCard { Radius = 8, Fill = Theme.HeaderBg, Height = 48, Location = new Point(22, 134) };
            Lbl("▯", 11, Theme.Indigo, FontStyle.Bold, 14, 12, box);
            Lbl("Biblical Studies & Missions", 9.5f, Theme.Text, FontStyle.Regular, 42, 14, box);
            var primary = new Chip("Primary", Theme.GreenBg, Theme.Green, 22);
            box.Controls.Add(primary);
            box.Resize += (_, _) => primary.Location = new Point(box.Width - primary.Width - 12, 13);
            card.Controls.Add(box);

            AddRule(card, 22, () => card.Height - 56);
            var manage = Link("Manage Assignments  →", 8.5f, Theme.Indigo, 0, card, () => Soon("Managing assignments"));

            card.Resize += (_, _) =>
            {
                desc.Width = Math.Max(100, card.Width - 44);
                box.Width = Math.Max(100, card.Width - 44);
                manage.Location = new Point(card.Width - manage.Width - 22, card.Height - 38);
            };
            return card;
        }

        Control BuildSessionCard()
        {
            var card = new CatalogCard();
            var icon = new CatalogCard { Size = new Size(42, 42), Location = new Point(22, 22), Radius = 10, Fill = Theme.IndigoSoft, Stroke = Color.Transparent };
            var g = Lbl("🖥", 13, Theme.Indigo, FontStyle.Regular, 0, 0, icon);
            g.Location = new Point((42 - g.PreferredWidth) / 2, (42 - g.PreferredHeight) / 2);
            card.Controls.Add(icon);

            Lbl("Current Active Session", 12.5f, Theme.Text, FontStyle.Bold, 76, 20, card);
            Lbl("Authorized terminal", 8, Theme.Muted, FontStyle.Bold, 76, 44, card);

            Lbl("Device / OS:", 8.8f, Theme.Muted, FontStyle.Regular, 22, 88, card);
            var device = new Label { Text = DeviceInfo(), UseMnemonic = false, AutoEllipsis = true, AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Font = Theme.F(8.8f, FontStyle.Bold), ForeColor = Theme.Text, BackColor = Color.Transparent, Location = new Point(110, 84), Height = 24 };
            card.Controls.Add(device);

            Lbl("IP Address:", 8.8f, Theme.Muted, FontStyle.Regular, 22, 126, card);
            var ipBox = new CatalogCard { Radius = 6, Fill = Theme.HeaderBg, Height = 26 };
            var ipText = Lbl(LocalIp(), 8.5f, Theme.Text, FontStyle.Regular, 10, 4, ipBox);
            ipBox.Width = ipText.PreferredWidth + 20;
            card.Controls.Add(ipBox);

            Lbl("Status:", 8.8f, Theme.Muted, FontStyle.Regular, 22, 164, card);
            var status = Lbl("●  Active Now", 8.8f, Theme.Green, FontStyle.Bold, 0, 164, card);

            AddRule(card, 22, () => card.Height - 56);
            var logout = Link("⇥  Log out of all devices", 8.5f, Rose, 0, card, () => Soon("Signing out all devices"));

            card.Resize += (_, _) =>
            {
                device.Width = Math.Max(80, card.Width - 22 - 110);
                ipBox.Location = new Point(card.Width - ipBox.Width - 22, 123);
                status.Location = new Point(card.Width - status.Width - 22, 164);
                logout.Location = new Point(card.Width - logout.Width - 22, card.Height - 38);
            };
            return card;
        }

        // ================= profile photo picker =================
        void ChangePhoto()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Choose a profile photo",
                Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files (*.*)|*.*",
                CheckFileExists = true
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                if (!SetPhotoFromFile(dlg.FileName))
                    MessageBox.Show("That file could not be opened as an image. Please choose a PNG, JPG, BMP or GIF file.",
                        "Change Photo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ================= staff access & stewardship roles =================
        static string Initials(string name)
        {
            string[] skip = { "Pastor", "Dr.", "Rev.", "Ptr." };
            string[] words = (name ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => !skip.Contains(w)).ToArray();
            if (words.Length == 0) return "?";
            if (words.Length == 1) return words[0].Substring(0, 1).ToUpper();
            return (words[0].Substring(0, 1) + words[words.Length - 1].Substring(0, 1)).ToUpper();
        }

        /// <summary>Left edge of each column (user, role, scope, status) for a card of width w.</summary>
        static int[] ColX(int w)
        {
            int u = w - 48;
            return new[] { 24, 24 + (int)(u * 0.30), 24 + (int)(u * 0.47), 24 + (int)(u * 0.74) };
        }

        Control BuildStaffCard()
        {
            var card = new CatalogCard();

            var icon = new CatalogCard { Size = new Size(38, 38), Location = new Point(24, 22), Radius = 10, Fill = Theme.IndigoSoft, Stroke = Color.Transparent };
            var shield = Lbl("⛉", 13, Theme.Indigo, FontStyle.Bold, 0, 0, icon);
            shield.Location = new Point((38 - shield.PreferredWidth) / 2, (38 - shield.PreferredHeight) / 2);
            card.Controls.Add(icon);
            Lbl("Staff Access & Stewardship Roles", 12.5f, Theme.Text, FontStyle.Bold, 76, 20, card);
            Lbl("Control POS checkout permissions, book acquisition authority, and ledger access.", 8.8f, Theme.Muted, FontStyle.Regular, 76, 46, card);

            var invite = Btn("👤+  Invite New Staff Member", true, 250, 42);
            invite.Click += (_, _) => ShowInviteDialog();
            card.Controls.Add(invite);

            // column captions
            var band = new Panel { BackColor = Theme.HeaderBg };
            card.Controls.Add(band);
            string[] heads = { "USER", "ASSIGNED ROLE", "DEPARTMENT / SCOPE", "STATUS" };
            var headLbls = heads.Select(h => Lbl(h, 7.5f, Theme.Muted, FontStyle.Bold, 0, 12, band)).ToArray();
            var actionsLbl = Lbl("ACTIONS", 7.5f, Theme.Muted, FontStyle.Bold, 0, 12, band);

            var layout = new List<Action<int>>();
            for (int i = 0; i < Staff.Count; i++)
            {
                StaffMember m = Staff[i];
                int y = 132 + i * 64;

                var avatar = new CatalogCard { Size = new Size(36, 36), Radius = 18, Fill = Theme.IndigoSoft, Stroke = Color.Transparent, Location = new Point(24, y + 14) };
                var ini = Lbl(Initials(m.Name), 8.5f, Theme.Indigo, FontStyle.Bold, 0, 0, avatar);
                ini.Location = new Point((36 - ini.PreferredWidth) / 2, (36 - ini.PreferredHeight) / 2);
                card.Controls.Add(avatar);

                var name = Ellipsis(m.Name, 9, Theme.Text, FontStyle.Bold, 70, y + 12, card);
                var email = Ellipsis(m.Email, 8, Theme.Muted, FontStyle.Regular, 70, y + 33, card);
                var role = new Chip(m.Role, Theme.IndigoSoft, Theme.Indigo, 22) { Location = new Point(0, y + 21) };
                var scope = Ellipsis(m.Scope, 8.8f, Theme.Text, FontStyle.Regular, 0, y + 21, card);
                var status = m.Active ? new Chip("●  Active", Theme.GreenBg, Theme.Green, 22) : new Chip("●  Inactive", Theme.Soft, Theme.Muted, 22);
                status.Location = new Point(0, y + 21);
                var kebab = Lbl("⋮", 14, Theme.Muted, FontStyle.Bold, 0, y + 18, card);
                kebab.Cursor = Cursors.Hand;
                kebab.Click += (_, _) => ShowStaffMenu(m, kebab);
                card.Controls.Add(role);
                card.Controls.Add(status);

                if (i < Staff.Count - 1) AddRule(card, 24, () => y + 63);

                layout.Add(w =>
                {
                    int[] x = ColX(w);
                    avatar.Left = x[0];
                    name.Left = email.Left = x[0] + 46;
                    name.Width = email.Width = Math.Max(40, x[1] - x[0] - 56);
                    role.Left = x[1];
                    scope.Left = x[2];
                    scope.Width = Math.Max(40, x[3] - x[2] - 12);
                    status.Left = x[3];
                    kebab.Left = w - 24 - kebab.PreferredWidth - 8;
                });
            }

            card.Resize += (_, _) =>
            {
                int w = card.Width;
                int[] x = ColX(w);
                invite.Location = new Point(w - invite.Width - 24, 20);
                band.SetBounds(1, 96, w - 2, 36);
                for (int i = 0; i < headLbls.Length; i++) headLbls[i].Left = x[i] - 1;
                actionsLbl.Left = w - 24 - actionsLbl.PreferredWidth - 4;
                foreach (Action<int> a in layout) a(w);
            };
            return card;
        }

        void ShowStaffMenu(StaffMember m, Control anchor)
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Edit access", null, (_, _) => Soon("Editing access"));
            ToolStripItem toggle = menu.Items.Add(m.Active ? "Deactivate account" : "Reactivate account", null, (_, _) =>
            {
                m.Active = !m.Active;
                BeginInvoke(new Action(RenderBody));
            });
            ToolStripItem remove = menu.Items.Add("Remove from staff", null, (_, _) =>
            {
                if (MessageBox.Show("Remove " + m.Name + " from the staff list?", "Remove Staff Member",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                Staff.Remove(m);
                BeginInvoke(new Action(RenderBody));
            });
            if (m.Locked) { toggle.Enabled = false; remove.Enabled = false; }   // you can't lock yourself out
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        void ShowInviteDialog()
        {
            using (var dlg = new Form
            {
                Text = "Invite New Staff Member",
                ClientSize = new Size(440, 372),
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
                TextBox Field(string caption, int y)
                {
                    dlg.Controls.Add(Lbl(caption, 8, Theme.Muted, FontStyle.Bold, 24, y));
                    var t = new TextBox { Location = new Point(24, y + 20), Width = 392, Font = Theme.F(9.5f), BackColor = Theme.Card, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
                    dlg.Controls.Add(t);
                    return t;
                }

                dlg.Controls.Add(Lbl("Invite a Staff Member", 15, Theme.Text, FontStyle.Bold, 22, 16));
                TextBox name = Field("FULL NAME", 62);
                TextBox email = Field("EMAIL ADDRESS", 120);

                dlg.Controls.Add(Lbl("ASSIGNED ROLE", 8, Theme.Muted, FontStyle.Bold, 24, 178));
                var role = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(24, 198), Width = 392, Font = Theme.F(9.5f), FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Text };
                role.Items.AddRange(new object[] { "Administrator", "Head Librarian", "Ministry Lead", "Inventory Clerk", "Cashier" });
                role.SelectedIndex = 3;
                dlg.Controls.Add(role);

                TextBox scope = Field("DEPARTMENT / SCOPE", 236);
                scope.Text = "View & Checkout Clearance";

                var send = Btn("Send Invite", true, 150, 38);
                send.Location = new Point(266, 314);
                var cancel = Btn("Cancel", false, 90, 38);
                cancel.Location = new Point(168, 314);
                cancel.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(send);
                dlg.Controls.Add(cancel);
                dlg.AcceptButton = send;
                dlg.CancelButton = cancel;

                send.Click += (_, _) =>
                {
                    if (name.Text.Trim() == "" || email.Text.Trim() == "" || !email.Text.Contains("@"))
                    {
                        MessageBox.Show("Please enter the staff member's name and a valid email address.", "Missing Information",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    Staff.Add(new StaffMember { Name = name.Text.Trim(), Email = email.Text.Trim(), Role = role.Text, Scope = scope.Text.Trim() == "" ? "View & Checkout Clearance" : scope.Text.Trim() });
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                };

                if (dlg.ShowDialog(this) == DialogResult.OK)
                    BeginInvoke(new Action(RenderBody));
            }
        }

        // ================= Account / Notifications tabs =================
        Control BuildPrefsCard(string title, string subtitle, string[][] rows)
        {
            var card = new CatalogCard();
            Lbl(title, 12.5f, Theme.Text, FontStyle.Bold, 28, 24, card);
            Lbl(subtitle, 9, Theme.Muted, FontStyle.Regular, 28, 52, card);
            AddRule(card, 28, () => 88);

            var switches = new List<ToggleSwitch>();
            for (int i = 0; i < rows.Length; i++)
            {
                int y = 104 + i * 76;
                string key = rows[i][0];
                Lbl(rows[i][1], 10, Theme.Text, FontStyle.Bold, 28, y, card);
                Lbl(rows[i][2], 8.8f, Theme.Muted, FontStyle.Regular, 28, y + 24, card);

                var sw = new ToggleSwitch { Checked = Prefs[key], Location = new Point(0, y + 8) };
                sw.CheckedChanged += (_, _) => Prefs[key] = sw.Checked;
                card.Controls.Add(sw);
                switches.Add(sw);

                if (i < rows.Length - 1)
                    AddRule(card, 28, () => y + 62);
            }

            card.Resize += (_, _) =>
            {
                foreach (ToggleSwitch s in switches) s.Left = card.Width - s.Width - 28;
            };
            return card;
        }

        // ================= Appearance tab =================
        Control BuildAppearanceCard()
        {
            var card = new CatalogCard();
            Lbl("Theme", 12.5f, Theme.Text, FontStyle.Bold, 28, 24, card);
            Lbl("Choose how GospelLink looks. The change applies to the whole app right away.", 9, Theme.Muted, FontStyle.Regular, 28, 52, card);
            AddRule(card, 28, () => 88);

            card.Controls.Add(ThemeTile(false, 28));
            card.Controls.Add(ThemeTile(true, 28 + 236));

            AddRule(card, 28, () => 262);
            Lbl("Compact tables", 10, Theme.Text, FontStyle.Bold, 28, 280, card);
            Lbl("Show more rows per screen in lists and tables.", 8.8f, Theme.Muted, FontStyle.Regular, 28, 304, card);
            var sw = new ToggleSwitch { Checked = Prefs["compact"] };
            sw.CheckedChanged += (_, _) => Prefs["compact"] = sw.Checked;
            card.Controls.Add(sw);

            card.Resize += (_, _) => sw.Location = new Point(card.Width - sw.Width - 28, 286);
            return card;
        }

        Control ThemeTile(bool dark, int x)
        {
            bool active = Theme.Dark == dark;
            var tile = new CatalogCard { Size = new Size(220, 150), Location = new Point(x, 104), Radius = 12, Cursor = Cursors.Hand };
            tile.Stroke = active ? Theme.Indigo : Theme.Border;

            // mini preview of the theme
            var preview = new CatalogCard
            {
                Size = new Size(196, 80),
                Location = new Point(12, 12),
                Radius = 8,
                Cursor = Cursors.Hand,
                Fill = dark ? Color.FromArgb(25, 27, 43) : Color.FromArgb(244, 246, 251),
                Stroke = dark ? Color.FromArgb(58, 62, 83) : Color.FromArgb(228, 231, 240)
            };
            var side = new CatalogCard { Size = new Size(40, 80), Location = new Point(0, 0), Radius = 8, Fill = Color.FromArgb(24, 25, 52), Stroke = Color.Transparent, Cursor = Cursors.Hand };
            var card1 = new CatalogCard { Size = new Size(70, 26), Location = new Point(52, 12), Radius = 5, Fill = dark ? Color.FromArgb(36, 39, 58) : Color.White, Stroke = Color.Transparent, Cursor = Cursors.Hand };
            var card2 = new CatalogCard { Size = new Size(134, 20), Location = new Point(52, 46), Radius = 5, Fill = dark ? Color.FromArgb(36, 39, 58) : Color.White, Stroke = Color.Transparent, Cursor = Cursors.Hand };
            preview.Controls.Add(side);
            preview.Controls.Add(card1);
            preview.Controls.Add(card2);
            tile.Controls.Add(preview);

            var name = Lbl(dark ? "Dark" : "Light", 10, Theme.Text, FontStyle.Bold, 16, 108, tile);
            if (active) Lbl("✔  In use", 8.5f, Theme.Green, FontStyle.Bold, 16 + name.PreferredWidth + 10, 111, tile);

            EventHandler pick = (_, _) => BeginInvoke(new Action(() =>
            {
                Action<bool> handler = ThemeChosen;
                if (handler != null) handler(dark);   // DashboardForm applies it to the whole app
                else ApplyTheme(dark);
            }));
            foreach (Control c in new Control[] { tile, preview, side, card1, card2, name }) c.Click += pick;
            return tile;
        }
    }

    /// <summary>Round avatar: shows the profile photo, or the initials when there is none.</summary>
    class CirclePhoto : Control
    {
        public Image Photo;
        public string Initials = "";

        public CirclePhoto()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            var inner = new Rectangle(3, 3, Width - 7, Height - 7);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(inner);
                using (var br = new SolidBrush(Theme.IndigoSoft)) g.FillPath(br, path);

                if (Photo != null)
                {
                    g.SetClip(path);
                    g.DrawImage(Photo, inner);
                    g.ResetClip();
                }
            }

            if (Photo == null)
                TextRenderer.DrawText(g, Initials, Theme.F(20, FontStyle.Bold), inner, Theme.Indigo,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            using (var ring = new Pen(SettingsForm.Edge, 2.5f))
                g.DrawEllipse(ring, 1, 1, Width - 4, Height - 4);
        }
    }

    /// <summary>Simple on/off switch.</summary>
    class ToggleSwitch : Control
    {
        bool _on;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _on; }
            set
            {
                if (_on == value) return;
                _on = value;
                Invalidate();
                EventHandler h = CheckedChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent;
            Size = new Size(46, 26);
            Cursor = Cursors.Hand;
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var track = new Rectangle(0, 1, Width - 1, Height - 3);
            using (var path = CatalogCard.Round(track, track.Height / 2))
            using (var br = new SolidBrush(_on ? Theme.Indigo : (Theme.Dark ? Color.FromArgb(70, 76, 105) : Color.FromArgb(203, 208, 222))))
                g.FillPath(br, path);

            int d = track.Height - 6;
            int x = _on ? track.Right - d - 3 : track.Left + 3;
            using (var knob = new SolidBrush(Color.White))
                g.FillEllipse(knob, x, track.Top + 3, d, d);
        }
    }
}