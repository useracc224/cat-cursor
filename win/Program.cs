namespace CatCursor;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args is ["--selftest"]) return SelfTest.Run();
        if (args is ["--sheet", var file]) { SelfTest.Sheet(file); return 0; }
        using var one = new Mutex(true, "CatCursor", out var first);
        if (!first) return 0; // it is already out
        Application.Run(new App());
        return 0;
    }
}
