using System.Text.Json.Nodes;
using System.Text.Json;
using LogicMCP.Core;
using LogicMCP.Solvers;
using LogicMCP.Language;
using static LogicMCP.Commands.Arguments;
namespace LogicMCP.Commands;

/// <summary>Translates JSON arrays, words and partial bindings to individual bits.
/// Unknowns are independent even if a solver can prove that they do not matter.</summary>
internal sealed record Bindings(bool?[] Inputs, int[] Free, Dictionary<int, bool> Required)
{
    public static Bindings Read(Network net, JsonObject args, bool solving, bool allowFree)
    {
        var supplied = Object(args["inputs"], "/inputs");
        Only(supplied, "/inputs", net.Inputs.Keys.ToArray());
        bool?[] input = new bool?[net.InputNames.Length];
        List<int> free = [];
        foreach (var (name, signal) in net.Inputs)
        {
            if (!supplied.ContainsKey(name))
                throw new Problem($"{name} is required for {net.Top}.", "/inputs", "MISSING_INPUT",
                    allowFree ? "Supply a value or '?'." : $"Specify {name} as a fixed value.");
            var values = Parse(signal, supplied[name], Pointer("/inputs", name), allowFree);
            // In a word the high bit is the first lexicographic decision.
            for (int offset = 0; offset < values.Length; offset += signal.Width)
                for (int j = signal.Width - 1; j >= 0; j--)
                {
                    int id = net.Gates[signal.Bits[offset + j]].A;
                    input[id] = values[offset + j];
                    if (input[id] == null) free.Add(id);
                }
        }
        free.Reverse();
        Dictionary<int, bool> required = [];
        if (solving)
        {
            var conditions = Object(args["require"], "/require");
            if (conditions.Count == 0) throw new Problem("Specify at least one output condition.", "/require");
            foreach (var (path, value) in conditions)
            {
                Signal signal = Find(net, path, true);
                var bits = Parse(signal, value, Pointer("/require", path), false);
                for (int i = 0; i < bits.Length; i++)
                    if (!required.TryAdd(signal.Bits[i], bits[i]!.Value))
                        throw new Problem("Overlapping output conditions.", Pointer("/require", path));
            }
        }
        return new(input, free.ToArray(), required);
    }

    static bool?[] Parse(Signal signal, JsonNode? node, string path, bool allowFree)
    {
        int w = signal.Width;
        bool?[] bits = new bool?[signal.Bits.Length];
        void Walk(JsonNode? value, int axis, int offset, int length, string where)
        {
            string? s = value?.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
            if (s == "?" && allowFree) return;
            if (axis < signal.Shape.Length - 1)
            {
                if (value is not JsonArray a || a.Count != signal.Shape[axis])
                    throw new Problem($"Expected {signal.Shape[axis]} elements.", where, "SHAPE_MISMATCH");
                int stride = length / a.Count;
                for (int i = 0; i < a.Count; i++) Walk(a[i], axis + 1, offset + i * stride, stride, where + "/" + i);
                return;
            }

            Problem Overflow() => new($"Value does not fit {w} bits.", where, "VALUE_RANGE");
            Array.Fill(bits, (bool?)false, offset, w);
            if (value?.GetValueKind() == JsonValueKind.Number)
            {
                if (!ulong.TryParse(value.ToString(), out ulong number) || number > 9007199254740991)
                    throw new Problem("Use a nonnegative integer through 2^53-1 or a hex string.", where, "VALUE_RANGE");
                for (int i = 0; number != 0; i++, number >>= 1)
                {
                    if (i >= w) throw Overflow();
                    bits[offset + i] = (number & 1) != 0;
                }
                return;
            }
            if (s == null || s.Length < 3 || !(s.StartsWith("0x") || s.StartsWith("0b")))
                throw new Problem($"Expected an unsigned {w}-bit word.", where);
            int step = s[1] == 'x' ? 4 : 1;
            if (s.Contains('?') && (!allowFree || step != 1 || s.Length != w + 2))
                throw new Problem($"Free bits require a binary pattern of exactly {w} bits in a search.", where);
            int bit = 0;
            for (int j = s.Length - 1; j >= 2; j--)
            {
                char c = s[j];
                if (c == '?') { bits[offset + bit++] = null; continue; }
                int digit = "0123456789abcdef".IndexOf(char.ToLowerInvariant(c));
                if (digit < 0 || digit >= (1 << step)) throw new Problem("Invalid digit.", where);
                for (int i = 0; i < step; i++, bit++)
                {
                    if ((digit & (1 << i)) == 0) continue;
                    if (bit >= w) throw Overflow();
                    bits[offset + bit] = true;
                }
            }
        }
        Walk(node, 0, 0, bits.Length, path);
        return bits;
    }

    public static JsonObject Values(Dictionary<string, Signal> selected, Evaluation plan, int lane, Budget budget)
    {
        JsonObject result = new();
        foreach (var (key, signal) in selected)
        {
            int offset = 0;
            JsonNode Walk(int axis)
            {
                budget.Tick();
                if (axis < signal.Shape.Length - 1)
                {
                    var items = new JsonArray();
                    for (int i = 0; i < signal.Shape[axis]; i++) items.Add(Walk(axis + 1));
                    return items;
                }
                int start = offset;
                offset += signal.Width;
                if (signal.Width <= 53)
                {
                    long n = 0;
                    for (int i = signal.Width - 1; i >= 0; i--)
                        n = (n << 1) | (plan.ReadBit(signal.Bits[start + i], lane) ? 1L : 0L);
                    return JsonValue.Create(n);
                }
                int digits = (signal.Width + 3) / 4;
                char[] chars = new char[digits + 2];
                chars[0] = '0'; chars[1] = 'x';
                for (int i = 0; i < digits; i++)
                {
                    int n = 0;
                    for (int b = 0; b < 4 && i * 4 + b < signal.Width; b++)
                        if (plan.ReadBit(signal.Bits[start + i * 4 + b], lane)) n |= 1 << b;
                    chars[digits + 1 - i] = "0123456789abcdef"[n];
                }
                return JsonValue.Create(new string(chars));
            }
            result[key] = Walk(0);
        }
        return result;
    }
}
