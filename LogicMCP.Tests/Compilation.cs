using LogicMCP.Core;
using LogicMCP.Language;
using Xunit;
namespace LogicMCP.Tests;

public class Compilation
{
    public static string Example(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Examples", name + ".logic"));

    [Theory]
    [InlineData("FullAdder", 9)]
    [InlineData("Countdown", 11)]
    [InlineData("WordOps", 6)]
    [InlineData("PalCount", 8)]
    [InlineData("GolombRuler", 12)]
    [InlineData("GolombRulerBLB", 24)]
    [InlineData("SHA256", 0)]
    public void ExamplesCompile(string example, int inputs)
    {
        var network = Compiler.Compile(Example(example));
        Assert.Equal(inputs, network.InputNames.Length);
        Assert.Equal(network.Order.Length, network.Gates.Length);
    }

    [Theory]
    [InlineData("WIRE v[4]\nv = v & 0\nout = v[0]")]
    [InlineData("out = 2")]
    [InlineData("out = a\nout = a")]
    [InlineData("out = 1\na = 0")]
    [InlineData("out = [a FOR i IN 1..0][0]")]
    [InlineData("out = never")]
    [InlineData("WIRE x[2]\nx[0] = 0\nout = x[1]")]
    [InlineData("out = a[2]")]
    [InlineData("out = allDistinct([a, [a]])")]
    [InlineData("out = mux(a, a, 3)")]
    public void InvalidDesigns(string body)
    {
        Assert.Throws<NetworkException>(() => Compiler.Compile("CELL Test(a) -> (out) {\n" + body + "\n}\nTOP Test"));
    }

    [Fact]
    public void BitDependencies()
    {
        var n = Compiler.Compile("CELL T(x) -> (v[4], y) {\nv = shr(v,1)\ny = x & 0\n}\nTOP T");
        Assert.Equal(["x"], n.Dependencies(n.Outputs["y"], new()));
        Assert.Empty(n.Dependencies(n.Outputs["v"], new()));
    }
}
