using LogicMCP.Hosting;

namespace LogicMCP.WinForms;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool test = args is ["--self-test"];
        bool offline = test || args is ["--no-mcp"];
        ListenerOptions listener;
        try
        {
            listener = offline || args.Length == 0 ? ListenerOptions.Local : ListenerOptions.Parse(args);
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, "LogicMCP listener", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        using var window = new Workbench(!offline, listener);
        if (test) return window.SelfTest();
        Application.Run(window);
        return 0;
    }
}
