using System.Text.Json;
using System.Text.Json.Nodes;
using static LogicMCP.WinForms.UI;
namespace LogicMCP.WinForms;

public sealed partial class Workbench
{
    readonly Dictionary<string, int[]> shapes = [];
    void BuildPorts()
    {
        ports.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Port / path", FillWeight = 130 });
        ports.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Shape", FillWeight = 64, ReadOnly = true });
        ports.Columns.Add(new DataGridViewComboBoxColumn { HeaderText = "Binding", FillWeight = 90, FlatStyle = FlatStyle.Flat });
        ports.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Value", FillWeight = 145 });
        ports.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Show", FillWeight = 53 });
        foreach (DataGridViewColumn col in ports.Columns) col.SortMode = DataGridViewColumnSortMode.NotSortable;
    }

    static string CellText(DataGridViewRow row, int col) => row.Cells[col].Value?.ToString()?.Trim() ?? "";
    DataGridViewRow AddPort(string key, string shape, string kind, string binding, string value, bool show)
    {
        var row = ports.Rows[ports.Rows.Add()];
        row.Tag = kind;
        var choice = (DataGridViewComboBoxCell)row.Cells[2];
        if (kind == "in") choice.Items.AddRange("Fixed", "Free", "Pattern");
        else choice.Items.AddRange("Watch", "Require");
        row.SetValues(key, shape, binding, value, show);
        row.Cells[0].ReadOnly = kind != "path";
        row.Cells[0].Style.ForeColor = kind == "in" ? Ink : Teal;
        row.Cells[3].Style.Font = source.Font;
        return row;
    }

    void AddPath(string path, bool edit)
    {
        var row = AddPort(path, "", "path", "Watch", "", true);
        if (edit) { ports.CurrentCell = row.Cells[0]; ports.BeginEdit(true); }
    }

    void Bind(JsonObject result)
    {
        // Revalidation preserves compatible edits. A source change clears the
        // previous network ID immediately so it can never refer to stale code.
        updating = true;
        var old = ports.Rows.Cast<DataGridViewRow>().Select(r => (Name: CellText(r, 0),
            Shape: CellText(r, 1), Kind: r.Tag?.ToString(), Choice: CellText(r, 2), Value: CellText(r, 3), Show: r.Cells[4].Value is true)).ToList();
        networkId = result["networkId"]!.ToString();
        ports.Rows.Clear();
        shapes.Clear();
        foreach (string key in new[] { "inputs", "outputs" })
            foreach (var (name, v) in result[key]!.AsObject())
            {
                var dims = v.Deserialize<int[]>()!;
                shapes.Add(name, dims);
                string shape = "[" + string.Join("][", dims) + "]";
                bool input = key == "inputs";
                string kind = input ? "in" : "out";
                var prior = old.FirstOrDefault(r => r.Name == name && r.Shape == shape && r.Kind == kind);
                bool fixedInput = tool.Text == "Evaluate";
                AddPort(name, shape, kind, prior.Choice ?? (input ? (fixedInput ? "Fixed" : "Free") : "Watch"),
                    prior.Value ?? (input && fixedInput && dims.Length == 1 ? "0" : ""), prior.Name != null ? prior.Show : !input);
            }
        foreach (var path in old.Where(r => r.Kind == "path"))
            AddPort(path.Name, "", "path", path.Choice, path.Value, path.Show);
        updating = false;
        Changed();
    }

    void ResetAnswers()
    {
        cursor = null;
        next.Enabled = replay.Enabled = false;
        displayed.Clear();
        table.Rows.Clear();
        table.Columns.Clear();
        response.Clear();
        Status("Ready");
    }
    void InvalidateNetwork()
    {
        networkId = null;
        ports.Rows.Clear();
        shapes.Clear();
        raw.Clear();
        query.SelectedIndex = 0;
        ResetAnswers();
        domain.Text = "Source changed. Press F6 to discover ports.";
    }
    void Changed()
    {
        if (updating) return;
        ResetAnswers();
        bool solve = tool.Text == "Solve";
        mode.Enabled = solve;
        pageSize.Enabled = tool.Text == "Truth table" || solve && mode.Text == "all";
        engine.Enabled = solve && mode.Text != "all";
        bool observes = tool.Text is "Analyze" or "Evaluate" or "Truth table" || solve && mode.Text is "all" or "one";
        ports.Columns[4].Visible = observes;
        int count = 0;
        foreach (DataGridViewRow row in ports.Rows)
        {
            string binding = CellText(row, 2);
            bool input = Equals(row.Tag, "in");
            bool used = input ? tool.Text is not ("Analyze" or "Validate") : solve;
            row.Cells[3].ReadOnly = !used || binding is "Free" or "Watch";
            row.Cells[3].Style.BackColor = row.Cells[3].ReadOnly ? Mist : Color.White;
            if (!input || !used || !shapes.TryGetValue(CellText(row, 0), out var dims)) continue;
            if (binding == "Free") count += dims.Aggregate(1, (a, b) => a * b);
            if (binding == "Pattern")
            {
                try { count += Unknowns(ParseValue(CellText(row, 3)), dims, 0); }
                catch { domain.Text = "Enter a binary pattern or an array of bindings."; return; }
            }
        }
        domain.Text = networkId == null ? "Press F6 to check the network." :
            tool.Text is "Solve" or "Truth table" ? $"{count} free bits    ·    2^{count} candidate assignments" :
            tool.Text == "Evaluate" ? "Every input must be fixed." : "Check Show to inspect structural dependencies.";
    }

    static int Unknowns(JsonNode node, int[] dims, int axis)
    {
        if (node is JsonArray a) return a.Sum(x => Unknowns(x!, dims, axis + 1));
        var s = node.ToString();
        return s == "?" ? dims.Skip(axis).Aggregate(1, (a, b) => a * b) : s.Count(c => c == '?');
    }

    static JsonNode ParseValue(string value)
    {
        if (value.Length == 0) throw new FormatException("Enter a value for each Fixed, Pattern or Require row.");
        if (value == "?" || value.StartsWith("0x") || value.StartsWith("0b")) return JsonValue.Create(value);
        return JsonNode.Parse(value) ?? throw new FormatException("Enter a number, pattern or array.");
    }

    static JsonObject Call(string name, JsonObject args) => new() { ["name"] = name, ["arguments"] = args };

    JsonObject FromBindings(bool validateOnly = false)
    {
        ports.EndEdit();
        string name = validateOnly ? "logic_validate" : tool.Text switch
        {
            "Evaluate" => "logic_evaluate",
            "Solve" => "logic_solve",
            "Analyze" => "logic_analyze",
            "Truth table" => "logic_truth_table",
            _ => "logic_validate"
        };
        JsonObject args = new()
        {
            ["network"] = networkId != null && name != "logic_validate" ? JsonValue.Create(networkId) : Bundle(),
            ["limits"] = new JsonObject { ["timeMs"] = (int)timeout.Value * 1000 }
        };
        if (name == "logic_validate") return Call(name, args);
        if (networkId == null) throw new FormatException("Validate the network first (F6).");
        JsonObject inputs = new(), require = new();
        JsonArray select = new();
        foreach (DataGridViewRow row in ports.Rows)
        {
            string key = CellText(row, 0), binding = CellText(row, 2), text = CellText(row, 3);
            if (key == "") throw new FormatException("Enter a path or remove the empty row.");
            if (row.Tag is "in" && name != "logic_analyze")
            {
                var value = binding == "Free" ? JsonValue.Create("?") : ParseValue(text);
                if (binding == "Fixed" && value.ToJsonString().Contains('?')) throw new FormatException($"Use Pattern or Free for {key}.");
                inputs.Add(key, value);
            }
            if (binding == "Require" && name == "logic_solve") require.Add(key, ParseValue(text));
            if (row.Cells[4].Value is true) select.Add(key);
        }
        if (name == "logic_analyze") args["paths"] = select;
        else
        {
            args["inputs"] = inputs;
            if (name == "logic_solve")
            {
                args["mode"] = mode.Text;
                args["require"] = require;
            }
            if (name != "logic_solve" || mode.Text is "all" or "one") args["select"] = select;
            if (name == "logic_truth_table" || name == "logic_solve" && mode.Text == "all") args["pageSize"] = (int)pageSize.Value;
        }
        return Call(name, args);
    }

    JsonObject ReadCall() => JsonNode.Parse(raw.Text)?.AsObject() ?? throw new FormatException("Paste a call containing name and arguments.");
    JsonObject PortableCall()
    {
        var call = ReadCall();
        var args = call["arguments"]!.AsObject();
        if (args.ContainsKey("cursor")) throw new FormatException("Copy the first call in the sequence.");
        if (args["network"] is JsonValue id)
        {
            if (networkId != id.ToString()) throw new FormatException("This network ID does not belong to the editor.");
            args["network"] = Bundle();
        }
        return call;
    }
    void Preview()
    {
        updating = true;
        try { raw.Text = FromBindings().ToJsonString(Pretty); }
        catch (Exception ex) { raw.Clear(); Status(ex.Message, true); }
        finally { updating = false; }
    }
}
