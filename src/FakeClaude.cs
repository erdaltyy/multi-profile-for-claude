using System;
using System.IO;

// Yalnızca testlerde kullanılan sahte claude.exe
static class FakeClaude
{
    static int Main(string[] args)
    {
        string cfg = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        File.WriteAllLines(Path.Combine(cfg, "fake-log.txt"), new[] {
            string.Join(" ", args), cfg,
            Environment.GetEnvironmentVariable("ANTHROPIC_BASE_URL") ?? "", Environment.GetEnvironmentVariable("CLAUDECODE") ?? "" });
        return 0;
    }
}
