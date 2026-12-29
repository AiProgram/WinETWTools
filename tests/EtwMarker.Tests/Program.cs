using System.Reflection;
using EtwMarker.Tests;

string? filter = null;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--filter" && i + 1 < args.Length)
    {
        filter = args[++i];
    }
    else if (!args[i].StartsWith("--", StringComparison.Ordinal))
    {
        filter = args[i];
    }
}

return TestRunner.RunAll(Assembly.GetExecutingAssembly(), filter);
