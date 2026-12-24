using TcsSpec;

// tcs-spec <root of the repository>
//
// Proves that the specification of TinyC# leaves out nothing of C#: every heading of the C# standard and every item of the lists of the C# compiler
// has its place in docs/tcs, and what is said about it there is true for the examples of tests/tcs.
var check = new Check(args[0]);
var summary = check.Run();
foreach (var problem in check.Problems) Console.WriteLine(problem);
Console.WriteLine($"{summary}; {check.Problems.Count} problems");
return check.Problems.Count == 0 ? 0 : 1;
