using Voica;

int passed = 0, failed = 0;
void Check(string name, bool cond)
{
    if (cond) { passed++; Console.WriteLine($"  [+] {name}"); }
    else { failed++; Console.WriteLine($"  [-] {name}"); }
}

Console.WriteLine("Offthekeys logic tests (platform-neutral)");
SelfTestDictate.RunPure(Check, Path.Combine(AppContext.BaseDirectory, "silero_vad.onnx"),
    Path.Combine(AppContext.BaseDirectory, "fixtures"));
Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
