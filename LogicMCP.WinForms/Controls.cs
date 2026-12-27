namespace LogicMCP.WinForms;

// Small shared styling helpers keep the layout code in Workbench focused on
// which controls belong together. All sizes in this file are logical pixels.
internal static class UI
{
    public static readonly Color Ink = Color.FromArgb(25, 48, 69);
    public static readonly Color Teal = Color.FromArgb(0, 105, 93);
    public static readonly Color Mist = Color.FromArgb(232, 240, 244);
    public static readonly Color Muted = Color.FromArgb(73, 96, 115);
    public static readonly Color Warn = Color.FromArgb(159, 63, 20);

    public static Label Label(string text, int width = 0) => new()
    {
        Text = text,
        ForeColor = Muted,
        AutoSize = width == 0,
        Width = width,
        Height = 28,
        Padding = new(0, 5, 0, 0),
        Margin = new(3, 3, 2, 3),
        AutoEllipsis = true
    };
    public static Button Button(string text, bool primary = false)
    {
        var b = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            Height = 30,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ForeColor = primary ? Color.White : Ink,
            BackColor = primary ? Teal : Color.White,
            Padding = new(7, 2, 7, 2),
            Margin = new(2),
            UseVisualStyleBackColor = false,
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderColor = primary ? Teal : Color.FromArgb(190, 205, 215);
        b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(0, 126, 110) : Mist;
        return b;
    }
    public static ComboBox Combo(int width, params string[] entries)
    {
        var box = new ComboBox { Width = width, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new(2, 5, 4, 2) };
        box.Items.AddRange(entries);
        if (entries.Length != 0) box.SelectedIndex = 0;
        return box;
    }
    public static RichTextBox Editor(bool readOnly = false) => new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        Font = new Font("Consolas", 10f),
        ForeColor = Ink,
        BackColor = Color.White,
        AcceptsTab = true,
        DetectUrls = false,
        ReadOnly = readOnly,
        WordWrap = false,
        HideSelection = false,
        ZoomFactor = 1
    };
    public static DataGridView Grid(bool readOnly = false)
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill,
            RowHeadersVisible = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = readOnly,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            SelectionMode = readOnly ? DataGridViewSelectionMode.FullRowSelect : DataGridViewSelectionMode.CellSelect,
            MultiSelect = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            GridColor = Mist,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            EnableHeadersVisualStyles = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 32,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
            ColumnHeadersDefaultCellStyle = new() { BackColor = Mist, ForeColor = Ink, Padding = new(5, 0, 0, 0) },
            DefaultCellStyle = new() { ForeColor = Ink, SelectionBackColor = Color.FromArgb(201, 235, 230), SelectionForeColor = Ink, Padding = new(4, 0, 0, 0) },
            AlternatingRowsDefaultCellStyle = new() { BackColor = Color.FromArgb(246, 249, 250) },
            ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
        };
        g.RowTemplate.Height = 29;
        return g;
    }
    public static FlowLayoutPanel Bar(params Control[] children)
    {
        var bar = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            WrapContents = true,
            Padding = new(1)
        };
        bar.Controls.AddRange(children);
        return bar;
    }

    // The named row absorbs remaining space. All other rows follow their
    // contents, including a toolbar that wraps on a narrower display.
    public static TableLayoutPanel Stack(int fill, params Control[] rows)
    {
        var p = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length, Margin = Padding.Empty };
        p.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < rows.Length; i++)
        {
            p.RowStyles.Add(i == fill ? new(SizeType.Percent, 100) : new(SizeType.AutoSize));
            p.Controls.Add(rows[i], 0, i);
        }
        return p;
    }

    public static void Page(this TabControl tabs, string title, Control body)
    {
        var page = new TabPage(title) { BackColor = Color.White, Padding = new(6) };
        page.Controls.Add(body);
        tabs.TabPages.Add(page);
    }
}
