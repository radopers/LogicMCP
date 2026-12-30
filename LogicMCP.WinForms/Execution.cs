using System.Diagnostics;
using System.Text.Json.Nodes;
using LogicMCP.Solvers;
using LogicMCP.Commands;
namespace LogicMCP.WinForms;

public sealed partial class Workbench
{
    bool canReplay;
    async Task Execute(bool validateOnly = false, bool more = false)
    {
        if (active != null) return;
        bool fromForm = validateOnly || query.SelectedIndex == 0;
        try
        {
            JsonObject call = more ? Call(cursorTool!, new() { ["cursor"] = cursor }) : fromForm ? FromBindings(validateOnly) : ReadCall();
            string name = call["name"]?.GetValue<string>() ?? throw new FormatException("Missing tool name.");
            var args = call["arguments"]?.AsObject() ?? throw new FormatException("Missing arguments.");
            if (!more)
            {
                ResetAnswers();
                canReplay = fromForm;
                if (fromForm)
                {
                    updating = true;
                    raw.Text = call.ToJsonString(Pretty);
                    updating = false;
                }
            }
            int choice = fromForm && name == "logic_solve" && engine.Enabled ? engine.SelectedIndex : 0;
            active = new CancellationTokenSource();
            top.Panel1.Enabled = query.Enabled = run.Enabled = validate.Enabled = next.Enabled = replay.Enabled = false;
            stop.Enabled = true;
            Status("Running " + name + " …");
            var timer = Stopwatch.StartNew();
            string? timing = null;
            JsonObject result;
            if (choice >= 3) (result, timing) = await Comparison.RunAsync(dispatcher, args, choice == 3, active.Token);
            else result = await dispatcher.RunAsync(name, args, active.Token, strategy: (Strategy)choice);
            active.Token.ThrowIfCancellationRequested();
            if (fromForm && name == "logic_validate" && result["networkId"] != null) Bind(result);
            cursorTool = name;
            ShowAnswer(result, timing ?? (timer.ElapsedMilliseconds + " ms"));
        }
        catch (OperationCanceledException) { Status("Cancelled   ·   No new conclusion", true); }
        catch (Exception ex) { Status(ex.Message, true); }
        finally
        {
            updating = false;
            active?.Dispose();
            active = null;
            top.Panel1.Enabled = query.Enabled = run.Enabled = validate.Enabled = true;
            stop.Enabled = false;
            next.Enabled = cursor != null;
            replay.Enabled = canReplay && displayed.Count != 0 && displayed.Count == table.Rows.Count;
        }
    }

    void ShowAnswer(JsonObject result, string timing)
    {
        response.Text = result.ToJsonString(Pretty);
        cursor = result["cursor"]?.ToString();
        string status = result["status"]!.ToString();
        if (result["diagnostics"] is JsonArray errors)
        {
            var item = errors[0]!;
            if (item["file"]?.ToString() == "entry" && canReplay)
            {
                int line = item["line"]!.GetValue<int>() - 1;
                int start = source.GetFirstCharIndexFromLine(line);
                if (start >= 0)
                {
                    source.Select(start + item["column"]!.GetValue<int>() - 1, 1);
                    source.ScrollToCaret();
                }
            }
            string message = item["message"]!.ToString();
            Status(message.Length > 86 ? message[..85] + "…" : message, true);
            results.SelectedIndex = 1;
            return;
        }
        var fields = new List<string> { status };
        if (result["verdict"] != null) fields.Add(result["verdict"]!.ToString());
        if (result["count"] != null) fields.Add(result["count"] + (status == "complete" ? " total" : " so far"));
        if (result["stoppedBy"] != null) fields.Add("Stop: " + result["stoppedBy"]);
        if (result["top"] != null) fields.Add("TOP " + result["top"]);
        fields.Add(timing);
        Status(string.Join("   ·   ", fields), status != "complete");
        if (result["rows"] is JsonArray rows)
        {
            foreach (var row in rows)
            {
                var inputs = row!["inputs"]!.AsObject();
                var values = row["values"]!.AsObject();
                if (table.Columns.Count == 0)
                {
                    foreach (var key in inputs.Select(x => "in · " + x.Key).Concat(values.Select(x => x.Key)))
                        Column(key);
                    if (table.Columns.Count == 0) Column("Assignment");
                }
                displayed.Add(inputs);
                var cells = inputs.Concat(values).Select(x => x.Value is JsonArray ? x.Value.ToJsonString() : x.Value!.ToString()).ToArray();
                table.Rows.Add(cells.Length == 0 ? ["{}"] : cells);
            }
            if (rows.Count > 0) table.FirstDisplayedScrollingRowIndex = table.Rows.Count - rows.Count;
        }
        else if ((result["values"] ?? result["dependsOn"]) is JsonObject map)
        {
            Column("Signal");
            Column(result["values"] == null ? "Depends on" : "Value");
            foreach (var (path, value) in map) table.Rows.Add(path, value!.ToString());
        }
        results.SelectedIndex = table.Rows.Count > 0 ? 0 : 1;
    }

    void Column(string key)
    {
        table.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = key,
            MinimumWidth = 100,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
    }

    async Task Replay()
    {
        if (active != null || table.CurrentRow == null || table.CurrentRow.Index >= displayed.Count) return;
        var inputs = displayed[table.CurrentRow.Index];
        updating = true;
        query.SelectedIndex = 0;
        tool.SelectedIndex = 1;
        foreach (DataGridViewRow row in ports.Rows)
        {
            if (row.Tag is not "in") continue;
            row.Cells[2].Value = "Fixed";
            var value = inputs[CellText(row, 0)]!;
            row.Cells[3].Value = value is JsonArray ? value.ToJsonString() : value.ToString();
        }
        updating = false;
        Changed();
        await Execute();
    }

    // Exercise the real form, events, async worker, page navigation and replay
    // under a Windows message loop. No clipboard, files or network required.
    internal int SelfTest()
    {
        int code = 1;
        Opacity = 0;
        ShowInTaskbar = false;
        source.Text = "// smoke";
        Shown += async (_, _) =>
        {
            try
            {
                await LoadExample();
                pageSize.Value = 2;
                await Execute();
                if (displayed.Count != 2 || !next.Enabled) throw new Exception("First page: " + response.Text);
                await Execute(more: true);
                if (displayed.Count != 4 || next.Enabled) throw new Exception("Last page: " + response.Text);
                if (Environment.GetEnvironmentVariable("LOGICMCP_LAYOUT_CHECK") == "1")
                {
                    Console.WriteLine($"DPI {DeviceDpi}   Window {Size}   Desktop {Screen.FromControl(this).WorkingArea}   Grid {ports.Size}  Rows {table.RowTemplate.Height}");
                    using var preview = new Bitmap(Width, Height);
                    DrawToBitmap(preview, Bounds with { X = 0, Y = 0 });
                    using var scaled = new Bitmap(preview, Width * 96 / DeviceDpi, Height * 96 / DeviceDpi);
                    scaled.Save("LogicMCP.WinForms/obj/workbench.png");
                }
                table.CurrentCell = table.Rows[0].Cells[0];
                await Replay();
                if (!response.Text.Contains("length") || !response.Text.Contains("11")) throw new Exception("Replay: " + response.Text);
                query.SelectedIndex = 1;
                await Execute();
                if (table.Rows.Count < 1) throw new Exception("Raw call: " + response.Text);
                examples.SelectedItem = "FullAdder";
                await LoadExample();
                await Execute();
                if (!response.Text.Contains("Add.F[2].Cout")) throw new Exception("Adder: " + response.Text);
                examples.SelectedItem = "WordOps";
                await LoadExample();
                pageSize.Value = 50;
                await Execute();
                if (displayed.Count != 4) throw new Exception("Table: " + response.Text);
                examples.SelectedItem = "Countdown";
                await LoadExample();
                await Execute();
                if (displayed.Count != 1 || !response.Text.Contains("Countdown.digit"))
                    throw new Exception("Countdown: " + response.Text);
                examples.SelectedItem = "PalCount";
                await LoadExample();
                await Execute();
                if (displayed.Count != 16 || next.Enabled || !response.Text.Contains("distance"))
                    throw new Exception("Eight-bit palindromes: " + response.Text);
                examples.SelectedItem = "SHA256";
                await LoadExample();
                await Execute();
                if (!response.Text.Contains("digest")) throw new Exception("Known answer: " + response.Text);
                examples.SelectedItem = "GolombRuler";
                await LoadExample();
                mode.SelectedItem = "count";
                engine.SelectedItem = "Compare";
                await Execute();
                if (!summary.Text.Contains("Algebraic") || !response.Text.Contains("count"))
                    throw new Exception("Comparison: " + summary.Text);
                code = 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); }
            finally { closing = true; Close(); }
        };
        Application.Run(this);
        return code;
    }
}
