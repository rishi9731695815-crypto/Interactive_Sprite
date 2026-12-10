using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Windows.Forms;

internal sealed class PetCard : Form
{
    private static readonly Size CardSize = new Size(416, 698);
    private static readonly Color Surface = Color.FromArgb(249, 248, 252);
    private static readonly Color Ink = Color.FromArgb(32, 26, 44);
    private SpriteAtlas profile;
    private readonly Lazy<SpriteAtlas> chasePartner;
    internal PetKind ProfileKind { get { return profile.Kind; } }
    private readonly Bitmap header = new Bitmap(392, 220);
    private readonly PictureBox banner = new PictureBox();
    private readonly Panel grid = new Panel();
    private readonly Panel searchPanel = new Panel();
    private readonly TextBox search = new TextBox();
    private readonly System.Windows.Forms.Timer searchDelay = new System.Windows.Forms.Timer();
    private Label emptyResult;
    private readonly FlowLayoutPanel settings = new FlowLayoutPanel();
    private readonly RoundedButton gear;
    private readonly Button pauseButton, chaseButton;
    private readonly Dictionary<PetKind, Button> petButtons = new Dictionary<PetKind, Button>();
    private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer();
    private readonly Font bodyFont = new Font("Segoe UI Semibold", 10);
    private readonly string folder;
    private readonly string[] names = { "GitHub", "YouTube", "WhatsApp" };
    private readonly string[] links = { "https://github.com/", "https://www.youtube.com/", "https://web.whatsapp.com/" };
    private readonly List<KeyValuePair<string, string>> custom = new List<KeyValuePair<string, string>>();
    private readonly List<ShortcutTile> tiles = new List<ShortcutTile>();
    private Button addButton, editButton;
    private readonly Font gearFont = new Font("Segoe MDL2 Assets", 19, GraphicsUnit.Pixel);
    private readonly ToolTip gearTip = new ToolTip();
    internal bool Editing { get; private set; }

    internal PetCard(SpriteAtlas atlas, Lazy<SpriteAtlas> chasePartner, string profileFolder, Action<PetKind> selectPet, Func<bool> togglePause, Func<bool> toggleChase, Action nap, Action quit)
    {
        this.chasePartner = chasePartner;
        folder = profileFolder;
        profile = atlas;
        ClientSize = CardSize;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        AccessibleName = "Desktop Pet card";
        BackColor = Surface;
        ForeColor = Ink;
        Font = bodyFont;

        banner.Image = header;
        banner.Location = new Point(12, 10);
        banner.Size = header.Size;
        Controls.Add(banner);
        gear = MakeButton("\uE713", new Size(43, 43), delegate { ShowSettings(!settings.Visible); });
        gear.AccessibleName = "Pet settings";
        gear.Location = new Point(12, 12);
        gear.IconOnly = true;
        gear.ForeColor = Color.FromArgb(66, 32, 126);
        gear.TextAlign = ContentAlignment.MiddleCenter;
        gear.Font = gearFont;
        gear.Padding = Padding.Empty;
        gear.AutoEllipsis = false;
        gearTip.SetToolTip(gear, "Pet settings");
        banner.Controls.Add(gear);
        gear.BringToFront();

        ConfigureSearch();
        grid.Location = new Point(14, 275);
        grid.Size = new Size(388, CardSize.Height - 287);
        grid.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        grid.Resize += delegate { LayoutGrid(); };
        grid.AutoScroll = true;
        banner.MouseWheel += OnGridMouseWheel;
        ConfigurePanel(settings);
        Controls.Add(grid);
        Controls.Add(settings);
        settings.Controls.Add(Heading("Choose a pet"));
        foreach (PetKind kind in Enum.GetValues(typeof(PetKind)))
        {
            if (kind == PetKind.ChaseChaser) continue;
            PetKind choice = kind;
            Button option = MakeButton(SpriteAtlas.DisplayName(choice), new Size(174, 40),
                delegate { selectPet(choice); });
            petButtons.Add(choice, option);
            settings.Controls.Add(option);
        }
        settings.Controls.Add(Heading("Pet controls"));
        SetProfile(atlas);
        pauseButton = MakeButton("Pause pet", new Size(360, 43), delegate { SetPauseLabel(togglePause()); });
        chaseButton = MakeButton("Cursor chase", new Size(360, 43), delegate { SetChaseLabel(toggleChase()); });
        settings.Controls.Add(pauseButton);
        settings.Controls.Add(chaseButton);
        settings.Controls.Add(MakeButton("Nap on taskbar", new Size(360, 43), nap));
        settings.Controls.Add(MakeButton("Close Desktop Pet", new Size(360, 43), quit));
        LoadLinks();
        RebuildGrid();
        ShowSettings(false);

        clock.Interval = 1000;
        clock.Tick += delegate { RefreshClock(); };
        VisibleChanged += delegate { if (Visible) clock.Start(); else clock.Stop(); };
    }

    private void ConfigureSearch()
    {
        searchPanel.Bounds = new Rectangle(20, 230, 376, 36);
        searchPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        searchPanel.BackColor = Surface;
        searchPanel.Paint += delegate(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var bounds = new Rectangle(1, 1, searchPanel.Width - 3, searchPanel.Height - 3);
            using (var outline = PetCardArt.RoundedOutline(bounds, 10))
            using (var line = new Pen(search.Focused ? Color.FromArgb(142, 88, 205) : Color.FromArgb(222, 211, 236)))
            using (var loupe = new Pen(Color.FromArgb(104, 81, 134), 1.5f))
            {
                e.Graphics.FillPath(Brushes.White, outline);
                e.Graphics.DrawPath(line, outline);
                e.Graphics.DrawEllipse(loupe, 12, 11, 9, 9);
                e.Graphics.DrawLine(loupe, 20, 19, 24, 23);
            }
        };

        search.AccessibleName = "Search shortcuts";
        search.Font = new Font("Segoe UI", 10);
        search.BorderStyle = BorderStyle.None;
        search.BackColor = Color.White;
        search.ForeColor = Ink;
        search.MaxLength = 256;
        search.Location = new Point(32, (searchPanel.Height - search.PreferredHeight) / 2);
        search.Width = searchPanel.Width - 72;
        search.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        search.HandleCreated += delegate
        {
            Native.SendMessage(search.Handle, 0x1501, new IntPtr(1), "Search shortcuts");
        };
        search.GotFocus += delegate { searchPanel.Invalidate(); };
        search.LostFocus += delegate { searchPanel.Invalidate(); };
        searchPanel.Click += delegate { search.Focus(); };

        var clear = MakeButton("×", new Size(28, 27), delegate { search.Clear(); search.Focus(); });
        clear.TextAlign = ContentAlignment.MiddleCenter;
        clear.Padding = Padding.Empty;
        clear.AccessibleName = "Clear search";
        clear.Location = new Point(searchPanel.Width - 34, 4);
        clear.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        clear.Visible = false;
        searchPanel.Controls.Add(search);
        searchPanel.Controls.Add(clear);
        Controls.Add(searchPanel);

        searchDelay.Interval = 160;
        searchDelay.Tick += delegate
        {
            searchDelay.Stop();
            RebuildGrid(true, false);
        };
        search.TextChanged += delegate
        {
            clear.Visible = search.TextLength > 0;
            searchDelay.Stop();
            searchDelay.Start();
        };
    }

    private static void ConfigurePanel(FlowLayoutPanel panel)
    {
        panel.Location = new Point(14, 233);
        panel.Size = new Size(388, CardSize.Height - 245);
        panel.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        panel.FlowDirection = FlowDirection.LeftToRight;
        panel.AutoScroll = true;
        panel.WrapContents = true;
        panel.BackColor = Surface;
    }

    private Label Heading(string text)
    {
        return new Label { Text = text, Size = new Size(360, 26), TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(4, 0, 0, 0), Font = bodyFont };
    }

    private RoundedButton MakeButton(string text, Size size, Action action)
    {
        var button = new RoundedButton
        {
            Text = text, Size = size, Padding = new Padding(11, 0, 11, 0),
            Margin = new Padding(3, 3, 5, 5), TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Ink, Font = bodyFont
        };
        button.Click += delegate { action(); };
        return button;
    }

    private void ShowSettings(bool show)
    {
        grid.Visible = !show;
        searchPanel.Visible = !show;
        settings.Visible = show;
        gear.AccessibleName = show ? "Back to shortcuts" : "Pet settings";
        gear.Text = show ? "\uE72B" : "\uE713";
        gearTip.SetToolTip(gear, gear.AccessibleName);
    }

    private void SetPauseLabel(bool paused) { pauseButton.Text = paused ? "Resume pet" : "Pause pet"; }

    private void SetChaseLabel(bool enabled) { chaseButton.Text = enabled ? "Cursor chase · On" : "Cursor chase · Off"; }

    internal void SetProfile(SpriteAtlas atlas)
    {
        profile = atlas;
        foreach (var option in petButtons)
        {
            string name = SpriteAtlas.DisplayName(option.Key);
            option.Value.Text = option.Key == atlas.Kind ? "✓  " + name : name;
        }
        RefreshClock();
    }

    private void RefreshClock()
    {
        DateTime now = DateTime.Now;
        banner.AccessibleName = profile.Name + " · " + now.ToString("f");
        PetCardArt.DrawHeader(header, profile, profile.Kind == PetKind.ChaseRunner ? chasePartner.Value : null, now);
        banner.Invalidate();
    }

    internal void ShowAt(Point anchor, Rectangle work, bool paused, bool chase)
    {
        ClientSize = new Size(CardSize.Width, Math.Min(CardSize.Height, work.Height));
        Location = new Point(Math.Max(work.Left, Math.Min(anchor.X, work.Right - Width)),
            Math.Max(work.Top, Math.Min(anchor.Y, work.Bottom - Height)));
        using (var outline = PetCardArt.RoundedOutline(new Rectangle(Point.Empty, ClientSize), 22))
        {
            Region oldRegion = Region;
            Region = new Region(outline);
            if (oldRegion != null) oldRegion.Dispose();
        }
        SetPauseLabel(paused);
        SetChaseLabel(chase);
        RefreshClock();
        Show();
        ShowSettings(false);
        grid.Focus();
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Hide();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    private string BuiltinFile { get { return Path.Combine(folder, "links.txt"); } }
    private string CustomFile { get { return Path.Combine(folder, "extra-links.txt"); } }

    private static bool IsWebLink(string value)
    {
        Uri uri;
        return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Host.Length > 0 &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
    }

    private void LoadLinks()
    {
        try
        {
            if (File.Exists(BuiltinFile))
            {
                string[] saved = File.ReadAllLines(BuiltinFile);
                for (int i = 0; i < Math.Min(saved.Length, links.Length); i++)
                {
                    if (saved[i].Length == 0) links[i] = null;
                    else if (IsWebLink(saved[i])) links[i] = saved[i];
                }
            }
            if (File.Exists(CustomFile))
                foreach (string row in File.ReadLines(CustomFile))
                {
                    string[] parts = row.Split(new[] { '\t' }, 2);
                    if (parts.Length == 2 && parts[0].Length > 0 && IsWebLink(parts[1]))
                        custom.Add(new KeyValuePair<string, string>(parts[0], parts[1]));
                }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void OnGridMouseWheel(object sender, MouseEventArgs e)
    {
        if (!grid.Visible || !grid.VerticalScroll.Visible || e.Delta == 0) return;
        var wheel = e as HandledMouseEventArgs;
        if (wheel != null)
        {
            if (wheel.Handled) return;
            wheel.Handled = true;
        }
        int top = Math.Max(0, -grid.AutoScrollPosition.Y - e.Delta / 2);
        grid.AutoScrollPosition = new Point(0, top);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        OnGridMouseWheel(this, e);
        base.OnMouseWheel(e);
    }

    private void RebuildGrid(bool fetchIcons = true, bool preserveScroll = true)
    {
        int scrollTop = preserveScroll ? -grid.AutoScrollPosition.Y : 0;
        grid.SuspendLayout();
        while (grid.Controls.Count > 0) grid.Controls[0].Dispose();
        grid.AutoScrollPosition = Point.Empty;
        tiles.Clear();
        emptyResult = null;
        string query = search.Text.Trim();
        for (int i = 0; i < names.Length; i++)
            if (links[i] != null && MatchesShortcut(query, names[i], links[i]))
                AddTile(names[i], links[i], PetCardArt.LinkLogo(i), false);
        foreach (var link in custom)
        {
            if (!MatchesShortcut(query, link.Key, link.Value)) continue;
            Bitmap brand = WebsiteIcons.BundledIcon(link.Value);
            AddTile(link.Key, link.Value, brand ?? MakeGlobe(), brand == null && fetchIcons);
        }

        if (tiles.Count == 0)
        {
            emptyResult = Heading(query.Length == 0 ? "No shortcuts yet" : "No matching shortcuts");
            emptyResult.TextAlign = ContentAlignment.MiddleCenter;
            grid.Controls.Add(emptyResult);
        }

        addButton = MakeButton("+  Add webpage", new Size(174, 38), delegate { EditWebpage(true); });
        editButton = MakeButton("Edit webpages", new Size(174, 38), delegate { EditWebpage(false); });
        editButton.Enabled = ActiveShortcutIndices().Count > 0;
        addButton.TextAlign = ContentAlignment.MiddleCenter;
        editButton.TextAlign = ContentAlignment.MiddleCenter;
        grid.Controls.AddRange(new Control[] { addButton, editButton });
        LayoutGrid();
        grid.ResumeLayout(true);
        grid.AutoScrollPosition = new Point(0, scrollTop);
    }

    private static bool MatchesShortcut(string query, string name, string address)
    {
        return query.Length == 0 || name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
            address.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void LayoutGrid()
    {
        if (editButton == null || editButton.IsDisposed) return;
        const int gap = 12;
        int contentWidth = grid.Width - SystemInformation.VerticalScrollBarWidth;
        int side = (contentWidth - 2 * gap) / 2;
        int left = (grid.ClientSize.Width - side * 2 - gap) / 2;
        int offset = grid.AutoScrollPosition.Y;
        for (int i = 0; i < tiles.Count; i++)
            tiles[i].SetBounds(left + (i % 2) * (side + gap), offset + (i / 2) * (side + gap), side, side);

        int footer = ((tiles.Count + 1) / 2) * (side + gap);
        if (emptyResult != null)
        {
            emptyResult.SetBounds(left, offset, side * 2 + gap, 40);
            footer = 46;
        }
        addButton.SetBounds(left, footer + offset, side, 36);
        editButton.SetBounds(left + side + gap, footer + offset, side, 36);
        grid.AutoScrollMinSize = new Size(0, footer + 45);
    }
    private void AddTile(string name, string url, Bitmap icon, bool useFavicon)
    {
        var tile = new ShortcutTile(name, icon, bodyFont);
        tile.Click += delegate
        {
            try
            {
                Hide();
                using (var process = System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })) { }
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                MessageBox.Show(error.Message, "Could not open link");
            }
        };
        tile.MouseWheel += OnGridMouseWheel;
        if (useFavicon) tile.HandleCreated += async delegate
        {
            Bitmap siteIcon = await System.Threading.Tasks.Task.Run(() => WebsiteIcons.Fetch(url, Path.Combine(folder, "website-icons")));
            if (siteIcon == null) return;
            if (tile.IsDisposed) { siteIcon.Dispose(); return; }
            tile.ReplaceIcon(siteIcon);
        };
        tiles.Add(tile);
        grid.Controls.Add(tile);
    }
    private static Bitmap MakeGlobe()
    {
        var icon = new Bitmap(96, 96);
        using (Graphics graphics = Graphics.FromImage(icon))
        using (var background = new SolidBrush(Color.FromArgb(236, 226, 251)))
        using (var ink = new Pen(Color.FromArgb(106, 71, 161), 3))
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.FillEllipse(background, 1, 1, 94, 94);
            graphics.DrawEllipse(ink, 23, 23, 50, 50);
            graphics.DrawEllipse(ink, 36, 23, 24, 50);
            graphics.DrawLine(ink, 24, 48, 72, 48);
        }
        return icon;
    }
    private List<int> ActiveShortcutIndices()
    {
        var active = new List<int>();
        for (int i = 0; i < links.Length; i++)
            if (links[i] != null) active.Add(i);
        for (int i = 0; i < custom.Count; i++) active.Add(names.Length + i);
        return active;
    }

    private void EditWebpage(bool adding)
    {
        List<int> active = ActiveShortcutIndices();
        if (!adding && active.Count == 0) return;
        Editing = true;
        try
        {
            using (var dialog = new WebpageEditor(adding, bodyFont))
            {
                ComboBox picker = dialog.Picker;
                TextBox name = dialog.NameField;
                TextBox url = dialog.AddressField;
                Button save = dialog.SaveButton;
                if (adding) picker.Visible = false;
                else
                {
                    foreach (int index in active)
                        picker.Items.Add(index < names.Length ? names[index] : custom[index - names.Length].Key);
                    picker.SelectedIndexChanged += delegate
                    {
                        int index = active[picker.SelectedIndex];
                        name.ReadOnly = index < names.Length;

                        name.Text = name.ReadOnly ? names[index] : custom[index - names.Length].Key;
                        url.Text = name.ReadOnly ? links[index] : custom[index - names.Length].Value;
                    };
                    picker.SelectedIndex = 0;
                }

                dialog.DeleteButton.Click += delegate
                {
                    if (adding || picker.SelectedIndex < 0) return;
                    int index = active[picker.SelectedIndex];
                    string title = index < names.Length ? names[index] : custom[index - names.Length].Key;
                    var confirmed = MessageBox.Show(dialog, "Delete the shortcut for " + title + "?",
                        "Delete shortcut", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                    if (confirmed != DialogResult.Yes) return;

                    try
                    {
                        if (index < names.Length)
                        {
                            var updated = (string[])links.Clone();
                            updated[index] = null;
                            SaveBuiltinLinks(updated);
                        }
                        else
                        {
                            var updated = new List<KeyValuePair<string, string>>(custom);
                            updated.RemoveAt(index - names.Length);
                            SaveCustomLinks(updated);
                        }
                        dialog.DialogResult = DialogResult.OK;
                    }
                    catch (IOException error) { MessageBox.Show(dialog, error.Message, "Could not delete shortcut"); }
                    catch (UnauthorizedAccessException error) { MessageBox.Show(dialog, error.Message, "Could not delete shortcut"); }
                };

                save.Click += delegate
                {
                    string title = name.Text.Trim();
                    string address = url.Text.Trim();
                    if (title.Length == 0 || title.IndexOfAny(new[] { '\t', '\r', '\n' }) >= 0 || !IsWebLink(address))
                    {
                        MessageBox.Show(dialog, "Enter a name and an https:// or http:// address.", "Check webpage");
                        return;
                    }
                    try
                    {
                        Directory.CreateDirectory(folder);
                        int index = adding ? -1 : active[picker.SelectedIndex];
                        if (!adding && index < names.Length)
                        {
                            var updated = (string[])links.Clone();
                            updated[index] = address;
                            SaveBuiltinLinks(updated);
                        }
                        else
                        {
                            var updated = new List<KeyValuePair<string, string>>(custom);
                            var entry = new KeyValuePair<string, string>(title, address);
                            if (adding) updated.Add(entry);
                            else updated[index - names.Length] = entry;
                            SaveCustomLinks(updated);
                        }
                        dialog.DialogResult = DialogResult.OK;
                    }
                    catch (IOException error) { MessageBox.Show(dialog, error.Message, "Could not save webpage"); }
                    catch (UnauthorizedAccessException error) { MessageBox.Show(dialog, error.Message, "Could not save webpage"); }
                };

                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    if (adding)
                    {
                        search.Clear();
                        searchDelay.Stop();
                    }
                    RebuildGrid();
                    if (adding) grid.ScrollControlIntoView(addButton);
                }
            }
        }
        finally { Editing = false; }
    }

    private void SaveBuiltinLinks(string[] updated)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllLines(BuiltinFile, updated);
        Array.Copy(updated, links, links.Length);
    }

    private void SaveCustomLinks(List<KeyValuePair<string, string>> updated)
    {
        File.WriteAllLines(CustomFile, updated.ConvertAll(value => value.Key + "\t" + value.Value));
        custom.Clear();
        custom.AddRange(updated);
    }

    internal bool CheckLayout()
    {
        for (int i = 0; i < 12; i++)
            custom.Add(new KeyValuePair<string, string>("Sample " + i, "https://example.com/"));
        RebuildGrid(false);
        bool aligned = tiles.Count >= 12 && tiles.TrueForAll(tile => tile.Width == tile.Height && tile.HasIcon) &&
            tiles[0].Top == tiles[1].Top && tiles[2].Top == tiles[3].Top &&
            tiles[0].Left == tiles[2].Left && tiles[1].Left == tiles[3].Left &&
            tiles[0].Right < tiles[1].Left && tiles[0].Bottom < tiles[2].Top;
        bool footerCentered = addButton.TextAlign == ContentAlignment.MiddleCenter &&
            editButton.TextAlign == ContentAlignment.MiddleCenter &&
            Math.Abs(addButton.Left + editButton.Right - grid.ClientSize.Width) <= 1;
        string originalGitHub = links[0];
        links[0] = null;
        bool removedDefault = !ActiveShortcutIndices().Contains(0);
        RebuildGrid(false);
        removedDefault = removedDefault && !tiles.Exists(tile => tile.AccessibleName == names[0]);
        links[0] = originalGitHub;
        RebuildGrid(false);
        var discovered = WebsiteIcons.FindIcons(
            "<link href='/tiny.ico' rel='shortcut icon'><link sizes='180x180' href='//cdn.example.com/touch.png' rel='apple-touch-icon'>",
            new Uri("https://example.com/subfolder/"));
        bool logosWork = discovered.Count == 2 &&
            discovered[0].AbsoluteUri == "https://cdn.example.com/touch.png" &&
            discovered[1].AbsoluteUri == "https://example.com/tiny.ico";
        using (Bitmap gmail = WebsiteIcons.BundledIcon("https://mail.google.com/mail/"))
        using (Bitmap supercell = WebsiteIcons.BundledIcon("https://supercell.com/en/"))
        using (Bitmap drive = WebsiteIcons.BundledIcon("https://drive.google.com/drive/"))
            logosWork = logosWork && gmail != null && gmail.Width >= 96 && supercell != null && drive != null && drive.Width >= 96;
        search.Text = "sAmPlE 11";
        searchDelay.Stop();
        RebuildGrid(false, false);
        bool findsName = tiles.Count == 1 && tiles[0].AccessibleName == "Sample 11";
        search.Text = "example.com";
        searchDelay.Stop();
        RebuildGrid(false, false);
        bool findsAddress = tiles.Count >= 12;
        search.Text = "does-not-match-any-shortcut-1977";
        searchDelay.Stop();
        RebuildGrid(false, false);
        bool handlesEmptyResult = tiles.Count == 0 && emptyResult != null && editButton.Enabled;
        search.Clear();
        searchDelay.Stop();
        RebuildGrid(false, false);
        bool clockDrawn = header.GetPixel(header.Width - 69, 133).A == 255;
        gear.PerformClick();
        bool gearOpensSettings = settings.Visible && !grid.Visible && pauseButton.Visible && chaseButton.Visible;
        gear.PerformClick();
        int before = grid.AutoScrollPosition.Y;
        OnGridMouseWheel(grid, new HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, -120));
        bool wheelScrolls = grid.AutoScrollPosition.Y < before;
        grid.ScrollControlIntoView(addButton);
        bool reachesFooter = grid.VerticalScroll.Visible && editButton.Bottom <= grid.ClientSize.Height &&
            tiles[tiles.Count - 1].AccessibleName == "Sample 11";
        using (var add = new WebpageEditor(true, bodyFont))
        using (var edit = new WebpageEditor(false, bodyFont))
        using (var button = new Bitmap(addButton.Width, addButton.Height))
        {
            addButton.DrawToBitmap(button, new Rectangle(Point.Empty, button.Size));
            bool smoothCorner = button.GetPixel(0, 0).ToArgb() == Surface.ToArgb();
            return findsName && findsAddress && handlesEmptyResult && removedDefault && logosWork && aligned && footerCentered && wheelScrolls && reachesFooter && clockDrawn && gearOpensSettings &&
                add.FieldsFit() && edit.FieldsFit() && smoothCorner;
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            clock.Dispose();
            searchDelay.Dispose();
            search.Font.Dispose();
            header.Dispose();
            gearTip.Dispose();
            gearFont.Dispose();
            bodyFont.Dispose();
        }
        base.Dispose(disposing);
    }
}



internal sealed class ShortcutTile : Button
{
    private Bitmap icon;
    private bool hovering;
    internal bool HasIcon { get { return icon != null; } }

    internal ShortcutTile(string name, Bitmap icon, Font font)
    {
        this.icon = icon;
        AccessibleName = name;
        Text = name;
        Font = font;
        ForeColor = Color.FromArgb(32, 26, 44);
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
    }

    internal void ReplaceIcon(Bitmap replacement)
    {
        icon.Dispose();
        icon = replacement;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hovering = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hovering = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        graphics.Clear(Parent == null ? Color.FromArgb(249, 248, 252) : Parent.BackColor);
        var face = new Rectangle(2, 1, Width - 4, Height - 6);
        var shade = face;
        shade.Offset(0, 3);
        using (var shadow = PetCardArt.RoundedOutline(shade, 14))
        using (var shadowInk = new SolidBrush(Color.FromArgb(226, 218, 239)))
            graphics.FillPath(shadowInk, shadow);
        using (var outline = PetCardArt.RoundedOutline(face, 14))
        using (var fill = new System.Drawing.Drawing2D.LinearGradientBrush(face, Color.White,
            hovering ? Color.FromArgb(238, 230, 251) : Color.FromArgb(247, 243, 251), 90f))
        using (var border = new Pen(Focused ? Color.FromArgb(122, 72, 204) : Color.FromArgb(221, 213, 234), Focused ? 2 : 1))
        {
            graphics.FillPath(fill, outline);
            graphics.DrawPath(border, outline);
        }
        if (icon != null)
        {
            int size = Math.Max(20, Math.Min(Width - 32, Height - 57));
            int longest = Math.Max(icon.Width, icon.Height);
            double scale = Math.Min((double)size / longest, longest < 64 ? 1.6 : 1.25);
            int width = Math.Max(1, (int)Math.Round(icon.Width * scale));
            int height = Math.Max(1, (int)Math.Round(icon.Height * scale));
            graphics.DrawImage(icon, new Rectangle((Width - width) / 2, (Height - 30 - height) / 2, width, height));
        }
        TextRenderer.DrawText(graphics, Text, Font, new Rectangle(8, Height - 34, Width - 16, 24),
            ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && icon != null) { icon.Dispose(); icon = null; }
        base.Dispose(disposing);
    }
}




internal sealed class RoundedButton : Button
{
    private bool hovered;

    internal bool IconOnly { get; set; }

    internal RoundedButton()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat;
        BackColor = Color.Transparent;
        UseVisualStyleBackColor = false;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Color background = Parent == null ? Color.FromArgb(249, 248, 252) : Parent.BackColor;
        if (background.A == 0) background = Color.FromArgb(249, 248, 252);
        e.Graphics.Clear(background);
        var picture = Parent as PictureBox;
        if (picture != null && picture.Image != null)
            e.Graphics.DrawImage(picture.Image, ClientRectangle, Bounds, GraphicsUnit.Pixel);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        OnPaintBackground(e);
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var face = new Rectangle(2, 2, Width - 4, Height - 5);
        var depth = face;
        depth.Offset(0, 2);
        int radius = Math.Min(11, face.Height / 2);
        if (!IconOnly)
        {
            using (var shadow = PetCardArt.RoundedOutline(depth, radius))
            using (var shadowInk = new SolidBrush(Color.FromArgb(46, 97, 60, 141)))
                graphics.FillPath(shadowInk, shadow);
        }
        using (var outline = PetCardArt.RoundedOutline(face, radius))
        using (var fill = new System.Drawing.Drawing2D.LinearGradientBrush(face, Color.White,
            hovered ? Color.FromArgb(235, 224, 252) : Color.FromArgb(250, 247, 254), 90f))
        using (var border = new Pen(Focused ? Color.FromArgb(143, 104, 204) : Color.FromArgb(218, 205, 237)))
        {
            graphics.FillPath(fill, outline);
            graphics.DrawPath(border, outline);
        }

        var content = new Rectangle(Padding.Left + 2, 1, Width - Padding.Horizontal - 4, Height - 3);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis | (TextAlign == ContentAlignment.MiddleCenter ?
                TextFormatFlags.HorizontalCenter : TextFormatFlags.Left);
        if (IconOnly) flags |= TextFormatFlags.NoPadding;
        TextRenderer.DrawText(graphics, Text, Font, content,
            Enabled ? ForeColor : SystemColors.GrayText, flags);
    }
}

internal sealed class WebpageEditor : Form
{
    private static readonly Color Background = Color.FromArgb(249, 248, 252);
    private static readonly Color Ink = Color.FromArgb(32, 26, 44);
    private readonly Font titleFont = new Font("Segoe UI Semibold", 17);
    private readonly List<Label> captions = new List<Label>();
    internal readonly ComboBox Picker;
    internal readonly TextBox NameField, AddressField;
    internal readonly RoundedButton SaveButton, DeleteButton;

    internal WebpageEditor(bool adding, Font font)
    {
        Text = adding ? "Add webpage" : "Edit webpages";
        Font = font;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(372, adding ? 241 : 310);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = Background;
        ForeColor = Ink;

        var title = new Label
        {
            Text = Text, Font = titleFont, ForeColor = Ink, TextAlign = ContentAlignment.MiddleLeft,
            Bounds = new Rectangle(20, 13, 331, 40)
        };
        Controls.Add(title);

        int top = 61;
        Picker = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Choose a webpage",
            Visible = !adding, Bounds = new Rectangle(22, top + 22, 328, 31)
        };
        if (!adding)
        {
            AddCaption("Webpage", top);
            Controls.Add(Picker);
            top += 69;
        }
        NameField = AddField("Name", top, 48);
        AddressField = AddField("Web address", top + 63, 2048);
        SaveButton = MakeAction("Save", 257, ClientSize.Height - 51);
        SaveButton.ForeColor = Color.FromArgb(89, 42, 155);
        var cancel = MakeAction("Cancel", 156, ClientSize.Height - 51);
        cancel.DialogResult = DialogResult.Cancel;
        DeleteButton = MakeAction("Delete", 22, ClientSize.Height - 51);
        DeleteButton.ForeColor = Color.FromArgb(158, 48, 57);
        DeleteButton.Visible = !adding;
        AcceptButton = SaveButton;
        CancelButton = cancel;
        ActiveControl = adding ? (Control)NameField : Picker;

        using (var rounded = PetCardArt.RoundedOutline(new Rectangle(Point.Empty, ClientSize), 20))
            Region = new Region(rounded);
    }

    private void AddCaption(string text, int top)
    {
        var label = new Label { Text = text, ForeColor = Ink, TextAlign = ContentAlignment.MiddleLeft,
            Bounds = new Rectangle(22, top, 328, 22) };
        captions.Add(label);
        Controls.Add(label);
    }

    private TextBox AddField(string label, int top, int maxLength)
    {
        AddCaption(label, top);
        var frame = new Panel { Bounds = new Rectangle(22, top + 22, 328, 34), BackColor = Background };
        var input = new TextBox
        {
            AccessibleName = label, BorderStyle = BorderStyle.None, BackColor = Color.White,
            ForeColor = Ink, MaxLength = maxLength, Width = 304
        };
        input.Location = new Point(12, (frame.Height - input.PreferredHeight) / 2);
        frame.Controls.Add(input);
        frame.Paint += delegate(object sender, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var edge = PetCardArt.RoundedOutline(new Rectangle(1, 1, frame.Width - 2, frame.Height - 2), 9))
            using (var border = new Pen(input.Focused ? Color.FromArgb(139, 96, 206) : Color.FromArgb(222, 212, 236)))
            {
                e.Graphics.FillPath(Brushes.White, edge);
                e.Graphics.DrawPath(border, edge);
            }
        };
        frame.Click += delegate { input.Focus(); };
        input.GotFocus += delegate { frame.Invalidate(); };
        input.LostFocus += delegate { frame.Invalidate(); };
        Controls.Add(frame);
        return input;
    }

    private RoundedButton MakeAction(string text, int left, int top)
    {
        var button = new RoundedButton { Text = text, TextAlign = ContentAlignment.MiddleCenter,
            Bounds = new Rectangle(left, top, 93, 36), ForeColor = Ink };
        Controls.Add(button);
        return button;
    }

    internal bool FieldsFit()
    {
        foreach (Label caption in captions)
            if (TextRenderer.MeasureText(caption.Text, caption.Font,
                new Size(caption.Width, caption.Height), TextFormatFlags.SingleLine).Width > caption.Width)
                return false;
        return NameField.Parent.Bottom < AddressField.Parent.Top && AddressField.Parent.Bottom < SaveButton.Top &&
               NameField.PreferredHeight <= NameField.Parent.Height && AddressField.PreferredHeight <= AddressField.Parent.Height;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) titleFont.Dispose();
        base.Dispose(disposing);
    }
}










