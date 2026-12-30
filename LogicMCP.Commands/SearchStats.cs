using System.Diagnostics;
using System.Text.Json.Nodes;
using LogicMCP.Solvers;

namespace LogicMCP.Commands;

// Created only on request. A cursor carries the option, never a running timer.
internal sealed class SearchStats(int timeLimitMs)
{
    public Stopwatch Compile { get; } = new();
    public Stopwatch Search { get; } = new();
    public int? GateCount { get; set; }
    public int? FreeInputBits { get; set; }

    public JsonObject Report(Backend? backend)
    {
        var stats = new JsonObject
        {
            ["timeLimitMs"] = timeLimitMs,
            ["compileMs"] = Compile.Elapsed.TotalMilliseconds,
            ["searchMs"] = Search.Elapsed.TotalMilliseconds
        };
        if (GateCount is int gates) stats["gateCount"] = gates;
        if (FreeInputBits is int bits) stats["freeInputBits"] = bits;
        if (backend != null) stats["backend"] = backend.ToString();
        return stats;
    }
}
