using System.Text.Json;
using System.Text.Json.Nodes;
using LogicMCP.Commands;
using LogicMCP.Hosting;
using Microsoft.AspNetCore.Builder;
using static LogicMCP.WinForms.UI;

namespace LogicMCP.WinForms;

public sealed partial class Workbench : Form
{
    readonly Dispatcher dispatcher;
    readonly ListenerOptions listener;
    readonly ComboBox examples = Combo(155, LogicMCP.Commands.Help.Examples.ToArray());
    readonly ComboBox tool = Combo(118, "Solve", "Evaluate", "Truth table", "Analyze", "Validate");
    readonly ComboBox mode = Combo(86, "all", "one", "exists", "count");
    readonly ComboBox engine = Combo(126, "Auto", "Brute force", "Algebraic", "Race", "Compare");
    readonly NumericUpDown pageSize = new() { Minimum = 1, Maximum = 1000, Value = 50, Width = 69, Margin = new(2, 5, 4, 2) };
    readonly NumericUpDown timeout = new() { Minimum = 1, Maximum = 300, Value = 10, Width = 64, Margin = new(2, 5, 4, 2) };
    readonly RichTextBox source = Editor(), raw = Editor(), response = Editor(true);
    readonly DataGridView ports = Grid(), table = Grid(true);
    readonly TabControl query = new() { Dock = DockStyle.Fill }, results = new() { Dock = DockStyle.Fill };
    readonly Label summary = Label("Ready"), domain = Label("Validate to discover ports"), current = Label("", 190);
    readonly Button validate = Button("Validate  F6"), run = Button("Run  F5", true), stop = Button("Stop"), next = Button("Next page");
    readonly Button http = Button("Start local MCP"), libraries = Button("Libraries (0)"), replay = Button("Evaluate row");
    readonly List<(string File, string Text)> libraryFiles = [];

    readonly List<JsonObject> displayed = [];
    readonly SplitContainer top = new() { Dock = DockStyle.Fill, Width = 1300, SplitterDistance = 595, SplitterWidth = 6 };
    readonly SplitContainer split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Height = 760, SplitterDistance = 460, SplitterWidth = 6 };
    readonly ToolTip tips = new();
    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
    WebApplication? server;
    CancellationTokenSource? active;
    string? cursor, cursorTool, networkId;
    bool updating, dirty, closing;
    string file = "";

    Task transition = Task.CompletedTask;
    bool shutdown;

    public Workbench(bool startMcp = true, ListenerOptions? options = null)
    {
        listener = options ?? ListenerOptions.Local;
        dispatcher = new();
        if (listener.Remote) http.Text = "Start remote MCP";
        SuspendLayout();
        Text = "LogicMCP   /   Boolean network workbench";
        Font = new("Segoe UI", 9.5f);
        MinimumSize = new(1020, 680);
        ClientSize = new(1340, 850);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Mist;
        KeyPreview = true;

        var title = Label("LogicMCP");
        title.Font = new("Segoe UI Semibold", 15f);
        title.ForeColor = Color.White;
        title.Padding = new(9, 0, 8, 0);
        var subtitle = Label("BOOLEAN NETWORK WORKBENCH    /    0.2");
        subtitle.ForeColor = Color.FromArgb(161, 222, 213);
        var header = Bar(title, subtitle, http);
        header.BackColor = Ink;
        header.Padding = new(5, 5, 5, 5);
        Button open = Button("Open"), save = Button("Save as"), load = Button("Load");
        var left = Stack(2, Bar(examples, load, open, save, libraries), current, source);
        left.Padding = new(8);
        left.BackColor = Color.White;
        top.Panel1.Controls.Add(left);
        BuildPorts();
        Button watch = Button("+ Path"), remove = Button("Remove path");
        var help = Label("Enter a number, 0b1?0?, or an array like [2,\"?\",\"?\",\"?\"].");
        query.Page("  Bindings  ", Stack(2, Bar(tool, mode, watch, remove), help, ports,
            Bar(Label("Page"), pageSize, Label("Seconds"), timeout, engine), domain));
        Button copy = Button("Copy portable call"), refresh = Button("From bindings");
        query.Page("  MCP call  ", Stack(1, Bar(refresh, copy), raw));
        var command = Stack(0, query, Bar(validate, run, stop, next));
        command.BackColor = Color.White;
        command.Padding = new(6);
        top.Panel2.Controls.Add(command);
        Button copyResult = Button("Copy result"), saveResult = Button("Save result");
        results.Page("  Results  ", table);
        results.Page("  JSON response  ", response);
        var lower = Stack(1, Bar(summary, replay, copyResult, saveResult), results);
        lower.Padding = new(6);
        lower.BackColor = Color.White;
        split.Panel1.Controls.Add(top);
        split.Panel2.Controls.Add(lower);
        Controls.Add(Stack(1, header, split));
        stop.Enabled = next.Enabled = replay.Enabled = false;
        summary.Font = new("Segoe UI Semibold", 10);
        current.AutoSize = true;
        current.Dock = DockStyle.Fill;
        current.ForeColor = Teal;
        tips.SetToolTip(engine, "Auto falls back to brute force. Race stops after a conclusive result. Compare times both solvers concurrently.");
        tips.SetToolTip(http, "Offer the LogicMCP tools and reference on " + listener.Endpoint);
        tips.SetToolTip(watch, "Add an inspection path or constrain an output slice such as Sum[2:1].");
        tips.SetToolTip(replay, "Replay the selected assignment using the network in the editor.");
        source.TextChanged += (_, _) => { if (!updating) { dirty = true; InvalidateNetwork(); } };
        source.SelectionChanged += (_, _) => LocationText();
        raw.TextChanged += (_, _) => { if (!updating) ResetAnswers(); };
        ports.CellValueChanged += (_, _) => Changed();
        ports.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (ports.IsCurrentCellDirty && ports.CurrentCell is DataGridViewCheckBoxCell or DataGridViewComboBoxCell)
                ports.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        foreach (var box in new[] { tool, mode, engine }) box.SelectedIndexChanged += (_, _) => Changed();
        timeout.ValueChanged += (_, _) => Changed();
        pageSize.ValueChanged += (_, _) => Changed();
        watch.Click += (_, _) => AddPath("", true);
        remove.Click += (_, _) => { if (ports.CurrentRow is { Tag: "path" } row) { ports.Rows.Remove(row); Changed(); } };
        query.SelectedIndexChanged += (_, _) => { if (query.SelectedIndex == 1 && !updating) Preview(); };
        refresh.Click += (_, _) => Preview();
        copy.Click += (_, _) => Safe(() => Clipboard.SetText(PortableCall().ToJsonString(Pretty)));
        copyResult.Click += (_, _) => Safe(() => { if (response.TextLength > 0) Clipboard.SetText(response.Text); });
        saveResult.Click += (_, _) => SaveText(response.Text, "Result.json", "JSON|*.json");
        validate.Click += async (_, _) => await Execute(validateOnly: true);
        run.Click += async (_, _) => await Execute();
        next.Click += async (_, _) => await Execute(more: true);
        stop.Click += (_, _) => active?.Cancel();
        open.Click += async (_, _) => await OpenFile();
        save.Click += (_, _) => SaveText(source.Text, "Network.logic", "LogicMCP network|*.logic", true);
        load.Click += async (_, _) => await LoadExample();
        libraries.Click += (_, _) => Libraries();
        replay.Click += async (_, _) => await Replay();
        table.CellDoubleClick += async (_, e) => { if (e.RowIndex >= 0 && replay.Enabled) await Replay(); };
        http.Click += (_, _) => transition = ToggleServer();
        Shown += async (_, _) =>
        {
            if (startMcp) transition = ToggleServer();
            if (source.TextLength == 0) await LoadExample();
        };
        FormClosing += ClosingWindow;
        // Set the 96-dpi design baseline only after all children are attached.
        // Otherwise the first layout can scale the form but leave the grids at 96 dpi.
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);
        if (Screen.PrimaryScreen is { } screen && (Width > screen.WorkingArea.Width || Height > screen.WorkingArea.Height))
            WindowState = FormWindowState.Maximized;
        foreach (var grid in new[] { ports, table })
        {
            grid.RowTemplate.Height = LogicalToDeviceUnits(28);
            grid.ColumnHeadersHeight = LogicalToDeviceUnits(30);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == Keys.F5 || key == Keys.F6)
        {
            if (active == null) (key == Keys.F5 ? run : validate).PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, key);
    }

    void Status(string text, bool warning = false)
    {
        summary.ForeColor = warning ? Warn : Teal;
        summary.Text = text;
    }

    void Safe(Action action)
    {
        try { action(); }
        catch (Exception e) { Status(e.Message, true); }
    }

    async Task ToggleServer()
    {
        http.Enabled = false;
        try
        {
            if (server == null)
            {
                var host = McpHost.Http(listener.Remote ? new Dispatcher(remote: true) : dispatcher, listener);
                try { await host.StartAsync(); }
                catch { await host.DisposeAsync(); throw; }
                server = host;
                http.Text = "Stop MCP   ·   " + listener.Endpoint;
                tips.SetToolTip(http, "Listening at " + listener.Endpoint);
            }
            else
            {
                var host = server;
                server = null;
                try { await host.StopAsync(); }
                finally { await host.DisposeAsync(); }
                http.Text = listener.Remote ? "Start remote MCP" : "Start local MCP";
                tips.SetToolTip(http, "Listen on " + listener.Endpoint);
            }
        }
        catch (Exception ex)
        {
            // Keep the error on the button. Validation also writes the result status.
            http.Text = $"MCP offline   ·   Retry port {listener.Port}";
            tips.SetToolTip(http, ex.GetBaseException().Message);
            Status(ex.GetBaseException().Message, true);
        }
        finally { http.Enabled = true; }
    }

    async void ClosingWindow(object? sender, FormClosingEventArgs e)
    {
        if (closing) return;
        if (shutdown) { e.Cancel = true; return; }
        if (!ConfirmDiscard()) { e.Cancel = true; return; }
        shutdown = true;
        active?.Cancel();
        if (!transition.IsCompleted || server != null || active != null)
        {
            e.Cancel = true;
            Enabled = false;
            await transition;
            if (server != null) await ToggleServer();
            while (active != null) await Task.Delay(30);
            closing = true;
            BeginInvoke(Close);
        }
    }
}

