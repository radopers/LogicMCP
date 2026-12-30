using System.Text.Json.Nodes;
using static LogicMCP.WinForms.UI;
namespace LogicMCP.WinForms;

public sealed partial class Workbench
{
    bool ConfirmDiscard() => !dirty || MessageBox.Show(this, "Discard unsaved changes to the network?",
        "LogicMCP", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    void LocationText()
    {
        int line = source.GetLineFromCharIndex(source.SelectionStart);
        current.Text = $"{Path.GetFileName(file)}     ·     Line {line + 1}    Col {source.SelectionStart - source.GetFirstCharIndexOfCurrentLine() + 1}";
    }

    async Task LoadExample()
    {
        if (!ConfirmDiscard()) return;
        string name = examples.Text;
        await LoadFile(name + ".logic", name);
    }
    async Task OpenFile()
    {
        if (!ConfirmDiscard()) return;
        using var dialog = new OpenFileDialog { Filter = "LogicMCP|*.logic|All files|*.*" };
        if (dialog.ShowDialog(this) == DialogResult.OK) await LoadFile(dialog.FileName, "");
    }
    async Task LoadFile(string path, string sample)
    {
        try
        {
            // Bundled samples also work when the EXE is the only file on disk.
            string text = sample.Length == 0 ? File.ReadAllText(path) : LogicMCP.Commands.Help.Read(sample);
            updating = true;
            file = path;
            source.Text = text;
            source.SelectionStart = 0;
            source.ClearUndo();
            dirty = false;
            query.SelectedIndex = 0;
            mode.SelectedIndex = 0;
            tool.SelectedIndex = sample switch { "FullAdder" or "SHA256" => 1, "WordOps" => 2, _ => 0 };
            if (sample != "") libraryFiles.Clear();
            libraries.Text = $"Libraries ({libraryFiles.Count})";
            updating = false;
            LocationText();
            InvalidateNetwork();
            await Execute(validateOnly: true);
            if (networkId == null) return;
            updating = true;
            foreach (DataGridViewRow row in ports.Rows)
            {
                string key = CellText(row, 0);
                if (((sample.StartsWith("GolombRuler") || sample == "Countdown") && key == "valid") || (sample == "PalCount" && key == "pal"))
                {
                    row.Cells[2].Value = "Require";
                    row.Cells[3].Value = "1";
                }
                if (sample == "FullAdder" && key is "A" or "B" or "Cin")
                    row.Cells[3].Value = key == "A" ? "7" : key == "B" ? "1" : "0";
                if (sample == "WordOps" && key == "x")
                {
                    row.Cells[2].Value = "Fixed";
                    row.Cells[3].Value = "9";
                }
            }
            if (sample == "Countdown")
            {
                AddPort("seen[0]", "[7]", "path", "Require", "0x6d", false);
                AddPort("seen[1]", "[7]", "path", "Require", "0x6d", false);
                AddPath("Countdown.digit", false);
            }
            if (sample == "GolombRuler") AddPath("GolombRuler.mark", false);
            if (sample == "FullAdder") AddPath("Add.F[2].Cout", false);
            updating = false;
            Changed();
            if (sample == "GolombRulerBLB") timeout.Value = Math.Max(30, timeout.Value);
            Status("Validated   ·   " + Path.GetFileNameWithoutExtension(file) + "   ·   Press F5 to run");
        }
        catch (Exception ex) { Status(ex.Message, true); }
        finally { updating = false; }
    }
    void SaveText(string text, string suggested, string filter, bool entry = false)
    {
        using var dialog = new SaveFileDialog { Filter = filter, FileName = suggested };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        Safe(() =>
        {
            File.WriteAllText(dialog.FileName, text);
            if (entry) { file = dialog.FileName; dirty = false; LocationText(); }
        });
    }

    void Libraries()
    {
        using var dialog = new Form
        {
            Text = "Project libraries   ·   std.logic is included automatically",
            Font = Font,
            ClientSize = new(650, 300),
            StartPosition = FormStartPosition.CenterParent
        };
        var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true };
        var files = libraryFiles.ToList();
        foreach (var item in files) list.Items.Add(item.File);
        var add = Button("Add libraries");
        var remove = Button("Remove");
        var apply = Button("Apply", true);
        apply.DialogResult = DialogResult.OK;
        dialog.Controls.Add(Stack(0, list, Bar(add, remove, apply)));
        add.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "LogicMCP|*.logic|All files|*.*", Multiselect = true };
            if (picker.ShowDialog(dialog) != DialogResult.OK) return;
            foreach (string name in picker.FileNames)
                Safe(() => { files.Add((name, File.ReadAllText(name))); list.Items.Add(name); });
        };
        remove.Click += (_, _) =>
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            files.RemoveAt(i);
            list.Items.RemoveAt(i);
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        libraryFiles.Clear();
        libraryFiles.AddRange(files);
        libraries.Text = $"Libraries ({files.Count})";
        InvalidateNetwork();
    }

    JsonObject Bundle()
    {
        var bundle = new JsonObject { ["source"] = source.Text };
        if (libraryFiles.Count != 0)
        {
            var list = new JsonArray();
            foreach (var lib in libraryFiles) list.Add(lib.Text);
            bundle["libraries"] = list;
        }
        return bundle;
    }
}
