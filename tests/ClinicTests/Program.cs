using ClinicTests;

LogicTests.Run();
HostTests.CookieAndConfigChecks();
await HostTests.RunAsync();
await ServiceTests.RunAsync();

Console.WriteLine($"\n==== RESULT: {T.Passed} passed, {T.Failed} failed ====");
File.WriteAllLines("test_results.txt", T.Lines.Append($"==== RESULT: {T.Passed} passed, {T.Failed} failed ===="));
return T.Failed == 0 ? 0 : 1;
