using TF.Net.Tests;

// TF.Net's checks. Usage: TF.Net.Tests <protocol dir> [repo root] [--protocol matchmaking|lobby|game]
var rest = new List<string>(args);
string? only = null;
var at = rest.IndexOf("--protocol");
if (at >= 0)
{
    only = at + 1 < rest.Count ? rest[at + 1] : "";
    if (only is not ("matchmaking" or "lobby" or "game")) { Console.WriteLine("--protocol matchmaking|lobby|game"); return 2; }
    rest.RemoveRange(at, 2);
}
var protocol = rest.Count > 0 ? rest[0] : "protocol";
var repoRoot = rest.Count > 1 ? rest[1] : Path.GetFullPath(Path.Combine(protocol, ".."));

var check = new Check();
DependencyTests.Run(check, repoRoot);
ExampleTests.Run(check, protocol, only);

foreach (var failure in check.Failures) Console.WriteLine("FAIL " + failure);
Console.WriteLine($"{check.Passed} checks passed, {check.Failures.Count} failures");
return check.Failures.Count == 0 ? 0 : 1;
